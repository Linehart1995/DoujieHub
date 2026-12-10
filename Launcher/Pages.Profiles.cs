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
    /// 配置档：游戏存档、游戏设置、内核设置、缓存与日志。
    ///
    /// 存档和游戏设置跟内核无关（实测五个内核都把 &lt;前缀&gt;_DATA_DIR 指向「存档 + 游戏设置」那一个目录），
    /// 所以全部内核共用一份，换内核不用搬档；内核自己的设置按内核分开存。
    /// </summary>
    internal sealed class ProfilesPage : PageBase
    {
        private CoreManager _cores;

        // ---- 存档槽位（多份存档可以来回切）
        private ListBox _saveList;
        private Label _saveDetail;
        private readonly List<string> _saveNames = new List<string>();

        // ---- 内核设置
        private string _coreId = string.Empty;
        private List<string> _coreIds = new List<string>();
        private ListBox _settingsList;
        private Label _settingsDetail;
        private readonly List<string> _settingsNames = new List<string>();

        // ---- 缓存
        private string _cacheCoreId = string.Empty;
        private Label _cacheDetail;

        public ProfilesPage(MainWindow win) : base(win)
        {
        }

        public override void OnShown()
        {
            Rebuild();
        }

        protected override void BuildContent()
        {
            Watch(Win.Paths.ProfilesRoot);
            Watch(Win.Paths.SavesDir);
            Watch(CoreData.CoreSettingsRoot(Win.Paths));
            _cores = new CoreManager(Win.Paths);

            AddHeader("配置档", "游戏存档、游戏设置、内核设置、缓存与日志。");

            BuildGameDataCard();
            BuildGameSettingsCard();
            BuildCoreSettingsCard();
            BuildCacheCard();

            var note = new SlateCard("说明", "info");
            var layout = new CardLayout(note);
            layout.Note(CoreData.Describe(Win.Paths), Theme.Subtext);
            layout.Note("· 存档和游戏设置是所有内核共用的：换内核、装新内核都不用搬档，装的时候启动器已经把每个内核的 data\\ 接到同一个目录上了。\r\n" +
                        "· 内核设置是每个内核一份：不同内核的 options.ini / jaxe.ini / victory.toml / doomsday.toml 互相不能通用，所以按内核分开存。\r\n" +
                        "· 内核设置库里可以留着「内核已经不在了」的配置档，下拉里照样能选到，方便你以后把同一个内核装回来。",
                        Theme.Faint);
            Stack.AddCard(note, layout.Y);
        }

        // ================================================================== 共用游戏数据（存档）

        private void BuildGameDataCard()
        {
            var card = new SlateCard("游戏存档（所有内核共用）", "save");
            var layout = new CardLayout(card);

            string shared = CoreData.GameDataRoot(Win.Paths);
            layout.Block("共用目录：" + shared + "\r\n" +
                         "每个内核目录下的 data\\ 都指向这里，所以用哪个内核启动，读到的都是同一份存档。",
                         Theme.Subtext);

            List<string> names = Win.Profiles.ListSaveProfiles();
            string current = Current(true);
            var display = new List<string>();
            foreach (string name in names)
            {
                string describe = Win.Profiles.DescribeSaveProfile(name);
                display.Add((name == current ? "● " : "　") + name + "　·　" + describe);
            }

            ListBox list = Widgets.List(layout.W, Theme.Px(Math.Max(3, Math.Min(6, names.Count)) * 30 + 6));
            foreach (string line in display) list.Items.Add(line);
            var frame = Widgets.Frame(list);
            layout.Put(frame, layout.X, layout.Y, layout.W, list.Height + 2);
            layout.Gap(list.Height + 12);

            Label detail = layout.Value("", Theme.Subtext, Theme.Small, 40);
            _saveList = list;
            _saveDetail = detail;
            _saveNames.Clear();
            _saveNames.AddRange(names);

            layout.StartButtons();
            var use = layout.Button("切换到所选", ButtonKind.Primary, "swap", 128, 32);
            var backup = layout.Button("把当前内容备份到所选", ButtonKind.Secondary, "save", 206, 32);
            var create = layout.Button("新建", ButtonKind.Ghost, "plus", 84, 32);
            var rename = layout.Button("重命名", ButtonKind.Ghost, "edit", 96, 32);
            var remove = layout.Button("删除", ButtonKind.Danger, "trash", 84, 32);
            var open = layout.Button("打开目录", ButtonKind.Ghost, "folder", 110, 32);
            layout.EndButtons();

            layout.StartButtons();
            var zip = layout.Button("整个游戏数据打包备份", ButtonKind.Ghost, "download", 196, 32);
            var restore = layout.Button("从备份包恢复", ButtonKind.Ghost, "upload", 150, 32);
            var openShared = layout.Button("打开共用目录", ButtonKind.Ghost, "folder", 136, 32);
            layout.EndButtons();
            layout.Note("「整个游戏数据打包备份」会把存档 + 游戏设置一起打成 zip（存到 backups\\gamedata\\）。恢复会先覆盖当前内容，请确认。",
                        Theme.Faint);

            layout.StartButtons();
            var importDir = layout.Button("导入存档到所选档位", ButtonKind.Secondary, "upload", 186, 32);
            var importZip = layout.Button("从 zip 导入到所选档位", ButtonKind.Secondary, "upload", 196, 32);
            var exportBtn = layout.Button("从所选档位导出", ButtonKind.Secondary, "download", 156, 32);
            layout.EndButtons();
            layout.Note("导入不认外壳：来源里只要有 saves\\（套在 data\\、7952987A\\、别的启动器的目录里都行）就会自动搬成启动器的结构，" +
                        "并覆盖所选档位里同名的存档文件。导出写成一个内核自己认的 data\\ 布局。", Theme.Faint);

            list.SelectedIndexChanged += (s, e) => UpdateSaveDetail();
            use.Click += (s, e) => SwitchSave(SelectedSaveName());
            backup.Click += (s, e) => BackupSave(SelectedSaveName());
            create.Click += (s, e) => CreateSave();
            rename.Click += (s, e) => RenameSave(SelectedSaveName());
            remove.Click += (s, e) => DeleteSave(SelectedSaveName());
            open.Click += (s, e) => Win.OpenFolder(Win.Profiles.SaveRoot);
            zip.Click += (s, e) => BackupAllGameData();
            restore.Click += (s, e) => RestoreAllGameData();
            openShared.Click += (s, e) => Win.OpenFolder(shared);
            importDir.Click += (s, e) => ImportSave(SelectedSaveName(), false);
            importZip.Click += (s, e) => ImportSave(SelectedSaveName(), true);
            exportBtn.Click += (s, e) => ExportSave(SelectedSaveName());

            Stack.AddCard(card, layout.Y);
            UpdateSaveDetail();
        }

        private string Current(bool save)
        {
            string value = save ? Win.Settings.SaveProfile : Win.Settings.ConfigProfile;
            return string.IsNullOrEmpty(value) ? ProfileManager.DefaultName : value;
        }

        private string SelectedSaveName()
        {
            if (_saveList == null || _saveList.SelectedIndex < 0 || _saveList.SelectedIndex >= _saveNames.Count) return null;
            return _saveNames[_saveList.SelectedIndex];
        }

        private void UpdateSaveDetail()
        {
            if (_saveDetail == null) return;
            string name = SelectedSaveName();
            if (name == null)
            {
                _saveDetail.Text = "先在上方选择一个存档配置档。";
                _saveDetail.ForeColor = Theme.Dim;
                return;
            }
            _saveDetail.Text = name + (name == Current(true) ? "（当前）" : string.Empty) + "　·　" +
                               Win.Profiles.DescribeSaveProfile(name) + "　·　" + Win.Profiles.SaveProfileDir(name);
            _saveDetail.ForeColor = Theme.Subtext;
        }

        private void SwitchSave(string name)
        {
            if (name == null) { Win.SetStatus("先选择一个存档配置档。"); return; }
            string current = Current(true);
            if (name == current) { Win.SetStatus("已经在使用「" + name + "」。"); return; }
            try
            {
                Win.Profiles.SwitchSaveProfile(name, current);
                Win.Settings.SaveProfile = name;
                Win.SaveSettings();
                Win.AppendLog("存档配置档切换：" + current + " → " + name);
                Win.SetStatus("已切换到「" + name + "」。");
            }
            catch (Exception ex) { Win.SetStatus("切换失败：" + ex.Message); }
            Win.RefreshAll();
            Rebuild();
        }

        private void BackupSave(string name)
        {
            if (name == null) { Win.SetStatus("先选择一个存档配置档。"); return; }
            try
            {
                Win.Profiles.BackupCurrentToSaveProfile(name);
                Win.SetStatus("已把当前存档备份到「" + name + "」。");
            }
            catch (Exception ex) { Win.SetStatus("备份失败：" + ex.Message); }
            Rebuild();
        }

        private void CreateSave()
        {
            string name = PromptDialog.AskName(this.Root, "新建存档配置档", "新配置档会先创建为空，之后可以「把当前内容备份到所选」。");
            if (string.IsNullOrEmpty(name)) return;
            name = Fs.SafeName(name.Trim());
            if (name.Length == 0) return;
            try
            {
                Win.Profiles.CreateSaveProfile(name);
                Win.SetStatus("已创建存档配置档「" + name + "」。");
            }
            catch (Exception ex) { Win.SetStatus("创建失败：" + ex.Message); }
            Rebuild();
        }

        private void RenameSave(string name)
        {
            if (name == null) { Win.SetStatus("先选择一个存档配置档。"); return; }
            string newName = PromptDialog.AskName(this.Root, "重命名存档配置档", "把「" + name + "」改成：", name);
            if (string.IsNullOrEmpty(newName)) return;
            newName = Fs.SafeName(newName.Trim());
            if (newName.Length == 0 || newName == name) return;
            try
            {
                Win.Profiles.RenameSaveProfile(name, newName);
                if (Current(true) == name) Win.Settings.SaveProfile = newName;
                Win.SaveSettings();
                Win.SetStatus("已重命名为「" + newName + "」。");
            }
            catch (Exception ex) { Win.SetStatus("重命名失败：" + ex.Message); }
            Win.RefreshAll();
            Rebuild();
        }

        private void DeleteSave(string name)
        {
            if (name == null) { Win.SetStatus("先选择一个存档配置档。"); return; }
            if (name == Current(true))
            {
                SlateDialog.Info(this.Root, "不能删除当前配置档", "「" + name + "」正在使用中，先切换到别的配置档再删除。");
                return;
            }
            if (SlateDialog.Confirm(this.Root, "删除存档配置档", "确定删除「" + name + "」？该配置档里的存档会一起删除。", "删除", "取消", true) != DialogResult.Yes)
                return;
            try
            {
                Win.Profiles.DeleteSaveProfile(name);
                Win.SetStatus("已删除「" + name + "」。");
            }
            catch (Exception ex) { Win.SetStatus("删除失败：" + ex.Message); }
            Rebuild();
        }

        private void BackupAllGameData()
        {
            try
            {
                string dir = Path.Combine(Win.Paths.BackupsRoot, "gamedata");
                Fs.EnsureDir(dir);
                string zip = Path.Combine(dir, "gamedata-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
                if (CoreData.BackupGameData(Win.Paths, zip))
                {
                    Win.AppendLog("游戏数据备份：" + zip);
                    Win.SetStatus("已打包到 " + zip);
                }
                else Win.SetStatus("打包失败：共用游戏数据目录是空的。");
            }
            catch (Exception ex) { Win.SetStatus("打包失败：" + ex.Message); }
        }

        private void RestoreAllGameData()
        {
            List<string> list = CoreData.ListBackups(Win.Paths, "gamedata", "gamedata-");
            if (list.Count == 0)
            {
                SlateDialog.Info(this.Root, "没有备份包", "先点「整个游戏数据打包备份」做一份。");
                return;
            }
            var labels = new List<string>();
            foreach (string f in list)
                labels.Add(Path.GetFileName(f) + "　" + CoreVault.Fmt(new FileInfo(f).Length));
            var field = PromptField.Choice("备份包", labels.ToArray(), 0);
            string[] pick = PromptDialog.Ask(this.Root, "从备份包恢复游戏数据",
                "恢复会先把当前的存档和游戏设置整个覆盖掉。建议先做一份新的备份。", field);
            if (pick == null) return;
            int index = Array.IndexOf(labels.ToArray(), pick[0]);
            if (index < 0) return;

            if (SlateDialog.Confirm(this.Root, "恢复游戏数据",
                "用「" + Path.GetFileName(list[index]) + "」覆盖当前的全部存档和游戏设置？", "覆盖", "取消", true) != DialogResult.Yes)
                return;
            try
            {
                if (CoreData.RestoreGameData(Win.Paths, list[index]))
                {
                    Win.AppendLog("游戏数据已从备份恢复：" + list[index]);
                    Win.SetStatus("已恢复。");
                }
                else Win.SetStatus("恢复失败：备份包读不出来。");
            }
            catch (Exception ex) { Win.SetStatus("恢复失败：" + ex.Message); }
            Rebuild();
        }

        /// <summary>把别的内核 / 别的启动器 / 自己拷出来的存档导入到所选档位，自动套成启动器的结构。</summary>
        private void ImportSave(string name, bool zip)
        {
            if (string.IsNullOrEmpty(name))
            {
                Win.SetStatus("先在上面选一个档位。");
                return;
            }

            string source;
            if (zip)
            {
                using (var d = new OpenFileDialog { Filter = "zip 包 (*.zip)|*.zip" })
                {
                    if (d.ShowDialog() != DialogResult.OK) return;
                    source = d.FileName;
                }
            }
            else
            {
                using (var d = new FolderBrowserDialog())
                {
                    d.Description = "选存档所在的目录（里面只要有 saves\\ 就行，套几层壳都可以）";
                    if (d.ShowDialog() != DialogResult.OK) return;
                    source = d.SelectedPath;
                }
            }

            string slot = Win.Profiles.SaveProfileDir(name);
            bool ok;
            string msg = SavePort.Import(source, slot, out ok);
            Win.AppendLog("存档导入：" + msg);
            Win.SetStatus(msg);
            if (ok) Rebuild();
        }

        /// <summary>把所选档位导出成一个内核自己认的 data\ 布局。</summary>
        private void ExportSave(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                Win.SetStatus("先在上面选一个档位。");
                return;
            }

            using (var d = new FolderBrowserDialog())
            {
                d.Description = "选导出到哪个目录（会在里面建一个 7952987A\\）";
                if (d.ShowDialog() != DialogResult.OK) return;

                bool ok;
                string msg = SavePort.Export(Win.Profiles.SaveProfileDir(name), d.SelectedPath, out ok);
                Win.AppendLog("存档导出：" + msg);
                Win.SetStatus(msg);
            }
        }

        // ================================================================== 共用游戏设置

        private void BuildGameSettingsCard()
        {
            var card = new SlateCard("游戏设置（所有内核共用）", "sliders");
            var layout = new CardLayout(card);

            string ini = CoreData.GameSettingsIni(Win.Paths);
            string xml = CoreData.GameSettingsXml(Win.Paths);

            var lines = new List<string>();
            lines.Add("图形设置：settings.ini　" + (File.Exists(ini) ? CoreVault.Fmt(new FileInfo(ini).Length) : "（还没有，游戏里改一次设置就会生成）"));
            lines.Add("settings.xml：　　" + (File.Exists(xml) ? CoreVault.Fmt(new FileInfo(xml).Length) : "（还没有）"));
            layout.Block(string.Join("\r\n", lines.ToArray()), Theme.Subtext);
            layout.Block("这两份是游戏自己的设置，跟用哪个内核无关 —— 所有内核读的都是同一份。", Theme.Faint);

            layout.StartButtons();
            var openDir = layout.Button("打开所在目录", ButtonKind.Ghost, "folder", 136, 32);
            var openIni = layout.Button("用记事本打开 settings.ini", ButtonKind.Ghost, "edit", 214, 32);
            layout.EndButtons();
            layout.Note("在游戏里改过的画质选项就存在 settings.ini 里；想把它整体备份或换回来，用上面「游戏存档」卡里的打包 / 恢复。", Theme.Faint);

            openDir.Click += (s, e) => Win.OpenFolder(CoreData.TitleDir(Win.Paths));
            openIni.Click += (s, e) =>
            {
                if (File.Exists(ini)) Win.OpenFile(ini);
                else Win.SetStatus("settings.ini 还没有：进游戏改一次画质设置就会生成。");
            };

            Stack.AddCard(card, layout.Y);
        }

        // ================================================================== 内核设置（按内核分）

        private void BuildCoreSettingsCard()
        {
            var card = new SlateCard("内核设置（每个内核一份）", "layers");
            var layout = new CardLayout(card);

            layout.Block("内核自己的设置文件（options.ini / jaxe.ini / victory.toml / doomsday.toml / bindings.ini …）每个内核都不一样，" +
                         "不能共用，所以按内核分开存在 coresettings\\<内核名>\\ 下面。", Theme.Subtext);

            // ---- 内核下拉：已装的 + 库里还留着的
            var ids = new List<string>();
            var labels = new List<string>();
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (InstalledCore c in _cores.List())
            {
                if (string.IsNullOrEmpty(c.Root) || !Directory.Exists(c.Root)) continue;
                ids.Add(c.Def.Id);
                installed.Add(c.Def.Id);
                labels.Add(c.Def.Title + (c.Ready ? string.Empty : "（内核不完整）"));
            }
            foreach (string id in CoreData.ListCoreSettingsIds(Win.Paths))
            {
                if (installed.Contains(id)) continue;
                ids.Add(id);
                CoreDef d = CoreRegistry.Find(id);
                labels.Add((d != null ? d.Title : id) + "（内核已不在，只有配置档）");
            }
            if (ids.Count == 0)
            {
                layout.Note("还没有任何内核，也没有内核设置库。", Theme.Dim);
                Stack.AddCard(card, layout.Y);
                return;
            }

            // 用户在下面拉过别的内核就记住，别每次重绘都跳回「当前内核」——那会让人以为下拉根本切不动。
            int selected = string.IsNullOrEmpty(_coreId)
                ? -1
                : ids.FindIndex(x => string.Equals(x, _coreId, StringComparison.OrdinalIgnoreCase));
            if (selected < 0)
            {
                selected = ids.FindIndex(x => string.Equals(x, _cores.ActiveId, StringComparison.OrdinalIgnoreCase));
                if (selected < 0) selected = 0;
            }
            _coreId = ids[selected];
            _coreIds = ids;

            var combo = new SlateCombo();
            combo.SetItems(labels.ToArray(), selected);
            combo.Width = Theme.Px(380);
            combo.Height = Theme.Px(30);
            combo.SelectedIndexChanged += (s, e) =>
            {
                int i = combo.SelectedIndex;
                if (i < 0 || i >= _coreIds.Count) return;
                _coreId = _coreIds[i];
                Rebuild();
            };
            layout.Put(combo, layout.X + layout.W - Theme.Px(380), layout.Y, Theme.Px(380), Theme.Px(30));
            layout.Text("看哪个内核", layout.X, layout.Y + Theme.Px(5), layout.W - Theme.Px(400), Theme.Px(22), Theme.Ink, Theme.Ui);
            layout.Gap(Theme.Px(40));

            // ---- 这个内核的设置文件列表
            InstalledCore core = _cores.Find(_coreId);
            string libDir = CoreData.CoreSettingsDir(Win.Paths, _coreId);
            var rows = new List<string>();
            _settingsNames.Clear();

            List<string> live = core != null && Directory.Exists(core.Root)
                ? CoreData.CoreSettingsFiles(core) : new List<string>();
            var all = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string r in live) all.Add(r);
            if (Directory.Exists(libDir))
                foreach (string f in Directory.GetFiles(libDir, "*", SearchOption.AllDirectories))
                    all.Add(f.Substring(libDir.Length).TrimStart('\\', '/'));

            foreach (string rel in all)
            {
                string livePath = core != null && !string.IsNullOrEmpty(core.Root) ? Path.Combine(core.Root, rel) : null;
                string libPath = Path.Combine(libDir, rel);
                bool inLive = livePath != null && File.Exists(livePath);
                bool inLib = File.Exists(libPath);
                string size = inLib ? CoreVault.Fmt(new FileInfo(libPath).Length) : "—";
                string state = (inLive ? "内核里●" : "内核里○") + "　" + (inLib ? "库里●" : "库里○");
                rows.Add(rel + "　" + size + "　" + state);
                _settingsNames.Add(rel);
            }

            ListBox list = Widgets.List(layout.W, Theme.Px(Math.Max(3, Math.Min(8, rows.Count)) * 30 + 6));
            foreach (string r in rows) list.Items.Add(r);
            var frame = Widgets.Frame(list);
            layout.Put(frame, layout.X, layout.Y, layout.W, list.Height + 2);
            layout.Gap(list.Height + 12);
            _settingsList = list;

            // 详情固定三行（文件 / 内核里 / 库里），高度要按三行给够，不然会被下面的按钮压住
            Label detail = layout.Value("", Theme.Subtext, Theme.Small, 60);
            _settingsDetail = detail;
            list.SelectedIndexChanged += (s, e) => UpdateSettingsDetail();

            layout.StartButtons();
            var adopt = layout.Button("收编（内核 → 库）", ButtonKind.Primary, "download", 190, 32);
            var push = layout.Button("下发（库 → 内核）", ButtonKind.Secondary, "upload", 190, 32);
            layout.EndButtons();
            layout.StartButtons();
            var backupLib = layout.Button("备份库", ButtonKind.Ghost, "save", 96, 32);
            var restoreLib = layout.Button("恢复库", ButtonKind.Ghost, "upload", 96, 32);
            var openLib = layout.Button("打开库目录", ButtonKind.Ghost, "folder", 124, 32);
            var openCore = layout.Button("打开内核目录", ButtonKind.Ghost, "folder", 136, 32);
            layout.EndButtons();
            layout.Note("「收编」= 把这个内核现在正在用的设置文件复制进库；「下发」= 把库里的写回内核目录，让它真的生效。\r\n" +
                        "库目录：" + libDir,
                        Theme.Faint);

            adopt.Click += (s, e) => AdoptCoreSettings();
            push.Click += (s, e) => PushCoreSettings();
            backupLib.Click += (s, e) => BackupCoreSettingsLib();
            restoreLib.Click += (s, e) => RestoreCoreSettingsLib();
            openLib.Click += (s, e) => Win.OpenFolder(libDir);
            openCore.Click += (s, e) =>
            {
                if (core != null && Directory.Exists(core.Root)) Win.OpenFolder(core.Root);
                else Win.SetStatus("这个内核已经不在了，只剩库里的配置档。");
            };

            Stack.AddCard(card, layout.Y);
            UpdateSettingsDetail();
        }

        private void UpdateSettingsDetail()
        {
            if (_settingsDetail == null) return;
            int i = _settingsList == null ? -1 : _settingsList.SelectedIndex;
            if (i < 0 || i >= _settingsNames.Count)
            {
                _settingsDetail.Text = "先在上方选择一个设置文件。";
                _settingsDetail.ForeColor = Theme.Dim;
                return;
            }
            string rel = _settingsNames[i];
            InstalledCore core = _cores.Find(_coreId);
            string libPath = Path.Combine(CoreData.CoreSettingsDir(Win.Paths, _coreId), rel);
            var t = new StringBuilder();
            t.AppendLine("文件：" + rel);
            t.AppendLine("内核里：" + (core != null && !string.IsNullOrEmpty(core.Root)
                ? Path.Combine(core.Root, rel) + (File.Exists(Path.Combine(core.Root, rel)) ? string.Empty : "（没有）")
                : "（内核已不在）"));
            t.Append("库里　：" + libPath + (File.Exists(libPath) ? string.Empty : "（没有）"));
            _settingsDetail.Text = t.ToString();
            _settingsDetail.ForeColor = Theme.Subtext;
        }

        private void AdoptCoreSettings()
        {
            InstalledCore core = _cores.Find(_coreId);
            if (core == null || !Directory.Exists(core.Root))
            {
                Win.SetStatus("这个内核已经不在了，没法收编。");
                return;
            }
            CoreData.SettingsResult r = CoreData.AdoptCoreSettings(Win.Paths, core);
            Win.AppendLog("收编内核设置：" + _coreId + "　" + r.Message);
            Win.SetStatus(r.Message);
            Rebuild();
        }

        private void PushCoreSettings()
        {
            InstalledCore core = _cores.Find(_coreId);
            if (core == null || !Directory.Exists(core.Root))
            {
                Win.SetStatus("这个内核已经不在了，没法下发。");
                return;
            }
            if (SlateDialog.Confirm(this.Root, "下发内核设置",
                "把库里「" + _coreId + "」的设置写回内核目录？\r\n会覆盖这个内核现在正在用的设置文件。",
                "覆盖", "取消", true) != DialogResult.Yes) return;

            CoreData.SettingsResult r = CoreData.PushCoreSettings(Win.Paths, core);
            Win.AppendLog("下发内核设置：" + _coreId + "　" + r.Message);
            Win.SetStatus(r.Message);
            Rebuild();
        }

        private void BackupCoreSettingsLib()
        {
            try
            {
                string zip = CoreData.BackupCoreSettings(Win.Paths, _coreId);
                if (zip == null) { Win.SetStatus("库里还没有这个内核的设置，先点一次「收编」。"); return; }
                Win.AppendLog("备份内核设置库：" + zip);
                Win.SetStatus("已备份到 " + zip);
            }
            catch (Exception ex) { Win.SetStatus("备份失败：" + ex.Message); }
        }

        private void RestoreCoreSettingsLib()
        {
            List<string> list = CoreData.ListBackups(Win.Paths, "core-settings", Fs.SafeName(_coreId) + "-");
            if (list.Count == 0)
            {
                SlateDialog.Info(this.Root, "没有备份包", "先点「备份库」做一份。");
                return;
            }
            var labels = new List<string>();
            foreach (string f in list)
                labels.Add(Path.GetFileName(f) + "　" + CoreVault.Fmt(new FileInfo(f).Length));
            var field = PromptField.Choice("备份包", labels.ToArray(), 0);
            string[] pick = PromptDialog.Ask(this.Root, "恢复内核设置库",
                "恢复会先清空库里这个内核现在的设置，再解压备份包。", field);
            if (pick == null) return;
            int index = Array.IndexOf(labels.ToArray(), pick[0]);
            if (index < 0) return;
            try
            {
                if (CoreData.RestoreCoreSettings(Win.Paths, _coreId, list[index]))
                {
                    Win.AppendLog("恢复内核设置库：" + list[index]);
                    Win.SetStatus("已恢复。下发一次才会真的写回内核。");
                }
                else Win.SetStatus("恢复失败：备份包读不出来。");
            }
            catch (Exception ex) { Win.SetStatus("恢复失败：" + ex.Message); }
            Rebuild();
        }

        // ================================================================== 缓存与日志（按内核分）

        private void BuildCacheCard()
        {
            var card = new SlateCard("缓存与日志（每个内核一份）", "box");
            var layout = new CardLayout(card);

            layout.Block("着色器 / 管线缓存跟内核后端绑定，各内核的格式不一样，混在一起会出问题，所以每个内核一份。", Theme.Subtext);

            var ids = new List<string>();
            var labels = new List<string>();
            foreach (InstalledCore c in _cores.List())
            {
                if (string.IsNullOrEmpty(c.Root) || !Directory.Exists(c.Root)) continue;
                ids.Add(c.Def.Id);
                labels.Add(c.Def.Title);
            }
            if (ids.Count == 0)
            {
                layout.Note("还没有任何内核。", Theme.Dim);
                Stack.AddCard(card, layout.Y);
                return;
            }

            int selected = ids.FindIndex(x => string.Equals(x, _cores.ActiveId, StringComparison.OrdinalIgnoreCase));
            if (selected < 0) selected = 0;
            _cacheCoreId = ids[selected];

            var combo = new SlateCombo();
            combo.SetItems(labels.ToArray(), selected);
            combo.Width = Theme.Px(380);
            combo.Height = Theme.Px(30);
            combo.SelectedIndexChanged += (s, e) =>
            {
                int i = combo.SelectedIndex;
                if (i < 0 || i >= ids.Count) return;
                _cacheCoreId = ids[i];
                UpdateCacheDetail();
            };
            layout.Put(combo, layout.X + layout.W - Theme.Px(380), layout.Y, Theme.Px(380), Theme.Px(30));
            layout.Text("看哪个内核", layout.X, layout.Y + Theme.Px(5), layout.W - Theme.Px(400), Theme.Px(22), Theme.Ink, Theme.Ui);
            layout.Gap(Theme.Px(40));

            Label detail = layout.Block(CacheDetailText(), Theme.Subtext, Theme.Small, 10);
            _cacheDetail = detail;

            layout.StartButtons();
            var openCache = layout.Button("打开缓存目录", ButtonKind.Ghost, "folder", 136, 32);
            var openLogs = layout.Button("打开日志目录", ButtonKind.Ghost, "folder", 136, 32);
            var clear = layout.Button("清空这个内核的缓存", ButtonKind.Danger, "trash", 196, 32);
            layout.EndButtons();
            layout.Note("清空缓存之后第一次进游戏会重新编译着色器，会卡一小会儿；卡顿或者画面异常时可以清一下。", Theme.Faint);

            openCache.Click += (s, e) => Win.OpenFolder(Path.Combine(Win.Paths.CacheDirFor(_cacheCoreId), "cache"));
            openLogs.Click += (s, e) => Win.OpenFolder(Win.Paths.LogsDirFor(_cacheCoreId));
            clear.Click += (s, e) => ClearCache();

            Stack.AddCard(card, layout.Y);
        }

        private string CacheDetailText()
        {
            string cache = Path.Combine(Win.Paths.CacheDirFor(_cacheCoreId), "cache");
            string logs = Win.Paths.LogsDirFor(_cacheCoreId);
            var t = new StringBuilder();
            t.AppendLine("缓存：" + cache);
            t.Append("日志：" + logs);
            return t.ToString();
        }

        private void UpdateCacheDetail()
        {
            if (_cacheDetail == null) return;
            _cacheDetail.Text = CacheDetailText();
            _cacheDetail.ForeColor = Theme.Subtext;
            CardLayout.Measure(_cacheDetail);
            try { Stack.Relayout(); } catch (Exception) { }
        }

        private void ClearCache()
        {
            string cache = Path.Combine(Win.Paths.CacheDirFor(_cacheCoreId), "cache");
            if (!Directory.Exists(cache))
            {
                Win.SetStatus("这个内核的缓存目录本来就是空的。");
                return;
            }
            if (SlateDialog.Confirm(this.Root, "清空缓存",
                "清空「" + _cacheCoreId + "」的着色器 / 管线缓存？\r\n不会动存档、游戏设置和内核自己的设置。",
                "清空", "取消", true) != DialogResult.Yes) return;
            try
            {
                Directory.Delete(cache, true);
                Directory.CreateDirectory(cache);
                Win.AppendLog("已清空缓存：" + cache);
                Win.SetStatus("缓存已清空。");
            }
            catch (Exception ex) { Win.SetStatus("清空失败：" + ex.Message); }
        }

        // ================================================================== 顶栏快捷切换

        public void QuickSwitchSave()
        {
            List<string> names = Win.Profiles.ListSaveProfiles();
            if (names.Count == 0)
            {
                Win.SetStatus("还没有存档配置档，先到「配置档」页面新建。");
                return;
            }
            string current = Current(true);
            int index = Math.Max(0, names.IndexOf(current));
            var field = PromptField.Choice("目标存档配置档", names.ToArray(), index);
            string[] values = PromptDialog.Ask(this.Root, "切换存档配置档",
                "当前：「" + current + "」。切换前会自动把当前内容备份回当前配置档。", field);
            if (values == null) return;
            SwitchSave(values[0]);
        }

        public void QuickSwitchConfig()
        {
            Win.ShowPage("profiles");
        }
    }
}
