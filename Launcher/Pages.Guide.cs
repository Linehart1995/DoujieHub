using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 使用引导：按顺序走一遍 —— 检测硬件 → 选内核 → 选游戏目录 → 套推荐预设 → 按键 → 启动前检查。
    /// 每一步都要手动点，启动器不会自己改任何东西。
    /// </summary>
    internal sealed class GuidePage : PageBase
    {
        private Label _hwResult;
        private Label _coreResult;
        private Label _presetResult;
        private Label _checkResult;
        private Label _gameDirState;
        private SlateField _gameDirField;
        private SlateSwitch _ignoreGraphics;
        private bool _suppressGraphics;
        private SlateCombo _coreCombo;
        private readonly List<string> _coreIds = new List<string>();
        private HardwareInfo _hardware;
        private string _pickedCore = string.Empty;
        private bool _checked;

        public GuidePage(MainWindow win) : base(win)
        {
        }

        protected override void BuildContent()
        {
            AddHeader("使用引导",
                "按顺序走一遍就能玩：检测硬件 → 选内核 → 选游戏目录 → 套推荐预设 → 按键 → 启动前检查。\r\n" +
                "每一步都要手动点，启动器不会自己改任何设置。");

            BuildLaunchCard();
            BuildHardwareCard();
            BuildCoreCard();
            BuildGameDirCard();
            BuildPresetCard();
            BuildControlsCard();
            BuildCheckCard();
        }

        // ================================================================== 启动

        private void BuildLaunchCard()
        {
            var card = new SlateCard("启动游戏", "play");
            var layout = new CardLayout(card);
            layout.Block("先走完下面几步；什么都不动也能直接启动，只是可能卡或者进不去。", Theme.Subtext);
            layout.StartButtons();
            var play = layout.Button("启动游戏", ButtonKind.Primary, "play", 170, 38);
            play.Click += (s, e) => Win.Play.RunGame(false);
            var logs = layout.Button("启动失败看日志", ButtonKind.Ghost, "terminal", 170, 38);
            logs.Click += (s, e) => Win.ShowPage("logs");
            layout.EndButtons();
            Stack.AddCard(card, layout.Y);
        }

        // ================================================================== 第 1 步：硬件检测

        private void BuildHardwareCard()
        {
            var card = new SlateCard("第 1 步 · 检测硬件", "cpu");
            var layout = new CardLayout(card);
            layout.Block("点下面的按钮才会检测；不点就不会动任何设置。", Theme.Subtext);
            _hwResult = layout.Block(_hardware == null ? "还没有检测。" : HardwareText(), Theme.Subtext, Theme.Small, 10);
            layout.StartButtons();
            var detect = layout.Button("检测电脑硬件", ButtonKind.Secondary, "search", 170, 34);
            layout.EndButtons();
            detect.Click += (s, e) =>
            {
                try
                {
                    _hardware = HardwareProbe.Detect(Win.PrimaryGpu, Win.Adapters);
                }
                catch (Exception ex)
                {
                    _hwResult.Text = "检测失败：" + ex.Message;
                    _hwResult.ForeColor = Theme.Amber;
                    CardLayout.Measure(_hwResult);
                    Stack.Relayout();
                    return;
                }
                Win.SetStatus("硬件检测完成。");
                Rebuild();
            };
            Stack.AddCard(card, layout.Y);
        }

        private string HardwareText()
        {
            if (_hardware == null) return "还没有检测。";
            TunePreset rec = TuneDatabase.Recommend(_hardware);
            var text = new StringBuilder();
            text.AppendLine("检测到：" + _hardware.OneLine());
            text.AppendLine("判档依据：" + _hardware.Reason);
            text.AppendLine("推荐内核：" + RecommendCoreTitle() + RecommendCoreReason());
            text.AppendLine("推荐预设：" + (rec != null ? rec.Title : "（没有）"));
            return text.ToString();
        }

        /// <summary>
        /// 按硬件推荐内核：A 卡推官方 A 卡分支（1.3.0 Mousse），N 卡推官方 N 卡分支；检测不到就推当前用的。
        /// </summary>
        private string RecommendCoreId()
        {
            var cores = new CoreManager(Win.Paths);
            List<InstalledCore> ready = cores.List().Where(c => c.Ready).ToList();
            if (ready.Count == 0) return string.Empty;

            GpuVendor vendor = Win.PrimaryGpu != null ? Win.PrimaryGpu.Vendor : GpuVendor.Unknown;

            // 官方分支优先：N 卡 larp-nvidia；A 卡先看 1.3.0 的官方 A 卡 Mousse，再退到内置 larp。
            string[] want = vendor == GpuVendor.Nvidia
                ? new[] { "larp-nvidia", "larp" }
                : new[] { "larp-amd-mousse", "larp" };
            foreach (string id in want)
                foreach (InstalledCore c in ready)
                    if (string.Equals(c.Def.Id, id, StringComparison.OrdinalIgnoreCase)) return c.Def.Id;

            // 没有对应的官方分支就退一步：任何 LARP 系内核
            foreach (InstalledCore c in ready)
            {
                CoreFamily f = CoreKnowledge.FindByBuiltIn(c.Def.Id);
                if (f != null &&
                    string.Equals(string.IsNullOrEmpty(f.BaseFamilyId) ? f.Id : f.BaseFamilyId, "larp",
                        StringComparison.OrdinalIgnoreCase))
                    return c.Def.Id;
            }
            return ready[0].Def.Id;
        }

        /// <summary>推荐理由那一小句，跟着推荐出来的内核走。</summary>
        private string RecommendCoreReason()
        {
            string id = RecommendCoreId();
            if (string.Equals(id, "larp-amd-mousse", StringComparison.OrdinalIgnoreCase))
                return "（A 卡官方分支 1.3.0 Mousse：自带 Menyoo 和多帧生成解锁）";
            if (string.Equals(id, "larp-nvidia", StringComparison.OrdinalIgnoreCase))
                return "（N 卡官方分支）";
            if (string.Equals(id, "nerr", StringComparison.OrdinalIgnoreCase))
                return "（Nerr v5：独立缓存 + 内置 Menyoo + 多帧生成解锁）";
            return string.Empty;
        }

        private string RecommendCoreTitle()
        {
            string id = RecommendCoreId();
            if (string.IsNullOrEmpty(id)) return "（一个内核都没装，先去「内核管理」装一个）";
            CoreDef def = CoreRegistry.Find(id);
            return def != null ? def.Title : id;
        }

        // ================================================================== 第 2 步：选内核

        private void BuildCoreCard()
        {
            var card = new SlateCard("第 2 步 · 选择内核", "cpu");
            var layout = new CardLayout(card);

            var cores = new CoreManager(Win.Paths);
            _coreIds.Clear();
            var labels = new List<string>();
            string recommended = RecommendCoreId();
            foreach (InstalledCore c in cores.List())
            {
                if (string.IsNullOrEmpty(c.Root) || !Directory.Exists(c.Root)) continue;
                _coreIds.Add(c.Def.Id);
                string label = c.Def.Title;
                if (!c.Ready) label += "（内核不完整）";
                if (string.Equals(c.Def.Id, recommended, StringComparison.OrdinalIgnoreCase)) label += "　★ 本机推荐";
                labels.Add(label);
            }

            if (_coreIds.Count == 0)
            {
                layout.Note("一个内核都没装。先去「内核管理」装一个再回来。", Theme.Amber);
                layout.StartButtons();
                var go = layout.Button("打开内核管理", ButtonKind.Secondary, "cpu", 0, 32);
                layout.EndButtons();
                go.Click += (s, e) => Win.ShowPage("cores");
                Stack.AddCard(card, layout.Y);
                return;
            }

            if (string.IsNullOrEmpty(_pickedCore)) _pickedCore = cores.ActiveId;
            int index = _coreIds.FindIndex(x => string.Equals(x, _pickedCore, StringComparison.OrdinalIgnoreCase));
            if (index < 0) index = 0;

            layout.Text("用哪个内核", layout.X, layout.Y + Theme.Px(3), Theme.Px(110), Theme.Px(24), Theme.Dim, Theme.Small);
            _coreCombo = new SlateCombo();
            _coreCombo.SetItems(labels.ToArray(), index);
            layout.Put(_coreCombo, layout.X + Theme.Px(118), layout.Y, Theme.Px(420), Theme.Px(30));
            layout.Gap(38);
            _coreCombo.SelectedIndexChanged += (s, e) =>
            {
                int i = _coreCombo.SelectedIndex;
                if (i < 0 || i >= _coreIds.Count) return;
                _pickedCore = _coreIds[i];
            };

            layout.Note("选定之后点下面的按钮：启动器会把它设成当前内核，并套上「官方默认」预设" +
                        "（按第 1 步检测到的硬件做几处小调整），保证什么都不动也能进游戏。", Theme.Subtext);

            layout.StartButtons();
            var apply = layout.Button("用这个内核并套上官方默认", ButtonKind.Primary, "check", 0, 34);
            layout.EndButtons();
            apply.Click += (s, e) => ApplyCore();

            _coreResult = layout.Block(string.Empty, Theme.Subtext, Theme.Small, 8);
            Stack.AddCard(card, layout.Y);
        }

        private void ApplyCore()
        {
            if (string.IsNullOrEmpty(_pickedCore)) return;

            try
            {
                var cores = new CoreManager(Win.Paths);
                cores.SetActive(_pickedCore);
            }
            catch (Exception ex)
            {
                Win.SetStatus("切换内核失败：" + ex.Message);
                return;
            }

            TunePreset preset = TuneDatabase.OfficialFor(_hardware);
            int changed = TuneDatabase.Apply(preset, Win, _pickedCore, out List<string> skipped);

            CoreDef def = CoreRegistry.Find(_pickedCore);
            Win.AppendLog("使用引导：当前内核改成「" + (def != null ? def.Title : _pickedCore) +
                          "」，已套用「" + preset.Title + "」（改动 " + changed + " 项）");
            foreach (string line in skipped) Win.AppendLog("使用引导：跳过 " + line);
            Win.SetStatus(skipped.Count > 0
                ? "已切换内核并套上官方默认预设（改动 " + changed + " 项，跳过 " + skipped.Count + " 项，见日志）。"
                : "已切换内核并套上官方默认预设。");
            Win.RefreshAll();
            Rebuild();
        }

        // ================================================================== 第 3 步：游戏目录

        private void BuildGameDirCard()
        {
            var card = new SlateCard("第 3 步 · 选择游戏目录", "folder");
            var layout = new CardLayout(card);
            _gameDirField = new SlateField(false, false, true);
            layout.Put(_gameDirField, layout.X, layout.Y, layout.W - Theme.Px(250), Theme.Px(30));
            layout.Gap(38);
            _gameDirState = layout.Block(string.Empty, Theme.Subtext, Theme.Small, 8);
            layout.StartButtons();
            var browse = layout.Button("浏览…", ButtonKind.Secondary, null, 110, 32);
            browse.Click += (s, e) => BrowseGameDir();
            var open = layout.Button("打开目录", ButtonKind.Ghost, null, 120, 32);
            open.Click += (s, e) => Win.OpenFolder(Win.Settings.GameDir);
            var diagnose = layout.Button("图形包诊断", ButtonKind.Ghost, "search", 150, 32);
            diagnose.Click += (s, e) => ShowGraphicsDiag();
            layout.EndButtons();

            layout.Text("忽略图形包校验", layout.X, layout.Y + Theme.Px(3), Theme.Px(118), Theme.Px(24), Theme.Dim, Theme.Small);
            _ignoreGraphics = new SlateSwitch();
            layout.Put(_ignoreGraphics, layout.X + Theme.Px(122), layout.Y, Theme.Px(40), Theme.Px(26));
            layout.Gap(Theme.Px(34));
            _ignoreGraphics.CheckedChanged += (s, e) =>
            {
                if (_suppressGraphics) return;
                Win.Prefs.SetBool("ignore_graphics_check", _ignoreGraphics.Checked);
                Win.Prefs.Save();
                Win.AppendLog(_ignoreGraphics.Checked
                    ? "已打开「忽略图形数据包校验」：只要找到 " + AppPaths.TitleExeName + " 就允许启动。"
                    : "已关闭「忽略图形数据包校验」。");
            };

            layout.Note("要选包含 " + AppPaths.TitleExeName + " 的那个文件夹。", Theme.Faint);
            Stack.AddCard(card, layout.Y);
        }

        /// <summary>图形数据包到底在不在、多大、放在哪：启动被拦下来时看这里。</summary>
        private void ShowGraphicsDiag()
        {
            GameDiag diag = GameDiag.Inspect(Win.Paths, Win.Settings.GameDir, Win.Prefs.GetBool("ignore_graphics_check"));

            var text = new System.Text.StringBuilder();
            text.AppendLine("游戏目录：" + (diag.GameDir ?? "（未设置）"));
            text.AppendLine("主程序 " + AppPaths.TitleExeName + "：" + (diag.HasTitleExe ? "有" : "没有"));
            text.AppendLine("图形数据包 " + AppPaths.GraphicsFileName + "：" + (diag.HasGraphics ? "有" : "没有") +
                            (diag.HasGraphics ? "（" + Fs.HumanBytes(diag.GraphicsSize) + "）" : string.Empty));
            text.AppendLine("LARP 期望：" + (diag.ExpectedMin / 1073741824.0).ToString("0.00") + " GB ~ " +
                            (diag.ExpectedMax / 1073741824.0).ToString("0.00") + " GB，位置 " + diag.ExpectedPath);
            if (diag.Found.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("实际找到：");
                foreach (string found in diag.Found) text.AppendLine("　· " + found);
            }
            if (!string.IsNullOrEmpty(diag.Detail))
            {
                text.AppendLine();
                text.AppendLine(diag.Detail);
            }
            text.AppendLine();
            text.AppendLine(diag.Ignored
                ? "当前已打开「忽略图形包校验」，启动时不再拦你。"
                : "打开「忽略图形包校验」后，只要主程序在就允许启动（图形包缺失时 LARP 可能报错）。");

            SlateDialog.Info(Root, "图形数据包诊断", text.ToString());
        }

        private void BrowseGameDir()
        {
            using (var dlg = new FolderBrowserDialog
            {
                Description = "选择包含 " + AppPaths.TitleExeName + " 的游戏文件夹",
                ShowNewFolderButton = false
            })
            {
                if (!string.IsNullOrEmpty(Win.Settings.GameDir) && Directory.Exists(Win.Settings.GameDir))
                    dlg.SelectedPath = Win.Settings.GameDir;
                if (dlg.ShowDialog(Root) != DialogResult.OK) return;

                Win.Settings.GameDir = dlg.SelectedPath;
                Win.Paths.WriteGameDir(dlg.SelectedPath);
                Win.SaveSettings();

                // 启动器自己只记一份，但 LARP 系四个内核和 nerr 各自还带一个 game-dir.txt，
                // 绕开启动器直接跑它们自带脚本时读的是自己那份 —— 这里一起同步掉。
                var cores = new CoreManager(Win.Paths);
                List<string> touched = CoreGameDir.Sync(Win.Paths, cores.List(), dlg.SelectedPath, Win.AppendLog);
                Win.SetStatus(touched.Count > 0
                    ? "游戏目录已更新，并同步进 " + touched.Count + " 个内核自己的 game-dir.txt。"
                    : "游戏目录已更新。");
                Win.RefreshAll();
                Rebuild();
            }
        }

        // ================================================================== 第 4 步：推荐预设

        private void BuildPresetCard()
        {
            var card = new SlateCard("第 4 步 · 推荐预设", "star");
            var layout = new CardLayout(card);

            layout.Block("每一档都是一份完整的目标状态：点一次就把启动项、内核选项、实验性开关和启动器设置" +
                         "一次性全部设好（按键设置除外）。没写进这一档的项一律回到「不设置」。", Theme.Subtext);

            string coreId = CurrentCoreId();
            TunePreset recommended = TuneDatabase.Recommend(_hardware);

            string scope = TuneDatabase.ScopeNote(coreId);
            if (scope != null) layout.Note(scope, Theme.Amber);

            foreach (TunePreset preset in TuneDatabase.All)
            {
                bool isRec = recommended != null && string.Equals(preset.Id, recommended.Id, StringComparison.OrdinalIgnoreCase);

                layout.Text(preset.Title + (isRec ? "　★ 本机推荐" : string.Empty),
                    layout.X, layout.Y, layout.W, Theme.Px(22), isRec ? Theme.Accent : Theme.Ink, Theme.Ui);
                layout.Gap(Theme.Px(24));
                layout.Note(preset.Summary, Theme.Subtext);
                layout.Note("预计效果：" + preset.Expected, Theme.Faint);

                layout.StartButtons();
                var preview = layout.Button("看会改哪些项", ButtonKind.Ghost, "eye", 0, 30);
                var apply = layout.Button("套用这一档", ButtonKind.Primary, "check", 0, 30);
                layout.EndButtons();

                TunePreset captured = preset;
                preview.Click += (s, e) => ShowPreview(captured, CurrentCoreId());
                apply.Click += (s, e) => ApplyPreset(captured, CurrentCoreId());
                layout.Gap(8);
            }

            layout.Block("「恢复默认设置」恢复的就是选定内核时自动套上的那份「官方默认」预设。", Theme.Subtext);
            layout.StartButtons();
            var reset = layout.Button("恢复默认设置", ButtonKind.Secondary, "rotate-ccw", 0, 32);
            layout.EndButtons();
            reset.Click += (s, e) =>
            {
                TunePreset official = TuneDatabase.OfficialFor(_hardware);
                ApplyPreset(official, CurrentCoreId());
            };

            _presetResult = layout.Block(string.Empty, Theme.Subtext, Theme.Small, 10);
            Stack.AddCard(card, layout.Y);
        }

        /// <summary>第 2 步下拉里选的那个内核；没选过就是当前正在用的。</summary>
        private string CurrentCoreId()
        {
            if (!string.IsNullOrEmpty(_pickedCore)) return _pickedCore;
            try { return new CoreManager(Win.Paths).ActiveId; }
            catch (Exception) { return string.Empty; }
        }

        private void ShowPreview(TunePreset preset, string coreId)
        {
            List<string> lines = TuneDatabase.Preview(preset, Win, coreId);
            var text = new StringBuilder();
            text.AppendLine("「" + preset.Title + "」会改动 " + lines.Count + " 项：");
            if (lines.Count == 0) text.AppendLine("（当前设置已经和这一档一致）");
            foreach (string line in lines) text.AppendLine(line);
            string note = TuneDatabase.ScopeNote(coreId);
            if (note != null) { text.AppendLine(); text.AppendLine(note); }
            _presetResult.Text = text.ToString();
            _presetResult.ForeColor = Theme.Subtext;
            CardLayout.Measure(_presetResult);
            Stack.Relayout();
        }

        private void ApplyPreset(TunePreset preset, string coreId)
        {
            if (preset == null) return;
            List<string> lines = TuneDatabase.Preview(preset, Win, coreId);

            var text = new StringBuilder();
            text.AppendLine("套用「" + preset.Title + "」会改动 " + lines.Count + " 项：");
            if (lines.Count == 0) text.AppendLine("（当前设置已经和这一档一致）");
            foreach (string line in lines) text.AppendLine(line);
            text.AppendLine();
            text.AppendLine("预计效果：" + preset.Expected);
            string note = TuneDatabase.ScopeNote(coreId);
            if (note != null) { text.AppendLine(); text.AppendLine(note); }
            if (SlateDialog.Confirm(this.Root, "套用推荐预设", text.ToString(), "套用", "取消") != DialogResult.Yes) return;

            int changed = TuneDatabase.Apply(preset, Win, coreId, out List<string> skipped);
            Win.AppendLog("使用引导：已套用「" + preset.Title + "」（改动 " + changed + " 项）");
            foreach (string line in skipped) Win.AppendLog("使用引导：跳过 " + line);
            Win.SetStatus(skipped.Count > 0
                ? "已套用「" + preset.Title + "」，改动 " + changed + " 项，跳过 " + skipped.Count + " 项（见日志）。"
                : "已套用「" + preset.Title + "」，改动 " + changed + " 项。");
            Win.RefreshAll();
            Rebuild();
        }

        // ================================================================== 第 5 步：按键

        private void BuildControlsCard()
        {
            var card = new SlateCard("第 5 步 · 按键设置", "keyboard");
            var layout = new CardLayout(card);
            layout.Block("按键设置页里有一个「按键冲突检查」：同一个键绑到两个动作、或者绑到了内核菜单 / 修改器菜单的呼出键上，" +
                         "都会列出来并给一个一键改掉的建议；输入方式（自动 / 仅键鼠 / 仅手柄）也在那一页一键切换。", Theme.Subtext);

            // 按键设置页跟着当前内核走：这两个内核改的是它们自己那份文件，不是启动器统一那份。
            string hint = KeysFileHint(new CoreManager(Win.Paths).ActiveId);
            if (!string.IsNullOrEmpty(hint)) layout.Note("当前内核改的是" + hint + "，按键设置页已经跟着指过去了。", Theme.Faint);

            layout.StartButtons();
            var go = layout.Button("打开按键设置", ButtonKind.Secondary, "keyboard", 0, 32);
            layout.EndButtons();
            go.Click += (s, e) => Win.ShowPage("controls");
            Stack.AddCard(card, layout.Y);
        }

        private static string KeysFileHint(string coreId)
        {
            if (string.Equals(coreId, "nerr", StringComparison.OrdinalIgnoreCase)) return "它自己 runtime\\controls.ini";
            if (string.Equals(coreId, "larp-amd-mousse", StringComparison.OrdinalIgnoreCase)) return "它自己目录里的 controls.ini";
            return string.Empty;
        }

        // ================================================================== 第 6 步：启动前检查

        internal sealed class CheckItem
        {
            public string Title;
            public string Detail;
            public bool Ok;
            public string JumpKey;
            public string JumpLabel;
        }

        private void BuildCheckCard()
        {
            var card = new SlateCard("第 6 步 · 启动前检查", "shield");
            var layout = new CardLayout(card);
            layout.Block("点一下检查：有问题会告诉你是什么、该去哪改；没问题就直接启动。", Theme.Subtext);

            layout.StartButtons();
            var run = layout.Button("检查", ButtonKind.Primary, "search", 120, 34);
            layout.EndButtons();
            run.Click += (s, e) => { _checked = true; Rebuild(); };

            if (!_checked)
            {
                layout.Note("还没检查。", Theme.Faint);
                Stack.AddCard(card, layout.Y);
                return;
            }

            List<CheckItem> items = RunChecks(Win);
            int bad = items.Count(i => !i.Ok);

            layout.Value(bad == 0 ? "没有问题，可以直接启动游戏。" : "有 " + bad + " 项要处理。",
                bad == 0 ? Theme.Good : Theme.Amber, Theme.Ui, 24);

            foreach (CheckItem item in items)
            {
                layout.Text((item.Ok ? "✔ " : "⚠ ") + item.Title, layout.X, layout.Y, layout.W, Theme.Px(22),
                    item.Ok ? Theme.Good : Theme.Amber, Theme.Ui);
                layout.Gap(Theme.Px(24));
                int h = Theme.MeasureHeight(item.Detail, Theme.Small, layout.W);
                layout.Text(item.Detail, layout.X, layout.Y, layout.W, h, Theme.Subtext, Theme.Small);
                layout.Y += h + Theme.Px(4);

                if (!item.Ok && !string.IsNullOrEmpty(item.JumpKey))
                {
                    layout.StartButtons();
                    var jump = layout.Button(item.JumpLabel, ButtonKind.Secondary, null, 0, 30);
                    layout.EndButtons();
                    string key = item.JumpKey;
                    jump.Click += (s, e) => Win.ShowPage(key);
                }
                layout.Gap(8);
            }

            _checkResult = layout.Block(string.Empty, Theme.Subtext, Theme.Small, 8);
            Stack.AddCard(card, layout.Y);
        }

        /// <summary>启动前检查的全部条目。命令行自检也调这个，保证「界面上点的」和「自检跑的」是同一份逻辑。</summary>
        internal static List<CheckItem> RunChecks(MainWindow win)
        {
            var list = new List<CheckItem>();

            // ---- 游戏目录
            {
                string dir = win.Settings.GameDir;
                bool ok = !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, AppPaths.TitleExeName));
                list.Add(new CheckItem
                {
                    Title = "游戏目录",
                    Ok = ok,
                    Detail = ok ? "已找到游戏主程序。" : "还没设置，或者选错了文件夹（里面没有 " + AppPaths.TitleExeName + "）。",
                    JumpKey = ok ? null : "guide",
                    JumpLabel = "在上面选目录"
                });
            }

            // ---- 当前内核
            string coreId;
            {
                var cores = new CoreManager(win.Paths);
                coreId = cores.ActiveId;
                InstalledCore core = cores.Find(coreId);
                bool ok = core != null && core.Ready;
                list.Add(new CheckItem
                {
                    Title = "当前内核",
                    Ok = ok,
                    Detail = ok
                        ? "「" + core.Def.Title + "」，主程序在 " + core.ProgramPath
                        : "当前内核没装好或者主程序不在了。",
                    JumpKey = ok ? null : "cores",
                    JumpLabel = "去内核管理"
                });
            }

            // ---- 共用游戏数据
            {
                string root = CoreData.GameDataRoot(win.Paths);
                bool ok = Directory.Exists(root);
                list.Add(new CheckItem
                {
                    Title = "共用游戏数据（存档 + 游戏设置）",
                    Ok = ok,
                    Detail = ok
                        ? "在 " + root + "，所有内核读的是同一份。"
                        : "共用目录不存在。第一次装内核时会自动建出来。",
                    JumpKey = ok ? null : "profiles",
                    JumpLabel = "打开配置档"
                });
            }

            // ---- 内存
            {
                bool ok = true;
                string detail;
                if (win.Sys == null) { ok = false; detail = "读不到内存信息。"; }
                else
                {
                    double gb = win.Sys.TotalRam / 1024.0 / 1024.0 / 1024.0;
                    ok = gb >= 15.5;
                    detail = "物理内存 " + win.Sys.RamText + "，虚拟内存 " + win.Sys.PagefileText +
                             (ok ? "。" : "。建议 16 GB 以上，虚拟内存交给系统托管。");
                }
                list.Add(new CheckItem { Title = "内存", Ok = ok, Detail = detail });
            }

            // ---- 显卡渠道
            {
                Channel want = Gpu.RecommendedChannel(win.PrimaryGpu?.Vendor ?? GpuVendor.Unknown);
                Channel now = win.EffectiveChannel;
                bool ok = want == now || win.PrimaryGpu == null;
                list.Add(new CheckItem
                {
                    Title = "显卡渠道",
                    Ok = ok,
                    Detail = "当前「" + Gpu.ChannelName(now) + "」，按显卡应该用「" + Gpu.ChannelName(want) + "」。",
                    JumpKey = ok ? null : "cores",
                    JumpLabel = "去切换"
                });
            }

            // ---- 按键冲突
            {
                List<ControlsPage.Conflict> conflicts = ControlsPage.ScanFor(win, coreId);
                bool ok = conflicts.Count == 0;
                var sb = new StringBuilder();
                if (ok) sb.Append("没有发现按键冲突。");
                else
                {
                    sb.Append("发现 ").Append(conflicts.Count).Append(" 处冲突：");
                    for (int i = 0; i < conflicts.Count && i < 4; i++)
                        sb.Append("\r\n· ").Append(conflicts[i].Kind).Append("：").Append(conflicts[i].Key);
                    if (conflicts.Count > 4) sb.Append("\r\n· 等 ").Append(conflicts.Count).Append(" 处");
                }
                list.Add(new CheckItem
                {
                    Title = "按键冲突",
                    Ok = ok,
                    Detail = sb.ToString(),
                    JumpKey = ok ? null : "controls",
                    JumpLabel = "去按键设置处理"
                });
            }

            return list;
        }

        // ================================================================== 刷新

        public override void Refresh()
        {
            string gd = Win.Settings.GameDir;
            if (_gameDirField != null) _gameDirField.Text = string.IsNullOrEmpty(gd) ? "（未设置）" : gd;
            if (_gameDirState != null)
            {
                bool ok = !string.IsNullOrEmpty(gd) && File.Exists(Path.Combine(gd, AppPaths.TitleExeName));
                _gameDirState.Text = ok ? "已找到游戏主程序。" : "这个文件夹里没有 " + AppPaths.TitleExeName + "。";
                _gameDirState.ForeColor = ok ? Theme.Good : Theme.Amber;
            }
            if (_hwResult != null && _hardware != null) _hwResult.Text = HardwareText();
            if (_ignoreGraphics != null)
            {
                _suppressGraphics = true;
                _ignoreGraphics.Checked = Win.Prefs.GetBool("ignore_graphics_check");
                _suppressGraphics = false;
            }
        }
    }
}

