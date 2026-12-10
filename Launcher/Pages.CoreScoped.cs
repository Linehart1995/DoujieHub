using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 「画质与性能」这一组页面的共同底座。
    ///
    /// 每个页面顶上都有同一个东西：
    ///   · 内核下拉 —— 默认是当前正在用的内核，换一个就只显示那个内核支持的设置；
    ///   · 手动保存 —— 改了不立刻写盘，点「保存」才写；旁边实时告诉你改了几项、都是哪几项；
    ///   · 放弃改动 —— 一键退回到上次保存的状态。
    ///
    /// 子类只管往里放自己的内容（BuildCoreContent），读写一律走 Stage / ValueOf。
    /// </summary>
    internal abstract partial class CoreScopedPage : PageBase
    {
        private sealed class Pending
        {
            public string Label;
            public string Value;
            public Action<string> Write;
        }

        private readonly Dictionary<string, Pending> _pending =
            new Dictionary<string, Pending>(StringComparer.OrdinalIgnoreCase);

        private readonly List<string> _ids = new List<string>();
        private SlateCombo _combo;
        private Label _dirtyLabel;
        private SlateButton _saveButton;
        private SlateButton _revertButton;
        private bool _building;

        protected CoreManager Cores;
        protected string CoreId = string.Empty;

        protected CoreScopedPage(MainWindow win) : base(win)
        {
        }

        // ---------------------------------------------------------------- 页面骨架

        protected abstract string PageTitle { get; }
        protected abstract string PageAbout { get; }
        protected abstract void BuildCoreContent();

        /// <summary>
        /// 这个页面有没有「改了要点保存」的设置。只有动作、没有设置的页面（着色器与缓存）
        /// 把这个设成 false，顶上就只留内核下拉，不显示保存条。
        /// </summary>
        protected virtual bool HasSettings { get { return true; } }

        protected override void BuildContent()
        {
            _building = true;
            try
            {
                Cores = new CoreManager(Win.Paths);
                AddHeader(PageTitle, PageAbout);

                // ---- 收集可以选的内核：已装的排前面
                _ids.Clear();
                var labels = new List<string>();
                foreach (InstalledCore c in Cores.List())
                {
                    if (string.IsNullOrEmpty(c.Root) || !Directory.Exists(c.Root)) continue;
                    _ids.Add(c.Def.Id);
                    labels.Add(c.Def.Title + (c.Ready ? string.Empty : "（内核不完整）"));
                }

                if (_ids.Count == 0)
                {
                    var empty = new SlateCard("还没有内核", "cpu");
                    var el = new CardLayout(empty);
                    el.Note("core\\ 下一个内核都没有。先去「内核管理」装一个。", Theme.Dim);
                    Stack.AddCard(empty, el.Y);
                    BuildCoreContent();
                    return;
                }

                int index = _ids.FindIndex(x => string.Equals(x, Cores.ActiveId, StringComparison.OrdinalIgnoreCase));
                if (index < 0) index = 0;
                if (string.IsNullOrEmpty(CoreId)) CoreId = _ids[index];
                else
                {
                    int keep = _ids.FindIndex(x => string.Equals(x, CoreId, StringComparison.OrdinalIgnoreCase));
                    if (keep >= 0) index = keep;
                    else CoreId = _ids[index];
                }

                BuildScopeCard(labels, index);
                BuildCoreContent();
            }
            finally { _building = false; }
        }

        // ---------------------------------------------------------------- 顶上的「内核 + 保存」卡

        private void BuildScopeCard(List<string> labels, int index)
        {
            var card = new SlateCard("内核与保存", "cpu");
            var layout = new CardLayout(card);

            int comboW = Theme.Px(360);
            _combo = new SlateCombo();
            _combo.SetItems(labels.ToArray(), index);
            _combo.Width = comboW;
            _combo.Height = Theme.Px(30);
            _combo.SelectedIndexChanged += (s, e) => OnCorePicked();
            layout.Put(_combo, layout.X + layout.W - comboW, layout.Y, comboW, Theme.Px(30));
            layout.Text("给哪个内核改", layout.X, layout.Y + Theme.Px(5), layout.W - comboW - Theme.Px(16), Theme.Px(22), Theme.Ink, Theme.Ui);
            layout.Gap(Theme.Px(40));

            if (!HasSettings)
            {
                layout.Note("这个页面只有查看和清理动作，没有需要保存的设置。", Theme.Faint);
                layout.StartButtons();
                var openOnly = layout.Button("打开这个内核的目录", ButtonKind.Ghost, "folder", 190, 32);
                layout.EndButtons();
                openOnly.Click += (s, e) =>
                {
                    InstalledCore c = Cores.Find(CoreId);
                    if (c != null && Directory.Exists(c.Root)) Win.OpenFolder(c.Root);
                    else Win.SetStatus("这个内核目录已经不在了。");
                };
                Stack.AddCard(card, layout.Y);
                return;
            }

            _dirtyLabel = layout.Value(string.Empty, Theme.Subtext, Theme.Small, 22);
            _dirtyLabel.AutoSize = false;

            layout.StartButtons();
            _saveButton = layout.Button("保存改动", ButtonKind.Primary, "save", 132, 32);
            _revertButton = layout.Button("放弃改动", ButtonKind.Ghost, "refresh", 132, 32);
            var open = layout.Button("打开这个内核的目录", ButtonKind.Ghost, "folder", 190, 32);
            layout.EndButtons();

            layout.Note("改动不会立刻生效：改完点「保存改动」才会写进配置。上面那行会告诉你改了几项、都是哪几项。", Theme.Faint);

            _saveButton.Click += (s, e) => SavePending();
            _revertButton.Click += (s, e) => RevertPending();
            open.Click += (s, e) =>
            {
                InstalledCore c = Cores.Find(CoreId);
                if (c != null && Directory.Exists(c.Root)) Win.OpenFolder(c.Root);
                else Win.SetStatus("这个内核目录已经不在了。");
            };

            Stack.AddCard(card, layout.Y);
            UpdateDirty();
        }

        private void OnCorePicked()
        {
            if (_building || _combo == null) return;
            int i = _combo.SelectedIndex;
            if (i < 0 || i >= _ids.Count) return;
            string next = _ids[i];
            if (string.Equals(next, CoreId, StringComparison.OrdinalIgnoreCase)) return;

            if (_pending.Count > 0)
            {
                if (SlateDialog.Confirm(this.Root, "还有没保存的改动",
                        "「" + CoreTitle(CoreId) + "」还有 " + _pending.Count + " 项改动没保存。\r\n" +
                        "换到「" + CoreTitle(next) + "」会丢掉这些改动。",
                        "丢掉并切换", "取消", true) != DialogResult.Yes)
                {
                    _building = true;
                    try { _combo.SetItems(_ids.ToArray(), _ids.FindIndex(x => string.Equals(x, CoreId, StringComparison.OrdinalIgnoreCase))); }
                    finally { _building = false; }
                    return;
                }
                _pending.Clear();
            }

            CoreId = next;
            Rebuild();
        }

        /// <summary>不重建页面，直接指定一个内核（给别的页面调用本页的检查用）。</summary>
        internal void ForceCore(string id)
        {
            if (Cores == null) Cores = new CoreManager(Win.Paths);
            CoreId = id ?? string.Empty;
        }

        protected string CoreTitle(string id)
        {
            CoreDef d = CoreRegistry.Find(id);
            return d != null ? d.Title : id;
        }

        protected InstalledCore Core
        {
            get { return Cores == null ? null : Cores.Find(CoreId); }
        }

        protected CoreDef Def
        {
            get { return CoreRegistry.Find(CoreId); }
        }

        /// <summary>这个内核是不是 LARP 系（控制文件、编译记录这些按家族走的东西用这个）。</summary>
        protected bool IsLarpFamily
        {
            get
            {
                CoreFamily f = CoreKnowledge.FindByBuiltIn(CoreId);
                if (f != null)
                {
                    // BaseFamilyId 是空串而不是 null：母家族自己没填，必须用 IsNullOrEmpty 兜。
                    string family = string.IsNullOrEmpty(f.BaseFamilyId) ? f.Id : f.BaseFamilyId;
                    return string.Equals(family, "larp", StringComparison.OrdinalIgnoreCase);
                }
                return CoreId.StartsWith("larp", StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>
        /// 这个内核走不走启动器那套 Catalog 选项 + LARP_* 启动变量。
        /// 内置的 larp 走；LARP 系分支（larp-amd-fork / larp-nvidia / larp-amd-mousse / nerr）的
        /// EnvPrefix 也是 LARP_，读的就是同一套变量，ApplyToPlan 现在也不再清它们的 LARP_*，
        /// 所以它们同样走这一整套。真正不认这套的是 doomsday / jaxe / revictory / victory-bogdy。
        /// </summary>
        protected bool UsesCatalog
        {
            get
            {
                if (string.Equals(CoreId, "larp", StringComparison.OrdinalIgnoreCase)) return true;
                CoreDef def = Def;
                return def != null && string.Equals(def.EnvPrefix, "LARP_", StringComparison.OrdinalIgnoreCase);
            }
        }

        // ---------------------------------------------------------------- 暂存 / 保存

        /// <summary>读一个设置现在的值（如果有没保存的改动，读到的是改动后的）。</summary>
        internal string ValueOf(string key, string persisted)
        {
            Pending p;
            if (_pending.TryGetValue(key, out p)) return p.Value ?? string.Empty;
            return persisted ?? string.Empty;
        }

        internal bool IsStaged(string key)
        {
            return _pending.ContainsKey(key);
        }

        /// <summary>
        /// 记一笔改动。persisted 是磁盘上现在的值；跟它一样就当作没改。
        /// </summary>
        internal void Stage(string key, string label, string persisted, string value, Action<string> write)
        {
            if (string.Equals(persisted ?? string.Empty, value ?? string.Empty, StringComparison.Ordinal))
                _pending.Remove(key);
            else
                _pending[key] = new Pending { Label = label, Value = value, Write = write };

            UpdateDirty();
        }

        /// <summary>
        /// 暂存版的环境变量行（标题 + 说明在左，下拉在右），给别的页面往自己的卡片里放。
        /// </summary>
        internal void AddStagedPrefRow(CardLayout layout, string prefKey, string label, string about,
            string[] values, string[] labels, bool enabled, string tail)
        {
            int controlWidth = Theme.Px(300);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            layout.Text(label, layout.X, layout.Y, captionWidth - Theme.Px(86), Theme.Px(20), Theme.Ink, Theme.Ui);
            var badge = Widgets.Badge("重开游戏生效", Theme.Accent);
            layout.Put(badge, layout.X + captionWidth - Theme.Px(82), layout.Y - Theme.Px(1), badge.Width, badge.Height);
            int aboutHeight = Theme.MeasureHeight(about ?? string.Empty, Theme.Small, captionWidth);
            layout.Text(about ?? string.Empty, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);
            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));

            string current = Win.Prefs.Get(prefKey) ?? string.Empty;
            SlateCombo combo = StagedCombo(prefKey, label, values, labels, current,
                value => Win.Prefs.Set(prefKey, value ?? string.Empty), enabled, 300);
            layout.Put(combo, layout.X + captionWidth + Theme.Px(18), layout.Y + Math.Max(0, (rowHeight - combo.Height) / 2),
                controlWidth, combo.Height);

            layout.Y += rowHeight + Theme.Px(12);
            if (!string.IsNullOrEmpty(tail)) layout.Note(tail, Theme.Faint);
        }

        protected int PendingCount { get { return _pending.Count; } }

        protected List<string> PendingLabels
        {
            get
            {
                var list = new List<string>();
                foreach (KeyValuePair<string, Pending> kv in _pending) list.Add(kv.Value.Label);
                return list;
            }
        }

        private void UpdateDirty()
        {
            if (_dirtyLabel == null) return;
            if (_pending.Count == 0)
            {
                _dirtyLabel.Text = "没有未保存的改动。";
                _dirtyLabel.ForeColor = Theme.Dim;
                if (_saveButton != null) _saveButton.Enabled = false;
                if (_revertButton != null) _revertButton.Enabled = false;
                return;
            }

            var labels = PendingLabels;
            var sb = new StringBuilder();
            sb.Append("已改动 ").Append(_pending.Count).Append(" 项：");
            for (int i = 0; i < labels.Count && i < 6; i++)
            {
                if (i > 0) sb.Append("、");
                sb.Append(labels[i]);
            }
            if (labels.Count > 6) sb.Append(" 等 ").Append(labels.Count).Append(" 项");
            sb.Append("（点「保存改动」才写进配置）");

            _dirtyLabel.Text = sb.ToString();
            _dirtyLabel.ForeColor = Theme.Amber;
            if (_saveButton != null) _saveButton.Enabled = true;
            if (_revertButton != null) _revertButton.Enabled = true;

            try
            {
                if (Stack != null) Stack.Relayout();
            }
            catch (Exception) { }
        }

        protected void SavePending()
        {
            if (_pending.Count == 0)
            {
                Win.SetStatus("没有改动需要保存。");
                return;
            }
            int ok = 0, bad = 0;
            string firstError = null;
            foreach (KeyValuePair<string, Pending> kv in _pending)
            {
                try { kv.Value.Write(kv.Value.Value); ok++; }
                catch (Exception ex)
                {
                    bad++;
                    if (firstError == null) firstError = kv.Value.Label + "：" + ex.Message;
                }
            }
            _pending.Clear();

            try { Win.Prefs.Save(); } catch (Exception) { }
            try { Win.SaveSettings(); } catch (Exception) { }

            Win.AppendLog("保存设置：" + ok + " 项" + (bad > 0 ? "，失败 " + bad + " 项（" + firstError + "）" : string.Empty));
            Win.SetStatus(bad > 0
                ? "已保存 " + ok + " 项，" + bad + " 项失败：" + firstError
                : "已保存 " + ok + " 项改动。");

            Invalidate();
            Win.RefreshAll();
            Rebuild();
        }

        protected void RevertPending()
        {
            if (_pending.Count == 0) return;
            if (SlateDialog.Confirm(this.Root, "放弃改动",
                    "丢掉还没保存的 " + _pending.Count + " 项改动，回到上次保存的状态？",
                    "放弃", "取消", true) != DialogResult.Yes) return;
            _pending.Clear();
            Win.SetStatus("已放弃未保存的改动。");
            Rebuild();
        }

        /// <summary>页面被切走之前如果还有改动，提醒一下。</summary>
        public override void OnShown()
        {
            base.OnShown();
            UpdateDirty();
        }

        // ---------------------------------------------------------------- 内核自己的选项（按分类分到四个页面）

        /// <summary>
        /// 把当前内核在这一类里的选项渲染成一张卡（环境变量 + 内核配置文件）。
        /// 「画质与性能 / 游戏内菜单 / 按键设置 / 启动参数」在不是内置 larp 的内核上用它，
        /// 这样每个内核在这四页上都有它自己真正的设置，而不是一句「这个内核不走这一页」。
        /// </summary>
        protected void BuildCoreOptionsCard(string category, string cardTitle, string cardAbout)
        {
            InstalledCore core = Core;
            CoreDef def = Def;

            if (def == null)
            {
                var unknown = new SlateCard("不认识这个内核", "info");
                var ul = new CardLayout(unknown);
                ul.Note("「" + CoreId + "」不在启动器的登记里，所以不知道它支持哪些选项。", Theme.Dim);
                Stack.AddCard(unknown, ul.Y);
                return;
            }

            var mine = new List<CoreOption>();
            foreach (CoreOption o in def.Options)
                if (string.Equals(o.EffectiveCategory, category, StringComparison.OrdinalIgnoreCase)) mine.Add(o);

            // 这个内核自己的配置文件里的项：每个内核各读各的，所以同是 LARP 系也互不串。
            // SettingsAutoRows = false 的内核（Nerr v5）已经有权威选项表，不再自动解析一遍。
            string filePath = CoreSettings.EffectivePath(Win.Paths, Win.Prefs, core, def);
            var fileRows = new List<GameOption>();
            if (def.SettingsAutoRows && !string.IsNullOrEmpty(filePath))
                foreach (GameOption o in CoreSettings.Load(Win.Paths, Win.Prefs, core, def))
                    if (string.Equals(o.Page, category, StringComparison.OrdinalIgnoreCase)) fileRows.Add(o);

            if (mine.Count == 0 && fileRows.Count == 0)
            {
                var none = new SlateCard(cardTitle, "info");
                var nl = new CardLayout(none);
                nl.Note("「" + def.Title + "」在这一类里没有启动器能替它改的设置。", Theme.Dim);
                foreach (string line in def.MenuOnly) nl.Note("· " + line, Theme.Subtext);
                Stack.AddCard(none, nl.Y);
                return;
            }

            var card = new SlateCard(cardTitle, "sliders");
            var layout = new CardLayout(card);
            layout.Note(cardAbout, Theme.Subtext);

            if (mine.Count > 0)
            {
                layout.Note("· 【环境变量】= 启动器起游戏时临时写给这个内核的，游戏目录里一个文件都不动\r\n" +
                            "· 【内核配置文件】= 写进这个内核自己的 " +
                            (string.IsNullOrEmpty(def.SettingsFile) ? "options.ini" : def.SettingsFile), Theme.Faint);
                string optionsPath = OptionsPath(core, def);
                if (!string.IsNullOrEmpty(optionsPath))
                {
                    bool adopted = CoreSettings.IsAdopted(Win.Paths, Win.Prefs, def.Id);
                    layout.Block("这些项写进：" + optionsPath + (adopted ? "（已收编进共用目录）" : "（内核自带目录）"),
                        Theme.Accent);
                }
                foreach (CoreOption option in mine) AddCoreOptionRow(layout, option, core, def);
            }

            if (fileRows.Count > 0)
            {
                layout.Block("这个内核自己的配置文件：" + filePath, Theme.Accent);
                layout.Note("下面这些键是「" + def.Title + "」自己的，换内核之后这里的内容会跟着换。", Theme.Faint);
                foreach (GameOption row in fileRows) AddSettingFileRow(layout, row, filePath);
            }

            if (def.MenuOnly.Length > 0)
            {
                layout.Note("只能在游戏内菜单里改：", Theme.Accent);
                foreach (string line in def.MenuOnly) layout.Note("· " + line, Theme.Subtext);
            }

            Stack.AddCard(card, layout.Y);
        }

        /// <summary>一行「标题 + 说明在左、控件靠右」的配置文件项；改动走暂存，点保存才写。</summary>
        protected void AddSettingFileRow(CardLayout layout, GameOption option, string path)
        {
            string key = "corefile_" + CoreId + "_" + option.Section + "_" + option.Key;
            int controlWidth = Theme.Px(320);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);
            string about = option.About ?? string.Empty;
            if (!string.IsNullOrEmpty(option.Timing))
            {
                string when = GameSettings.TimingText(option);
                if (when.Length > 0) about = about.Length > 0 ? about + "　·　" + when : when;
            }
            int aboutHeight = Theme.MeasureHeight(about, Theme.Small, captionWidth);
            int blockHeight = Math.Max(Theme.Px(30), Theme.Px(24) + aboutHeight + Theme.Px(4));

            layout.Text(option.Label, layout.X, layout.Y, captionWidth, Theme.Px(22), Theme.Ink, Theme.Ui);
            layout.Text(about, layout.X, layout.Y + Theme.Px(23), captionWidth, aboutHeight, Theme.Dim, Theme.Small);

            Action<string> write = value => CoreSettings.Write(path, option.Section, option.Key, value);

            if (option.Values.Count > 0)
            {
                var values = option.Values.ToArray();
                var labels = new string[values.Length];
                for (int i = 0; i < values.Length; i++)
                    labels[i] = string.Equals(values[i], "default", StringComparison.OrdinalIgnoreCase)
                        ? "default（内核自己的默认）" : values[i];

                SlateCombo combo = StagedCombo(key, option.Label, values, labels, option.Value, write, true, 320);
                layout.Put(combo, layout.X + captionWidth + Theme.Px(18),
                           layout.Y + Math.Max(0, (blockHeight - Theme.Px(30)) / 2), controlWidth, Theme.Px(30));
            }
            else
            {
                SlateField field = StagedField(key, option.Label, option.Value, write, true, 320, false);
                layout.Put(field, layout.X + captionWidth + Theme.Px(18),
                           layout.Y + Math.Max(0, (blockHeight - Theme.Px(30)) / 2), controlWidth, Theme.Px(30));
            }

            layout.Y += blockHeight + Theme.Px(14);
        }
        /// <summary>这个内核自己的配置文件里的全部项（内核选项页用，不分到四个页面）。</summary>
        protected void BuildCoreSettingsFileCard(string cardTitle)
        {
            InstalledCore core = Core;
            CoreDef def = Def;
            if (def == null || string.IsNullOrEmpty(def.SettingsFile)) return;
            if (!def.SettingsAutoRows) return;   // Nerr v5：权威选项表已经在上面渲染过了

            string filePath = CoreSettings.EffectivePath(Win.Paths, Win.Prefs, core, def);
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;

            var card = new SlateCard(cardTitle, "edit");
            var layout = new CardLayout(card);
            layout.Note("写进 " + filePath + "。", Theme.Faint);
            foreach (GameOption row in CoreSettings.Load(Win.Paths, Win.Prefs, core, def))
                AddSettingFileRow(layout, row, filePath);
            Stack.AddCard(card, layout.Y);
        }

        /// <summary>这个内核的配置文件现在读的是哪一份，以及收编 / 退回。</summary>
        protected void BuildCoreSettingsStoreCard()
        {
            InstalledCore core = Core;
            CoreDef def = Def;
            if (def == null) return;

            var card = new SlateCard("配置文件放在哪", "folder");
            var layout = new CardLayout(card);

            if (string.IsNullOrEmpty(def.SettingsFile))
            {
                layout.Note("「" + def.Title + "」没有启动器能替它管的配置文件，只能靠环境变量和命令行参数。", Theme.Dim);
                Stack.AddCard(card, layout.Y);
                return;
            }
            if (core == null || string.IsNullOrEmpty(core.Root) || !Directory.Exists(core.Root))
            {
                layout.Note("这个内核还没装好。", Theme.Dim);
                Stack.AddCard(card, layout.Y);
                return;
            }

            bool adopted = CoreSettings.IsAdopted(Win.Paths, Win.Prefs, def.Id);
            string current = CoreSettings.EffectivePath(Win.Paths, Win.Prefs, core, def);

            layout.Block(adopted ? "现在读共用目录里那一份（已收编）" : "现在读内核自带目录里那一份（没收编）", Theme.Ink);
            layout.Note(current, Theme.Subtext);
            layout.Note(adopted
                ? "共用目录里每个内核一个独立文件；内核目录里那份是它的硬链接，两边是同一个文件，所以内核照样读得到。" +
                  "更新内核之后启动器会把新包里的配置并进来并重新接好。"
                : "收编之后，内核更新、换分支、重装都不会再把这份配置冲掉；同系分支各读各的，互不串。", Theme.Faint);

            layout.StartButtons();
            var adopt = layout.Button("收编进共用目录", ButtonKind.Secondary, "folder", 170, 32);
            var release = layout.Button("退回内核自带目录", ButtonKind.Secondary, "undo", 190, 32);
            var open = layout.Button("打开所在文件夹", ButtonKind.Ghost, "folder", 160, 32);
            layout.EndButtons();

            adopt.Enabled = !adopted;
            release.Enabled = adopted;
            adopt.Click += (s, e) =>
            {
                Win.SetStatus(CoreSettings.Adopt(Win.Paths, Win.Prefs, core, def));
                Rebuild();
            };
            release.Click += (s, e) =>
            {
                Win.SetStatus(CoreSettings.Release(Win.Paths, Win.Prefs, core, def));
                Rebuild();
            };
            open.Click += (s, e) => Win.OpenFolder(Path.GetDirectoryName(current));

            Stack.AddCard(card, layout.Y);
        }

        /// <summary>一行「标题 + 说明在左、下拉靠右」的内核选项；改动走暂存，点保存才写。</summary>
        protected void AddCoreOptionRow(CardLayout layout, CoreOption option, InstalledCore core, CoreDef def)
        {
            string kind = option.IsEnv ? "【环境变量】" : "【内核配置文件】";
            string key, persisted;
            Action<string> write;
            string path = null;

            if (option.IsEnv)
            {
                key = "core_" + def.Id + "_" + option.EnvKey;
                persisted = Win.Prefs.Get(key) ?? string.Empty;
                write = value => Win.Prefs.Set(key, value ?? string.Empty);
            }
            else
            {
                key = "coreini_" + def.Id + "_" + option.Key;
                path = OptionsPath(core, def);
                persisted = ReadIni(path, option.Key);
                write = value => WriteIni(path, option.Key, value);
            }

            int controlWidth = Theme.Px(320);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);
            string about = option.About ?? string.Empty;
            int aboutHeight = Theme.MeasureHeight(about, Theme.Small, captionWidth);

            // 标题 + 说明占左半边，下拉靠右，两边互不压住
            int blockHeight = Math.Max(Theme.Px(30), Theme.Px(24) + aboutHeight + Theme.Px(4));

            layout.Text(kind + " " + option.Label, layout.X, layout.Y, captionWidth, Theme.Px(22), Theme.Ink, Theme.Ui);
            layout.Text(about, layout.X, layout.Y + Theme.Px(23), captionWidth, aboutHeight, Theme.Dim, Theme.Small);

            bool usable = option.IsEnv || !string.IsNullOrEmpty(path);
            SlateCombo combo = StagedCombo(key, option.Label, option.Values, option.Labels,
                                           persisted, write, usable, 320);
            layout.Put(combo, layout.X + captionWidth + Theme.Px(18),
                       layout.Y + Math.Max(0, (blockHeight - Theme.Px(30)) / 2), controlWidth, Theme.Px(30));

            if (!usable)
                layout.Note("这个内核还没装好，找不到它自己的配置文件，这一项没法写。", Theme.Amber);

            layout.Y += blockHeight + Theme.Px(14);
        }

        /// <summary>
        /// 这个内核的「内核配置文件」项到底写进哪个文件。
        /// 统一走 CoreSettings.OptionsPath：收编了写共用目录里那份（和内核目录里那份是同一个文件），
        /// 没收编就写内核目录里那份；两边都没有就先建一个空文件。
        /// </summary>
        protected string OptionsPath(InstalledCore core, CoreDef def)
        {
            return CoreSettings.OptionsPath(Win.Paths, Win.Prefs, core, def);
        }

        protected static string ReadIni(string path, string key)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return string.Empty;
                return IniFile.Load(path).Get(null, key, string.Empty);
            }
            catch (Exception) { return string.Empty; }
        }

        /// <summary>
        /// 写一项。必须原地覆盖（SaveInPlace）：收编后的文件在共用目录和内核目录里是同一个文件，
        /// 「写临时文件再改名」会把硬链接断掉，内核就读回旧的了。
        /// </summary>
        protected static void WriteIni(string path, string key, string value)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (!File.Exists(path))
            {
                Fs.EnsureParent(path);
                Fs.WriteAllTextAtomic(path, "# 由豆姐SuperGTA启动器创建。\r\n");
            }
            IniFile ini = IniFile.Load(path);
            ini.Set(null, key, value ?? string.Empty);
            ini.SaveInPlace();
        }

        // ---------------------------------------------------------------- 常用控件（都走暂存）

        /// <summary>一个下拉：值改了只暂存，点保存才写。</summary>
        internal SlateCombo StagedCombo(string key, string label, string[] values, string[] labels,
                                          string persisted, Action<string> write, bool enabled = true, int width = 300)
        {
            var combo = new SlateCombo();
            string shown = ValueOf(key, persisted);
            int idx = Array.IndexOf(values, shown ?? string.Empty);
            _building = true;
            try { combo.SetItems(labels, Math.Max(0, idx)); }
            finally { _building = false; }
            combo.Enabled = enabled;
            combo.Width = Theme.Px(width);
            combo.Height = Theme.Px(30);
            combo.SelectedIndexChanged += (s, e) =>
            {
                int i = combo.SelectedIndex;
                if (i < 0 || i >= values.Length) return;
                Stage(key, label, persisted, values[i], write);
            };
            return combo;
        }

        /// <summary>一个开关：同上。</summary>
        internal SlateSwitch StagedSwitch(string key, string label, string persisted, Action<string> write, bool enabled = true)
        {
            string shown = ValueOf(key, persisted);
            var sw = new SlateSwitch
            {
                Checked = shown == "1" || string.Equals(shown, "true", StringComparison.OrdinalIgnoreCase),
                Enabled = enabled
            };
            sw.Size = new Size(Theme.Px(40), Theme.Px(26));
            sw.CheckedChanged += (s, e) => Stage(key, label, persisted, sw.Checked ? "1" : "0", write);
            return sw;
        }

        /// <summary>一个输入框：同上。</summary>
        internal SlateField StagedField(string key, string label, string persisted, Action<string> write,
                                          bool enabled = true, int width = 300, bool numeric = false)
        {
            string shown = ValueOf(key, persisted);
            var field = new SlateField(false, false, !enabled) { Text = shown };
            field.Size = new Size(Theme.Px(width), Theme.Px(30));
            field.TextChanged += (s, e) =>
            {
                string text = field.Text.Trim();
                if (numeric && text.Length > 0)
                {
                    double dummy;
                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out dummy))
                    {
                        Win.SetStatus(label + " 需要填数字。");
                        return;
                    }
                }
                Stage(key, label, persisted, text, write);
            };
            return field;
        }
    }
}
