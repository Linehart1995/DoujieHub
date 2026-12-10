using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 内核管理。
    ///
    /// 一个列表区管所有内核（内置的 + 你自己加的），可以多选、全选、取消全选，
    /// 也能把别的项目加进来；下面是更新区：先列版本、再下载、下载完才允许安装。
    /// 「当前内核能控制的设置」那张卡（环境变量）保持原样。
    /// </summary>
    internal sealed class CoresPage : PageBase
    {
        private CoreManager _cores;
        private CheckList _list;
        private readonly List<InstalledCore> _items = new List<InstalledCore>();
        private string _selectedId;
        private string _lastSignature;

        // ---- 更新区状态
        private List<CoreReleases.Release> _releases = new List<CoreReleases.Release>();

        /// <summary>上一次列版本的结果说明。整页重建后要靠它把失败原因带回来，不然会被默认提示盖掉。</summary>
        private string _releaseMessage;
        private string _updateCoreId;
        private string _customUrl = string.Empty;

        public CoresPage(MainWindow win) : base(win)
        {
        }

        public override void OnShown()
        {
            string sig = Signature();
            if (sig == _lastSignature) return;
            _lastSignature = sig;
            Rebuild();
        }

        private string Signature()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append(Branches.ExtensionActive(Win.Paths) ? "ext" : "base").Append('|');
                var cores = new CoreManager(Win.Paths);
                sb.Append(cores.ActiveId).Append('|');
                foreach (InstalledCore c in cores.List())
                    sb.Append(c.Def.Id).Append(':').Append(c.Ready ? '1' : '0')
                      .Append(':').Append(c.Version).Append(':').Append(c.Unanalyzed ? 'u' : 'a').Append(';');
                return sb.ToString();
            }
            catch (Exception)
            {
                return Guid.NewGuid().ToString();
            }
        }

        protected override void BuildContent()
        {
            Watch(Win.Paths.StateRoot + "cores");
            _cores = new CoreManager(Win.Paths);
            _cores.Bind(Win.Prefs);

            AddHeader("内核管理", "所有内核都在这里：内置的、你加进来的、还没装的。勾选可以做批量操作，下面可以更新任何一个。");
            BuildListCard();
            BuildUpdateCard();
        }

        // ================================================================== 列表

        private void BuildListCard()
        {
            var card = new SlateCard("内核列表", "cpu");
            var layout = new CardLayout(card);

            layout.Block(
                "勾选 = 批量操作的对象。「全选 / 取消全选」一次改全部。\r\n" +
                "· 内置 —— 启动器自带的登记，装了就能管\r\n" +
                "· 自定义 —— 你从别处加进来的，启动器按它的内容自己认出来的\r\n" +
                "· 未分析 —— 加进来之后还没做完整解析；点下面的「手动解析」或「联网解析」补上",
                Theme.Subtext);

            _items.Clear();
            _items.AddRange(_cores.List());

            var installedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (InstalledCore c in _items) installedIds.Add(c.Def.Id);
            foreach (CoreDef def in CoreRegistry.BuiltIn)
            {
                if (installedIds.Contains(def.Id)) continue;
                _items.Add(new InstalledCore
                {
                    Def = def,
                    Root = string.Empty,
                    BuiltIn = false,
                    Ready = false,
                    Version = "未安装"
                });
            }

            string active = _cores.ActiveId;
            var rows = new List<CheckItem>();
            foreach (InstalledCore core in _items)
            {
                bool isActive = string.Equals(core.Def.Id, active, StringComparison.OrdinalIgnoreCase);
                string name = (isActive ? "● " : "　") + core.Def.Title;

                string sub;
                if (core.Custom != null)
                    sub = core.Version + (string.IsNullOrEmpty(core.Root) ? "　·　未安装" : "　·　" + core.Root);
                else if (core.Ready)
                    sub = core.Version + "　·　" + (string.IsNullOrEmpty(core.Root) ? "（内置目录）" : core.Root);
                else
                    sub = string.IsNullOrEmpty(core.Root) ? "未安装" : "（缺主程序）" + core.Root;

                string tag;
                Color tagColor;
                if (core.Unanalyzed) { tag = "未分析"; tagColor = Theme.Amber; }
                else if (core.Custom != null) { tag = "自定义"; tagColor = Theme.Accent; }
                else if (isActive) { tag = "当前"; tagColor = Theme.Good; }
                else if (string.IsNullOrEmpty(core.Root)) { tag = "未安装"; tagColor = Theme.Dim; }
                else { tag = "内置"; tagColor = Theme.Subtext; }

                rows.Add(new CheckItem(name, sub, tag, tagColor, core));
            }

            int listH = Theme.Px(Math.Max(3, Math.Min(8, rows.Count)) * 44 + 8);
            _list = new CheckList(listH);
            _list.SetItems(rows);
            layout.Put(_list, layout.X, layout.Y, layout.W, listH);
            layout.Gap(listH + 12);

            layout.StartButtons();
            var bAll = layout.Button("全选", ButtonKind.Secondary, "check", 90, 32);
            var bNone = layout.Button("取消全选", ButtonKind.Secondary, "close", 116, 32);
            var bUse = layout.Button("设为当前内核", ButtonKind.Primary, "swap", 150, 32);
            layout.EndButtons();

            layout.StartButtons();
            var bAdd = layout.Button("添加内核…", ButtonKind.Primary, "plus", 132, 32);
            var bDel = layout.Button("删除所选", ButtonKind.Danger, "trash", 122, 32);
            var bMove = layout.Button("移动安装目录…", ButtonKind.Secondary, "folder", 168, 32);
            var bOpen = layout.Button("打开所在目录", ButtonKind.Ghost, "folder", 150, 32);
            layout.EndButtons();

            layout.StartButtons();
            var bBackup = layout.Button("备份所选", ButtonKind.Secondary, "save", 122, 32);
            var bRestore = layout.Button("恢复备份…", ButtonKind.Secondary, "upload", 132, 32);
            layout.EndButtons();

            layout.StartButtons();
            var bAnalyze = layout.Button("手动解析", ButtonKind.Secondary, "search", 122, 32);
            var bOnline = layout.Button("联网解析", ButtonKind.Secondary, "link", 122, 32);
            layout.EndButtons();

            Label detail = layout.Block(string.Empty, Theme.Faint);
            Stack.AddCard(card, layout.Y);

            Action<string> show = text =>
            {
                CardLayout.Measure(detail, text);
                Stack.Relayout();
            };

            bAll.Click += (s, e) => _list.SelectAll(true);
            bNone.Click += (s, e) => _list.ClearSelection();
            bUse.Click += (s, e) => Switch(Focused());
            bAdd.Click += async (s, e) => await AddCoreAsync();
            bDel.Click += (s, e) => DeleteSelected();
            bMove.Click += (s, e) => MoveSelected();
            bOpen.Click += (s, e) => { InstalledCore c = Focused(); if (c != null && !string.IsNullOrEmpty(c.Root)) Win.OpenFolder(c.Root); else Win.SetStatus("先勾一个已安装的内核。"); };
            bBackup.Click += (s, e) => BackupSelected();
            bRestore.Click += (s, e) => RestoreSelected();
            bAnalyze.Click += (s, e) => AnalyzeSelected(false);
            bOnline.Click += (s, e) => AnalyzeSelected(true);

            _list.SelectionChanged += (s, e) =>
            {
                InstalledCore c = Focused();
                show(DetailText(c));
                if (c != null) _selectedId = c.Def.Id;
            };

            show(DetailText(Focused()));
        }

        /// <summary>当前聚焦的那一个：优先用勾选里的第一个，没勾就用上次选中的。</summary>
        private InstalledCore Focused()
        {
            if (_list != null)
            {
                List<CheckItem> sel = _list.Selected();
                if (sel.Count > 0) return sel[0].Data as InstalledCore;
            }
            if (_selectedId == null) return null;
            foreach (InstalledCore c in _items)
                if (string.Equals(c.Def.Id, _selectedId, StringComparison.OrdinalIgnoreCase)) return c;
            return _items.Count > 0 ? _items[0] : null;
        }

        private List<InstalledCore> Checked()
        {
            var list = new List<InstalledCore>();
            if (_list == null) return list;
            foreach (CheckItem it in _list.Selected())
            {
                InstalledCore c = it.Data as InstalledCore;
                if (c != null) list.Add(c);
            }
            return list;
        }

        /// <summary>
        /// 装完 / 更新完：这个内核自己的配置文件默认收编进共用目录。
        /// 已经收编过的，内核目录里的原件被新包冲掉了，这里把新内容并进共用目录并重新接好。
        /// </summary>
        private void AfterInstall(string coreId, string targetDir)
        {
            // 修改器是按 mods 文件夹模式装的：模组库那份各内核通过 mods 联接都读得到，
            // 但 3.4.4 起的 Menyoo 还要主程序旁边有一份 menyooStuff，新装 / 更新完的内核得补上。
            // 不支持 mod 的内核（自己带 Menyoo 的 Mousse / Nerr、没有 mods 目录的）不会被动。
            try { MenyooUpdate.SyncToCore(Win.Paths, coreId, Win.AppendLog); }
            catch (Exception ex) { Win.AppendLog("给新内核补 Menyoo 文件失败：" + ex.Message); }

            // XeSS 外挂同理：外挂开关没关的话，新内核一并挂好，省得换过去还得手动挂一次。
            try
            {
                string mode = MfgUnlocker.NormalizeMode(Win.Prefs.Get(UpscalePage.PrefEnvMfgUnlocker));
                if (mode != MfgUnlocker.ModeOff)
                {
                    bool ok;
                    string msg = MfgUnlocker.Install(Win.Paths, coreId, out ok);
                    Win.AppendLog("XeSS 外挂 → 新内核「" + coreId + "」：" + msg);
                }
            }
            catch (Exception ex) { Win.AppendLog("给新内核挂 XeSS 外挂失败：" + ex.Message); }

            try
            {
                InstalledCore found = _cores.Find(coreId);
                CoreDef def = found != null ? found.Def : null;
                if (def == null || string.IsNullOrEmpty(def.SettingsFile)) return;

                string root = found != null && !string.IsNullOrEmpty(found.Root) ? found.Root : targetDir;
                var probe = new InstalledCore { Def = def, Root = root };

                // 游戏目录：新包里的 game-dir.txt 可能是旧的或者根本没带，这里按启动器记的目录同步一遍。
                string gameDir = Win.Settings != null ? Win.Settings.GameDir : null;
                List<string> touched = CoreGameDir.Sync(Win.Paths, new[] { probe }, gameDir, Win.AppendLog);
                if (touched.Count > 0) Win.AppendLog("[游戏目录] " + def.Title + " 的 game-dir.txt 已同步到 " + gameDir);

                string again = CoreSettings.ReAdopt(Win.Paths, Win.Prefs, probe, def);
                if (!string.IsNullOrEmpty(again))
                {
                    Win.AppendLog("配置重新收编：" + again);
                    Win.SetStatus(again);
                    return;
                }

                string adopt = CoreSettings.Adopt(Win.Paths, Win.Prefs, probe, def);
                Win.AppendLog("收编配置：" + adopt);
                Win.SetStatus(adopt);
            }
            catch (Exception ex)
            {
                Win.AppendLog("收编配置失败：" + ex.Message);
            }
        }
        private static string DetailText(InstalledCore core)
        {
            if (core == null) return "一个内核都没有。点「添加内核…」把别的项目加进来。";

            CoreDef def = core.Def;
            var text = new StringBuilder();
            text.AppendLine(def.Title + "　·　" + def.Vendor);
            if (!string.IsNullOrEmpty(def.About)) text.AppendLine(def.About);
            if (!string.IsNullOrEmpty(def.License)) text.AppendLine("许可：" + def.License);
            if (!string.IsNullOrEmpty(def.HomeUrl)) text.AppendLine("主页：" + def.HomeUrl);
            text.AppendLine("目录：" + (string.IsNullOrEmpty(core.Root) ? "（未安装）" : core.Root));
            text.AppendLine("主程序：" + (core.ProgramPath ?? "（没有）"));
            if (!def.CanDirectLaunch) text.AppendLine("⚠ " + def.LaunchNote);
            if (core.Custom != null)
            {
                text.AppendLine(core.Custom.Analyzed
                    ? "已解析：" + (string.IsNullOrEmpty(core.Custom.AnalysisNote) ? "（无备注）" : core.Custom.AnalysisNote)
                    : "还没解析：点「手动解析」（离线）或「联网解析」（离线 + 网络）补上。");
            }
            return text.ToString().TrimEnd();
        }

        // ---------------------------------------------------------------- 切换 / 删除 / 移动 / 备份 / 恢复

        private void Switch(InstalledCore core)
        {
            if (core == null) { Win.SetStatus("先勾一个内核。"); return; }
            if (!core.Ready)
            {
                SlateDialog.Info(this.Root, "这个内核还不能用",
                    "它的主程序不在：" + (core.ProgramPath ?? "未知路径") + "\r\n\r\n先把它装上，或者在下面更新区里给它下载一个版本。");
                return;
            }
            if (!core.Def.CanDirectLaunch && !core.BuiltIn)
            {
                if (SlateDialog.Confirm(this.Root, "这个内核不能由启动器代起",
                    (string.IsNullOrEmpty(core.Def.LaunchNote) ? "这个内核的启动方式启动器还不了解。" : core.Def.LaunchNote) +
                    "\r\n\r\n仍然把它设为当前内核吗？",
                    "仍然切换", "取消") != DialogResult.Yes) return;
            }
            try
            {
                _cores.SetActive(core.Def.Id);
                Win.AppendLog("内核切换：" + core.Def.Id);
                Win.SetStatus("已切到「" + core.Def.Title + "」。");
            }
            catch (Exception ex) { Win.SetStatus("切换失败：" + ex.Message); }
            _lastSignature = null;
            Rebuild();
        }

        private void DeleteSelected()
        {
            List<InstalledCore> sel = Checked();
            if (sel.Count == 0) { Win.SetStatus("先勾要删的内核。"); return; }

            var names = new StringBuilder();
            foreach (InstalledCore c in sel)
            {
                if (c.BuiltIn) continue;
                names.AppendLine("· " + c.Def.Title + (string.IsNullOrEmpty(c.Root) ? "（未安装，只删登记）" : "　" + c.Root));
            }
            if (names.Length == 0)
            {
                SlateDialog.Info(this.Root, "不能删", "内置的 LARP 是启动器自带的内核，删了启动器就不能用了。");
                return;
            }
            if (SlateDialog.Confirm(this.Root, "删除内核",
                "确定删除下面这些内核？它们的整个目录都会被删掉，建议先备份。\r\n\r\n" + names,
                "删除", "取消", true) != DialogResult.Yes) return;

            foreach (InstalledCore c in sel)
            {
                if (c.BuiltIn) continue;
                try
                {
                    _cores.Delete(c.Def.Id);
                    Win.AppendLog("删除内核：" + c.Def.Id);
                }
                catch (Exception ex) { Win.AppendLog("删除失败 " + c.Def.Id + "：" + ex.Message); }
            }
            Win.SetStatus("已删除 " + names.ToString().Split('\n').Length + " 项。");
            _lastSignature = null;
            Rebuild();
        }

        private void MoveSelected()
        {
            List<InstalledCore> sel = Checked();
            if (sel.Count != 1) { Win.SetStatus("「移动安装目录」一次只能对一个内核用，先只勾一个。"); return; }
            InstalledCore core = sel[0];
            if (core.BuiltIn) { SlateDialog.Info(this.Root, "不能移动", "内置的 LARP 目录启动器自己要用，不能搬。"); return; }
            if (string.IsNullOrEmpty(core.Root) || !Directory.Exists(core.Root))
            {
                SlateDialog.Info(this.Root, "还没装", "这个内核还没安装，没东西可搬。");
                return;
            }

            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选「" + core.Def.Title + "」的新位置（必须是一个空文件夹）";
                if (dialog.ShowDialog() != DialogResult.OK) return;

                string err = CoreInstaller.MoveInstallDir(Win.Paths, core.Def.Id, core.Root, dialog.SelectedPath, Win.AppendLog);
                if (err != null) { SlateDialog.Info(this.Root, "移动失败", err); return; }

                CoreCatalog.SetDirOverride(Win.Paths, core.Def.Id, dialog.SelectedPath);
                CustomCore custom = CoreCatalog.Find(Win.Paths, core.Def.Id);
                if (custom != null)
                {
                    custom.InstallDir = dialog.SelectedPath;
                    CoreCatalog.Upsert(Win.Paths, custom);
                }
                Win.AppendLog("移动安装目录：" + core.Def.Id + " → " + dialog.SelectedPath);
                Win.SetStatus("已搬到 " + dialog.SelectedPath);
            }
            _lastSignature = null;
            Rebuild();
        }

        private void BackupSelected()
        {
            List<InstalledCore> sel = Checked();
            if (sel.Count == 0) { Win.SetStatus("先勾要备份的内核。"); return; }
            int ok = 0;
            foreach (InstalledCore c in sel)
            {
                if (string.IsNullOrEmpty(c.Root) || !Directory.Exists(c.Root)) continue;
                try
                {
                    string zip = _cores.Backup(c.Def.Id);
                    Win.AppendLog("备份内核：" + c.Def.Id + " → " + zip);
                    ok++;
                }
                catch (Exception ex) { Win.AppendLog("备份失败 " + c.Def.Id + "：" + ex.Message); }
            }
            Win.SetStatus("已备份 " + ok + " 个内核到 backups\\cores\\。");
        }

        private void RestoreSelected()
        {
            List<InstalledCore> sel = Checked();
            if (sel.Count != 1) { Win.SetStatus("「恢复备份」一次只能对一个内核用，先只勾一个。"); return; }
            InstalledCore core = sel[0];
            if (core.BuiltIn) { SlateDialog.Info(this.Root, "不能恢复", "内置的 LARP 请到「画质与性能」页点「打开 LARP 更新页」处理。"); return; }

            List<string> backups = CoreInstaller.ListBackups(Win.Paths, core.Def.Id);
            if (backups.Count == 0)
            {
                SlateDialog.Info(this.Root, "没有备份", "backups\\cores\\ 里没有「" + core.Def.Id + "」的备份。先点「备份所选」。");
                return;
            }

            var names = new List<string>();
            foreach (string b in backups) names.Add(Path.GetFileName(b));
            string[] picked = PromptDialog.Ask(this.Root, "恢复备份",
                "把「" + core.Def.Title + "」恢复成哪个备份？当前版本会先自动备份一份。",
                PromptField.Choice("备份", names.ToArray(), 0));
            if (picked == null || picked.Length == 0) return;

            string zip = backups[Math.Min(names.IndexOf(picked[0]), backups.Count - 1)];
            string target = _cores.DirOf(core.Def.Id);
            string err = CoreInstaller.Restore(Win.Paths, core.Def.Id, target, zip, Win.AppendLog);
            if (err != null) { SlateDialog.Info(this.Root, "恢复失败", err); return; }
            Win.AppendLog("恢复内核：" + core.Def.Id + " ← " + zip);
            Win.SetStatus("已从备份恢复「" + core.Def.Title + "」。");
            _lastSignature = null;
            Rebuild();
        }

        // ================================================================== 添加内核

        private async Task AddCoreAsync()
        {
            string[] picked = PromptDialog.Ask(this.Root, "添加内核",
                "要加进来的是哪种东西？启动器会自己解包 / 识别它是什么内核。",
                PromptField.Choice("来源", new[]
                {
                    "一个文件夹（已经解好的内核）",
                    "一个压缩包（zip）",
                    "一个单文件（exe / dll / asi，可能内嵌了整合包）"
                }, 0));
            if (picked == null || picked.Length == 0) return;

            string path;
            if (picked[0].StartsWith("一个文件夹"))
            {
                using (var d = new FolderBrowserDialog())
                {
                    d.Description = "选那个内核的文件夹";
                    if (d.ShowDialog() != DialogResult.OK) return;
                    path = d.SelectedPath;
                }
            }
            else
            {
                using (var d = new OpenFileDialog())
                {
                    d.Filter = picked[0].StartsWith("一个压缩包")
                        ? "压缩包|*.zip|所有文件|*.*"
                        : "可执行文件|*.exe;*.dll;*.asi;*.bin|所有文件|*.*";
                    d.Title = "选要加进来的文件";
                    if (d.ShowDialog() != DialogResult.OK) return;
                    path = d.FileName;
                }
            }

            Win.SetStatus("正在识别…");
            string work = Path.Combine(Path.GetTempPath(), "doujie-identify-" + Guid.NewGuid().ToString("N"));
            CoreIdentity id = await Task.Run(() => CoreIdentify.Identify(path, work, Win.AppendLog));

            // ---- 它是不是启动器已经认识的内核？
            string builtInId = id.BuiltInId;
            string mode = "new";
            if (!string.IsNullOrEmpty(builtInId))
            {
                InstalledCore existing = _cores.Find(builtInId);
                if (existing != null && !string.IsNullOrEmpty(existing.Root) && Directory.Exists(existing.Root))
                {
                    string ask = "认出来这是「" + id.Title + "」（" + (string.IsNullOrEmpty(id.Version) ? "版本未知" : id.Version) + "），" +
                                 "而你本机已经装了一个「" + existing.Def.Title + "」（" + existing.Version + "）。\r\n\r\n" +
                                 "· 覆盖内核 —— 用这份替换掉已装的那份（旧的会先备份）\r\n" +
                                 "· 添加成新内核 —— 两个都留着，列表里多一项";
                    if (SlateDialog.Confirm(this.Root, "这是已装内核的另一个版本", ask,
                            "添加成新内核", "覆盖内核") != DialogResult.Yes)
                        mode = "overwrite";
                    else
                        mode = "new";
                }
                else
                {
                    string ask = "认出来这是「" + id.Title + "」（" + (string.IsNullOrEmpty(id.Version) ? "版本未知" : id.Version) + "），" +
                                 "属于启动器内置的内核。\r\n\r\n" +
                                 "· 装成内置内核 —— 用内置的登记，方便以后更新\r\n" +
                                 "· 添加成新内核 —— 单独存一份，列表里多一项";
                    if (SlateDialog.Confirm(this.Root, "这是内置内核", ask,
                            "装成内置内核", "添加成新内核") == DialogResult.Yes)
                        mode = "builtin";
                    else
                        mode = "new";
                }
            }
            else
            {
                string ask = "经验库里没有完全对应的内核，启动器是按特征推断的（把握 " + id.Confidence + "%）。\r\n\r\n" +
                             id.ToText() + "\r\n\r\n仍然把它添加成新内核吗？";
                if (SlateDialog.Confirm(this.Root, "添加成新内核", ask, "添加", "取消") != DialogResult.Yes) return;
            }

            string newId;
            if (mode == "overwrite" || mode == "builtin") newId = builtInId;
            else newId = CoreCatalog.NewId(Win.Paths, string.IsNullOrEmpty(id.FamilyId) ? Path.GetFileNameWithoutExtension(path) : id.FamilyId);

            string target = mode == "new"
                ? Path.Combine(Win.Paths.CoresRoot, Fs.SafeName(newId))
                : _cores.DirOf(newId);

            Win.SetStatus("正在安装…");
            CoreInstaller.InstallResult res = await Task.Run(() =>
                CoreInstaller.Install(Win.Paths, path, newId, target, Win.AppendLog));

            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception) { }

            if (!res.Ok)
            {
                SlateDialog.Info(this.Root, "添加失败", res.Message);
                return;
            }

            // ---- 登记：先标成「未分析」，等用户决定要不要现在做完整解析
            if (mode == "new")
            {
                CustomCore c = CustomCore.FromIdentity(res.Identity ?? id, newId);
                c.Analyzed = false;
                c.AnalysisNote = string.Empty;
                c.InstallDir = target;
                CoreCatalog.Upsert(Win.Paths, c);
            }

            Win.AppendLog("添加内核：" + newId + " ← " + path);
            AfterInstall(newId, target);
            _lastSignature = null;
            Rebuild();

            string steps = res.Steps.Count > 0 ? "\r\n\r\n" + string.Join("\r\n", res.Steps.ToArray()) : string.Empty;
            string msg = res.Message + steps +
                         "\r\n\r\n要不要现在做一次完整解析（读主程序字符串、环境变量、命令行、联网看项目说明）？" +
                         "\r\n\r\n· 开始分析 —— 现在就做\r\n· 稍后 —— 先关掉，列表里这一项会标成「未分析」，随时能点「手动解析」补上";
            if (SlateDialog.Confirm(this.Root, "已添加「" + newId + "」", msg, "开始分析", "稍后") == DialogResult.Yes)
            {
                InstalledCore added = _cores.Find(newId);
                AnalyzeCore(added, true);
            }
        }

        // ================================================================== 解析 / 联网解析

        private void AnalyzeSelected(bool online)
        {
            List<InstalledCore> sel = Checked();
            if (sel.Count == 0) { Win.SetStatus("先勾要解析的内核。"); return; }
            InstalledCore core = sel[0];
            AnalyzeCore(core, online);
        }

        private void AnalyzeCore(InstalledCore core, bool online)
        {
            if (core == null) return;
            if (string.IsNullOrEmpty(core.Root) || !Directory.Exists(core.Root))
            {
                SlateDialog.Info(this.Root, "还没装", "这个内核还没安装，没东西可解析。");
                return;
            }

            Win.SetStatus("正在解析…");
            CoreIdentity id = CoreIdentify.IdentifyDirectory(core.Root, Win.AppendLog);

            var t = new StringBuilder();
            t.AppendLine(id.ToText());

            if (online)
            {
                string url = !string.IsNullOrEmpty(id.HomeUrl) ? id.HomeUrl : core.Def.HomeUrl;
                if (string.IsNullOrEmpty(url))
                {
                    t.AppendLine();
                    t.AppendLine("【联网】这个内核没有记录项目主页，跳过联网部分。");
                }
                else
                {
                    Win.SetStatus("正在联网解析 " + url + " …");
                    try
                    {
                        List<CoreAnalyzer.Finding> f = CoreAnalyzer.Online(url, Win.AppendLog);
                        t.AppendLine();
                        t.AppendLine("【联网】" + url);
                        foreach (CoreAnalyzer.Finding x in f) t.AppendLine("  · " + x.Text);
                    }
                    catch (Exception ex)
                    {
                        t.AppendLine();
                        t.AppendLine("【联网】失败：" + ex.Message);
                    }
                }
            }

            // ---- 把结论写回登记
            CustomCore custom = core.Custom ?? CoreCatalog.Find(Win.Paths, core.Def.Id);
            if (custom != null)
            {
                custom.Analyzed = true;
                custom.AnalysisNote = (id.Known ? "认得：" + id.Title : "推断：" + id.Title) + "（" + id.Confidence + "%）" +
                                      (string.IsNullOrEmpty(id.Version) ? "" : "　" + id.Version);
                if (!string.IsNullOrEmpty(id.ProgramRel)) custom.ProgramRel = id.ProgramRel;
                if (!string.IsNullOrEmpty(id.EnvPrefix)) custom.EnvPrefix = id.EnvPrefix;
                if (!string.IsNullOrEmpty(id.RunVerb)) custom.RunVerb = id.RunVerb;
                if (id.Tail != null && id.Tail.Length > 0) custom.Tail = new List<string>(id.Tail);
                if (id.MidArgs != null && id.MidArgs.Length > 0) custom.MidArgs = new List<string>(id.MidArgs);
                if (id.ConfigFiles != null && id.ConfigFiles.Length > 0) custom.ConfigFiles = new List<string>(id.ConfigFiles);
                custom.CanDirectLaunch = id.CanDirectLaunch;
                if (!string.IsNullOrEmpty(id.Version)) custom.Version = id.Version;
                CoreCatalog.Upsert(Win.Paths, custom);
            }

            // ---- 游戏目录：解析时顺手把当前游戏目录同步进这个内核自己那份 game-dir.txt。
            // 不做这一步的话，用户绕开启动器直接跑内核自带脚本时读到的还是旧目录。
            string gameDir = Win.Settings != null ? Win.Settings.GameDir : null;
            List<string> gdTouched = CoreGameDir.Sync(Win.Paths, new[] { core }, gameDir, Win.AppendLog);
            string gdFrom;
            string gdNow = CoreGameDir.Read(core, out gdFrom);
            t.AppendLine();
            t.AppendLine("【游戏目录】启动器记的是：" + (string.IsNullOrEmpty(gameDir) ? "（还没选）" : gameDir));
            if (gdNow == null)
            {
                t.AppendLine("  · 这个内核不读 game-dir.txt，游戏目录由启动器启动时用环境变量注入。");
            }
            else
            {
                t.AppendLine("  · 它自己那份 " + gdFrom + " 现在是：" + gdNow +
                             (gdTouched.Count > 0 ? "（本次已同步）" : "（和启动器记的一致）"));
                if (!string.IsNullOrEmpty(gameDir) &&
                    !string.Equals(gdNow, gameDir, StringComparison.OrdinalIgnoreCase))
                    t.AppendLine("  · 警告：和启动器记的不一致，绕开启动器直接跑它自带脚本会读错目录。");
            }

            // ---- 配置文件与收编
            CoreDef def = core.Def;
            t.AppendLine();
            t.AppendLine("【配置文件与收编】");
            if (def == null || string.IsNullOrEmpty(def.SettingsFile))
            {
                t.AppendLine("  · 「" + (def != null ? def.Title : core.Root) + "」没有启动器能替它管的配置文件，收编不适用。");
            }
            else
            {
                bool adopted = CoreSettings.IsAdopted(Win.Paths, Win.Prefs, def.Id);
                t.AppendLine("  · 它自己的配置文件：" + def.SettingsFile);
                t.AppendLine("  · 启动器现在读的是：" + CoreSettings.EffectivePath(Win.Paths, Win.Prefs, core, def));
                t.AppendLine("  · 收编状态：" + (adopted ? "已收编（共用目录里那份在用）" : "还没收编（读内核目录里那份）"));
            }

            Win.SetStatus("解析完成：" + core.Def.Title);
            _lastSignature = null;
            Rebuild();
            SlateDialog.Info(this.Root, "解析结果 · " + core.Def.Title, t.ToString());

            OfferAdopt(core);
        }

        /// <summary>
        /// 解析完：这个内核自己的配置文件能收编的话，就问一句。
        /// 确认就收编；取消就原样不动，并告诉用户手动收编在哪做。
        /// </summary>
        private void OfferAdopt(InstalledCore core)
        {
            if (core == null || core.Def == null) return;
            CoreDef def = core.Def;

            string why = CoreSettings.WhyNotAdoptable(Win.Paths, Win.Prefs, core, def);
            if (why != null)
            {
                Win.AppendLog("解析后不提示收编：" + why);
                return;
            }

            string text =
                "「" + def.Title + "」自己的配置文件是 " + def.SettingsFile + "，可以收编进共用目录。\r\n\r\n" +
                "收编之后：\r\n" +
                "· 配置留在 coresettings\\" + def.Id + "\\ 里，内核更新、换分支、重装都冲不掉；\r\n" +
                "· 内核目录里那份会变成指向共用文件的硬链接，内核照旧按原路径读，进游戏照样生效；\r\n" +
                "· 原件先自动备份到 backups\\coresettings\\，退回时内容会传回内核目录。\r\n\r\n" +
                "现在收编吗？";

            if (SlateDialog.Confirm(this.Root, "要不要收编这个内核的配置", text,
                    "现在收编", "先不收编", false) == DialogResult.Yes)
            {
                string msg = CoreSettings.Adopt(Win.Paths, Win.Prefs, core, def);
                Win.AppendLog("收编配置：" + msg);
                Win.SetStatus(msg);
                _lastSignature = null;
                Rebuild();
                return;
            }

            SlateDialog.Info(this.Root, "先不收编",
                "好，这个内核的配置文件还留在它自己目录里，启动器读的就是那一份。\r\n\r\n" +
                "想收编的时候：侧边栏「内核选项」→ 顶部「给哪个内核改」选「" + def.Title +
                "」→ 拉到底「配置文件放在哪」那张卡 → 点「收编进共用目录」。\r\n\r\n" +
                "要退回也在同一张卡里点「退回内核自带目录」：内容会传回内核目录，共用目录里那份改名成 .disabled 停用。");
        }

        // ================================================================== 更新区

        private void BuildUpdateCard()
        {
            var card = new SlateCard("内核更新", "download");
            var layout = new CardLayout(card);

            layout.Block(
                "先选内核 → 点「检查更新」列出它的所有版本 → 在列表里选一个版本 → 点「下载」→ 下载完「安装此更新」才亮起来。\r\n" +
                "更新链接可以切：每个内核都配了主链接、备用链接和不走代理也能连的镜像；也可以自己贴一条链接再点「获取列表」。",
                Theme.Subtext);

            // ---- 选内核
            var coreLabels = new List<string>();
            var coreIds = new List<string>();
            foreach (InstalledCore c in _items)
            {
                coreIds.Add(c.Def.Id);
                coreLabels.Add(c.Def.Title);
            }
            if (coreIds.Count == 0)
            {
                layout.Note("还没有内核可以更新。", Theme.Dim);
                Stack.AddCard(card, layout.Y);
                return;
            }

            int defIndex = 0;
            if (_updateCoreId != null)
                for (int i = 0; i < coreIds.Count; i++)
                    if (string.Equals(coreIds[i], _updateCoreId, StringComparison.OrdinalIgnoreCase)) defIndex = i;
            if (defIndex >= coreIds.Count) defIndex = 0;
            _updateCoreId = coreIds[defIndex];

            var coreCombo = new SlateCombo();
            coreCombo.SetItems(coreLabels.ToArray(), defIndex);
            layout.Row("要更新的内核", coreCombo, 108, 30);

            // ---- 预置链接
            CoreDef def = CoreRegistry.Find(_updateCoreId);
            CustomCore custom = CoreCatalog.Find(Win.Paths, _updateCoreId);
            var urls = new List<string>();
            if (def != null) urls.AddRange(def.UpdateUrls);
            if (custom != null) foreach (string u in custom.UpdateUrls) if (!urls.Contains(u)) urls.Add(u);

            var urlLabels = new List<string>();
            for (int i = 0; i < urls.Count; i++)
                urlLabels.Add((i == 0 ? "主链接：" : i == urls.Count - 1 ? "镜像：" : "备用 " + i + "：") + urls[i]);
            urlLabels.Add("手填链接（用下面的输入框）");

            var urlCombo = new SlateCombo();
            urlCombo.SetItems(urlLabels.ToArray(), 0);
            layout.Row("更新链接", urlCombo, 108, 30);

            layout.Text("手填链接（发布页 / 接口 / 直接下载 zip 的地址都行）：",
                layout.X, layout.Y, layout.W, Theme.Px(20), Theme.Subtext, Theme.Small);
            layout.Gap(Theme.Px(24));

            var box = new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.Panel,
                ForeColor = Theme.Ink,
                Font = Theme.Ui
            };
            box.Text = _customUrl;
            layout.Put(box, layout.X, layout.Y, layout.W, Theme.Px(28));
            layout.Gap(Theme.Px(34));

            layout.StartButtons();
            var bCheck = layout.Button("检查更新", ButtonKind.Primary, "refresh", 122, 32);
            var bFetch = layout.Button("用手填链接获取列表", ButtonKind.Secondary, "list", 190, 32);
            var bHome = layout.Button("打开项目主页", ButtonKind.Ghost, "link", 150, 32);
            layout.EndButtons();

            // ---- 版本列表
            layout.Text("版本列表（选中一个再下载）：", layout.X, layout.Y, layout.W, Theme.Px(20), Theme.Subtext, Theme.Small);
            layout.Gap(Theme.Px(24));

            int listH = Theme.Px(5 * 30 + 6);
            ListBox versionList = Widgets.List(layout.W, listH);
            layout.Put(Widgets.Frame(versionList), layout.X, layout.Y, layout.W, listH);
            layout.Gap(listH + 12);

            Label detail = layout.Block(string.Empty, Theme.Faint);

            layout.StartButtons();
            SlateButton bDownload = layout.Button("下载所选版本", ButtonKind.Primary, "download", 158, 32);
            SlateButton bInstall = layout.Button("安装此更新", ButtonKind.Secondary, "check", 150, 32);
            SlateButton bDir = layout.Button("打开下载目录", ButtonKind.Ghost, "folder", 150, 32);
            layout.EndButtons();

            Stack.AddCard(card, layout.Y);

            Action<string> show = text =>
            {
                CardLayout.Measure(detail, text);
                Stack.Relayout();
            };

            Action UpdateButtons = () =>
            {
                int i = versionList.SelectedIndex;
                bool has = i >= 0 && i < _releases.Count;
                bDownload.Enabled = has;
                bInstall.Enabled = has && CoreReleases.IsDownloaded(Win.Paths, _updateCoreId, _releases[i]);
            };

            Action refill = () =>
            {
                versionList.Items.Clear();
                foreach (CoreReleases.Release r in _releases)
                {
                    string mark = CoreReleases.IsDownloaded(Win.Paths, _updateCoreId, r) ? "　✔已下载" : string.Empty;
                    versionList.Items.Add(r.Display + mark);
                }
                if (versionList.Items.Count > 0) versionList.SelectedIndex = 0;
                UpdateButtons();
            };

            bInstall.Enabled = false;
            versionList.SelectedIndexChanged += (s, e) => UpdateButtons();

            // 整页重建之后把上次列到的版本补回去，不然列表会空掉
            if (_releases.Count > 0)
            {
                foreach (CoreReleases.Release r in _releases)
                {
                    string mark = CoreReleases.IsDownloaded(Win.Paths, _updateCoreId, r) ? "　✔已下载" : string.Empty;
                    versionList.Items.Add(r.Display + mark);
                }
                versionList.SelectedIndex = 0;
            }

            coreCombo.SelectedIndexChanged += (s, e) =>
            {
                int i = coreCombo.SelectedIndex;
                if (i < 0 || i >= coreIds.Count) return;
                _updateCoreId = coreIds[i];
                _releases = new List<CoreReleases.Release>();
                _releaseMessage = null;
                _lastSignature = null;
                Rebuild();
            };

            urlCombo.SelectedIndexChanged += (s, e) =>
            {
                int i = urlCombo.SelectedIndex;
                box.Enabled = i == urlLabels.Count - 1;
            };

            bCheck.Click += async (s, e) =>
            {
                int ui = urlCombo.SelectedIndex;
                string url = (ui >= 0 && ui < urls.Count) ? urls[ui] : null;
                if (url == null)
                {
                    if (urls.Count == 0)
                        SlateDialog.Info(this.Root, "这个内核没有公开的更新地址",
                            "「" + (_updateCoreId ?? "") + "」是闭源 / 私发的包，网上没有能列版本的地址。\r\n\r\n" +
                            "· 拿到新包之后，用上面的「添加内核…」载进来，启动器会认出它是这个内核的另一个版本，问你覆盖还是新加一项\r\n" +
                            "· 或者自己贴一条直接的下载链接，点「用手填链接获取列表」");
                    else
                        Win.SetStatus("选的是「手填链接」，请在下面填一条再点「获取列表」。");
                    return;
                }
                await FetchReleasesAsync(url, show);
            };

            bFetch.Click += async (s, e) =>
            {
                string url = box.Text.Trim();
                if (url.Length == 0) { Win.SetStatus("先在上面填一条链接。"); return; }
                _customUrl = url;
                await FetchReleasesAsync(url, show);
            };

            bHome.Click += (s, e) =>
            {
                string home = def != null ? def.HomeUrl : (custom != null ? custom.HomeUrl : null);
                if (string.IsNullOrEmpty(home)) { Win.SetStatus("这个内核没有记录项目主页。"); return; }
                Win.OpenUrl(home);
            };

            bDownload.Click += async (s, e) => await DownloadSelectedAsync(versionList, refill, show);
            bInstall.Click += async (s, e) => await InstallSelectedAsync(versionList, show);
            bDir.Click += (s, e) => Win.OpenFolder(CoreReleases.DownloadDir(Win.Paths, _updateCoreId));

            show(!string.IsNullOrEmpty(_releaseMessage)
                ? _releaseMessage
                : (_releases.Count == 0
                    ? "还没列版本。点「检查更新」用预置链接，或者贴一条链接后点「用手填链接获取列表」。"
                    : "已列出 " + _releases.Count + " 个版本。"));
            UpdateButtons();
        }

        private async Task FetchReleasesAsync(string url, Action<string> show)
        {
            Win.SetStatus("正在读取版本列表…");
            string error = null;
            List<CoreReleases.Release> list = await Task.Run(() =>
            {
                string first = null;
                try
                {
                    // 先试选中的那条；它不通就顺延到其余预置链接（主链接 → 备用 → 镜像）
                    List<CoreReleases.Release> got = CoreReleases.FetchUrl(url);
                    if (got.Count > 0) return got;
                    first = url + "：没解析出任何版本。";
                }
                catch (Exception ex) { first = url + "：" + ex.Message; }

                // 选中的那条直接抛了（比如 api.github.com 未登录限流 403）也要继续试其余预置链接，
                // 以前这里直接 return，等于备用链接永远用不上。
                try
                {
                    CoreDef d = CoreRegistry.Find(_updateCoreId);
                    if (d != null && d.UpdateUrls != null && d.UpdateUrls.Length > 0)
                    {
                        string err2;
                        List<CoreReleases.Release> alt = CoreReleases.Fetch(d, out err2);
                        if (alt.Count > 0) return alt;
                        error = first + "\r\n" + err2;
                        return new List<CoreReleases.Release>();
                    }
                }
                catch (Exception ex) { error = first + "\r\n" + ex.Message; return new List<CoreReleases.Release>(); }

                error = first;
                return new List<CoreReleases.Release>();
            });

            if (list.Count == 0)
            {
                _releases = new List<CoreReleases.Release>();
                _releaseMessage = "没拿到版本列表：" + (error ?? "这条链接里没有可解析的发布。") +
                     "\r\n换一个链接（上面可以切备用链接 / 镜像），或者贴一条直接的下载链接。";
                Win.SetStatus("列版本失败：" + (error ?? "没有可解析的发布"));
                _lastSignature = null;
                Rebuild();
                return;
            }

            _releases = list;
            _releaseMessage = "已列出 " + list.Count + " 个版本。";
            Win.SetStatus("列到 " + list.Count + " 个版本。");
            _lastSignature = null;
            Rebuild();
        }

        private async Task DownloadSelectedAsync(ListBox versionList, Action refill, Action<string> show)
        {
            int i = versionList.SelectedIndex;
            if (i < 0 || i >= _releases.Count) return;
            CoreReleases.Release r = _releases[i];
            CoreReleases.Asset a = r.Best;
            if (a == null)
            {
                SlateDialog.Info(this.Root, "这个版本没有可下的包", "「" + r.Tag + "」里没有启动器能直接下载的成品包。");
                return;
            }

            string dest = CoreReleases.DownloadedPath(Win.Paths, _updateCoreId, r);
            CancellationToken token = Win.BeginRun("正在下载 " + a.Name + " …");
            try
            {
                long total;
                string err = await Task.Run(() => CoreInstaller.Download(a.Url, dest,
                    (frac, done, tot) => Win.ReportProgress(frac,
                        "正在下载 " + a.Name + "　" + Fs.HumanBytes(done) + " / " + Fs.HumanBytes(tot), done, tot),
                    token, out total), token);

                if (err != null)
                {
                    Win.SetStatus(err);
                    Win.AppendLog("下载失败 " + a.Url + "：" + err);
                    return;
                }
                Win.ReportProgress(1, "下载完成");
                Win.AppendLog("已下载：" + a.Name + " → " + dest);
                Win.SetStatus("已下载 " + a.Name + "，现在可以点「安装此更新」。");
                _lastSignature = null;
                Rebuild();
            }
            catch (Exception ex)
            {
                Win.SetStatus("下载失败：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
            }
        }

        private async Task InstallSelectedAsync(ListBox versionList, Action<string> show)
        {
            int i = versionList.SelectedIndex;
            if (i < 0 || i >= _releases.Count) return;
            CoreReleases.Release r = _releases[i];
            string pkg = CoreReleases.DownloadedPath(Win.Paths, _updateCoreId, r);
            if (string.IsNullOrEmpty(pkg) || !File.Exists(pkg))
            {
                Win.SetStatus("这个版本还没下载，先点「下载所选版本」。");
                return;
            }

            // ---- 先认一下这份包是不是给当前这个内核的
            Win.SetStatus("正在核对这份包…");
            string work = Path.Combine(Path.GetTempPath(), "doujie-check-" + Guid.NewGuid().ToString("N"));
            CoreIdentity id = await Task.Run(() => CoreIdentify.Identify(pkg, work, Win.AppendLog));
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception) { }

            string targetId = _updateCoreId;
            string builtInId = id.BuiltInId;
            bool same = string.IsNullOrEmpty(builtInId) ||
                        string.Equals(builtInId, _updateCoreId, StringComparison.OrdinalIgnoreCase) ||
                        SameFamily(builtInId, _updateCoreId);

            if (!same)
            {
                string ask = "这份包认出来是「" + id.Title + "」，不是你现在选的「" + _updateCoreId + "」。\r\n\r\n" +
                             "· 装到它对应的内核 —— 装成「" + builtInId + "」\r\n" +
                             "· 添加成新内核 —— 不动现有的，列表里多一项";
                if (SlateDialog.Confirm(this.Root, "这份包不属于当前内核", ask,
                        "装到对应的内核", "添加成新内核") == DialogResult.Yes)
                    targetId = builtInId;
                else
                    targetId = CoreCatalog.NewId(Win.Paths, builtInId);
            }

            string target = _cores.DirOf(targetId);
            Win.SetStatus("正在安装…");
            CoreInstaller.InstallResult res = await Task.Run(() =>
                CoreInstaller.Install(Win.Paths, pkg, targetId, target, Win.AppendLog));

            if (!res.Ok)
            {
                SlateDialog.Info(this.Root, "安装失败", res.Message);
                return;
            }

            CustomCore custom = CoreCatalog.Find(Win.Paths, targetId);
            if (custom != null || !string.Equals(targetId, _updateCoreId, StringComparison.OrdinalIgnoreCase))
            {
                CustomCore c = custom ?? CustomCore.FromIdentity(res.Identity ?? id, targetId);
                c.InstallDir = target;
                if (string.IsNullOrEmpty(c.Version) && res.Identity != null) c.Version = res.Identity.Version;
                CoreCatalog.Upsert(Win.Paths, c);
            }

            Win.AppendLog("安装更新：" + targetId + " ← " + pkg);
            AfterInstall(targetId, target);
            Win.SetStatus(res.Message);
            _lastSignature = null;
            Rebuild();
            SlateDialog.Info(this.Root, "安装完成",
                res.Message + (res.Steps.Count > 0 ? "\r\n\r\n" + string.Join("\r\n", res.Steps.ToArray()) : string.Empty));
        }

        private static bool SameFamily(string a, string b)
        {
            CoreFamily fa = CoreKnowledge.FindByBuiltIn(a);
            CoreFamily fb = CoreKnowledge.FindByBuiltIn(b);
            return fa != null && fb != null && string.Equals(fa.Id, fb.Id, StringComparison.OrdinalIgnoreCase);
        }

    }
}
