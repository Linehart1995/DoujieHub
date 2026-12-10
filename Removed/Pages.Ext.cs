using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// Mounts other launchers (other branches, other projects) into this one so it can grow into a
    /// multi-launcher hub: import from GitHub releases or from a local folder, then launch/update
    /// them from here and from the sidebar.
    /// </summary>
    internal sealed class ExtPage : PageBase
    {
        private ListBox _list;
        private Label _detailValue;
        private Label _hintValue;
        private readonly List<LauncherEntry> _entries = new List<LauncherEntry>();
        private readonly List<Control> _needSelection = new List<Control>();
        private bool _autotestStarted;

        public ExtPage(MainWindow win) : base(win)
        {
        }

        protected override void BuildContent()
        {
            AddHeader("外部启动器", "把别的启动器、其它分支或整合包挂进来：在线从 GitHub 安装，或导入本地文件夹；挂好后侧边栏可以直接启动。");
            AddBackToCores();

            // ---------------- import
            var import = new SlateCard("导入启动器", "download");
            var layout = new CardLayout(import);
            layout.Note("① 从 GitHub 导入：填仓库名（owner/repo）或发布页链接，启动器会读取发布列表、下载并解压到启动器目录下的「扩展」文件夹。\n" +
                        "② 导入本地文件夹 / exe：原地挂载，不复制任何文件，适合已经在硬盘上的启动器。", Theme.Faint);
            layout.StartButtons();
            var fromGithub = layout.Button("从 GitHub 导入…", ButtonKind.Primary, "download", 176, 34);
            var fromFolder = layout.Button("导入本地文件夹…", ButtonKind.Secondary, "folder", 176, 34);
            var fromExe = layout.Button("导入本地 exe…", ButtonKind.Secondary, "play", 156, 34);
            layout.EndButtons();
            layout.Note("导入后可以在这里启动、检查更新、打开目录或移除；「扩展」文件夹里的启动器会连同文件一起删除，外部挂载的只取消挂载。", Theme.Faint);
            Stack.AddCard(import, layout.Y);

            fromGithub.Click += (s, e) => ImportFromGithub(null);
            fromFolder.Click += (s, e) => ImportFolder();
            fromExe.Click += (s, e) => ImportExe();

            // ---------------- mounted
            var mounted = new SlateCard("已挂载的启动器", "layers");
            layout = new CardLayout(mounted);
            _list = Widgets.List(layout.W, Theme.Px(6 * 30 + 6));
            layout.Put(Widgets.Frame(_list), layout.X, layout.Y, layout.W, _list.Height + 2);
            layout.Gap(_list.Height + 12);

            _detailValue = layout.Block("", Theme.Subtext);
            _hintValue = layout.Block("", Theme.Faint);

            layout.StartButtons();
            var launch = layout.Button("启动所选", ButtonKind.Primary, "play", 120, 32);
            var update = layout.Button("检查更新", ButtonKind.Secondary, "refresh", 120, 32);
            var openDir = layout.Button("打开目录", ButtonKind.Ghost, "folder", 110, 32);
            layout.EndButtons();
            layout.StartButtons();
            var pickExe = layout.Button("指定启动程序", ButtonKind.Ghost, "save", 130, 32);
            var rename = layout.Button("改名", ButtonKind.Ghost, "edit", 86, 32);
            var remove = layout.Button("移除", ButtonKind.Danger, "trash", 86, 32);
            layout.EndButtons();
            Stack.AddCard(mounted, layout.Y);

            launch.Click += (s, e) => LaunchSelected();
            update.Click += (s, e) => CheckUpdateSelected();
            openDir.Click += (s, e) => OpenSelectedDir();
            pickExe.Click += (s, e) => PickExeSelected();
            rename.Click += (s, e) => RenameSelected();
            remove.Click += (s, e) => RemoveSelected();
            _list.SelectedIndexChanged += (s, e) => ShowSelected();
            _needSelection.AddRange(new Control[] { launch, update, openDir, pickExe, rename, remove });

            // ---------------- how it grows
            var notes = new SlateCard("关于多合一", "info");
            layout = new CardLayout(notes);
            layout.Note("· 这里挂的启动器都是独立程序：启动器只负责下载、更新、启动和记录版本，不会改动它们自己的文件。\n" +
                        "· 侧边栏会为每个已挂载的启动器加一个快捷入口，点一下直接启动。\n" +
                        "· 数据保存在 cfg\\launchers.ini，可以手动编辑或备份；「扩展」文件夹在启动器旁边。\n" +
                        "· 以后要加新分支或新项目，只要它有 GitHub 发布页，就能用「从 GitHub 导入」挂进来。", Theme.Subtext);
            Stack.AddCard(notes, layout.Y);

            Refresh();
            RunAutotest();
        }

        public override void Refresh()
        {
            if (_list == null) return;

            _entries.Clear();
            _entries.AddRange(Win.Launchers);

            _list.Items.Clear();
            foreach (LauncherEntry entry in _entries)
            {
                _list.Items.Add(entry.Name + "　·　" + entry.SourceLabel +
                                (string.IsNullOrEmpty(entry.Version) ? string.Empty : "　·　" + entry.Version) +
                                (entry.Ready ? string.Empty : "　·　⚠ 找不到启动程序"));
            }
            if (_entries.Count == 0) _list.Items.Add("（还没有挂载任何启动器）");
            else _list.SelectedIndex = 0;

            ShowSelected();
        }

        private LauncherEntry Selected()
        {
            if (_list == null || _list.SelectedIndex < 0 || _list.SelectedIndex >= _entries.Count) return null;
            return _entries[_list.SelectedIndex];
        }

        private void ShowSelected()
        {
            if (_detailValue == null) return;

            LauncherEntry entry = Selected();
            foreach (Control control in _needSelection) control.Enabled = entry != null;

            if (entry == null)
            {
                CardLayout.Measure(_detailValue, "用上面的按钮导入一个启动器，或者直接选一个已经装好的文件夹。");
                CardLayout.Measure(_hintValue, string.Empty);
                Stack.Relayout();
                return;
            }

            var text = new System.Text.StringBuilder();
            text.AppendLine("来源：" + entry.SourceLabel + (entry.IsGithub ? "　·　https://github.com/" + entry.Owner + "/" + entry.Repo + "/releases" : string.Empty));
            text.AppendLine("目录：" + (entry.Root ?? "（未设置）"));
            text.AppendLine("启动程序：" + (entry.ExePath ?? "（未指定）") + "　·　" + entry.StatusText);
            if (!string.IsNullOrEmpty(entry.InstalledAt)) text.AppendLine("安装 / 挂载于：" + entry.InstalledAt);
            if (!string.IsNullOrEmpty(entry.Notes)) text.AppendLine("备注：" + entry.Notes);

            CardLayout.Measure(_detailValue, text.ToString().TrimEnd());
            CardLayout.Measure(_hintValue, entry.Ready
                ? "点「启动所选」运行它；GitHub 来源的可以「检查更新」。"
                : "这个启动器没有可用的启动程序，点「指定启动程序」选一个 exe。");
            // Measure refits this card to the new text height; without re-stacking, the card below
            // keeps its build-time position and the buttons end up on top of its title bar.
            Stack.Relayout();
        }

        // ------------------------------------------------------------------ import

        private async void ImportFromGithub(LauncherEntry existing)
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再导入。");
                return;
            }

            string[] values = PromptDialog.Ask(this.Root,
                existing == null ? "从 GitHub 导入启动器" : "更新 " + existing.Name,
                "填仓库名（owner/repo）或发布页链接；启动器会读取它的发布列表并让你选一个版本。",
                PromptField.Text("仓库", existing == null ? "remembering7896/ReVIctory-ZH" : existing.Owner + "/" + existing.Repo),
                PromptField.Text("显示名称", existing == null ? "ReVIctory-ZH" : existing.Name));

            if (values == null) return;

            string owner, repo;
            if (!TryParseRepo(values[0], out owner, out repo))
            {
                SlateDialog.Info(this.Root, "仓库格式不对", "请填 owner/repo（例如 remembering7896/ReVIctory-ZH），或者直接粘贴发布页链接。");
                return;
            }

            string name = string.IsNullOrWhiteSpace(values[1]) ? repo : values[1].Trim();
            GithubSource source = GithubSource.FromRepo(owner, repo, name);

            CancellationToken token = Win.BeginRun("正在读取 " + owner + "/" + repo + " 的发布列表…");
            List<GithubRelease> releases;
            try
            {
                releases = await Task.Run(() => LauncherInstaller.LoadReleases(Win.Http, source), token);
            }
            catch (Exception ex)
            {
                Win.SetStatus("读取发布列表失败：" + ex.Message);
                Win.AppendLog("扩展：读取 " + owner + "/" + repo + " 失败：" + ex.Message);
                Win.EndRun();
                return;
            }
            Win.EndRun();

            List<GithubRelease> usable = releases.Where(r => LauncherInstaller.PickAsset(r) != null).Take(10).ToList();
            if (usable.Count == 0)
            {
                SlateDialog.Info(this.Root, "没有可安装的包",
                    "这个仓库的发布里没有找到 zip 或 exe 资产。\n\n" + source.ReleasesPage);
                return;
            }

            string[] options = usable.Select(LauncherInstaller.DescribeRelease).ToArray();
            string[] choice = PromptDialog.Ask(this.Root, "选择版本", "共 " + usable.Count + " 个可安装的发布，选一个下载：",
                PromptField.Choice("版本", options, 0));
            if (choice == null) return;

            int index = Array.IndexOf(options, choice[0]);
            if (index < 0) index = 0;
            await InstallFromGithub(source, usable[index], existing, name);
        }

        private async Task InstallFromGithub(GithubSource source, GithubRelease release, LauncherEntry existing, string name)
        {
            GithubAsset asset = LauncherInstaller.PickAsset(release);
            if (asset == null) return;

            LauncherEntry entry = existing;
            if (entry == null)
            {
                entry = new LauncherEntry
                {
                    Id = LauncherStore.UniqueId(Win.Launchers, LauncherStore.SafeId(name)),
                    Name = name,
                    Kind = "github",
                    Owner = source.Owner,
                    Repo = source.Repo
                };
            }

            string root = Path.Combine(LauncherStore.RootDir(Win.Paths), entry.Id);
            string question = "将下载并安装：\n" + asset.Name + "（" + asset.SizeText + "）\n\n" +
                              "来源：" + source.Owner + "/" + source.Repo + "　标签 " + release.Tag + "\n" +
                              "安装到：" + root + "\n\n" +
                              (existing != null ? "旧文件会先备份到 backups。" : "这是一个新的挂载项。");
            if (SlateDialog.Confirm(this.Root, "安装启动器", question, "安装", "取消") != DialogResult.Yes) return;

            string backup = null;
            if (existing != null && Directory.Exists(root))
            {
                try
                {
                    backup = Path.Combine(Win.Paths.BackupsRoot, "ext", entry.Id + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                    Fs.EnsureDir(backup);
                    Fs.CopyDirectory(root, backup, true);
                    Win.AppendLog("扩展：已备份旧版本到 " + backup);
                }
                catch (Exception ex)
                {
                    Win.AppendLog("扩展：备份失败（继续安装）：" + ex.Message);
                }
            }

            CancellationToken token = Win.BeginRun("正在下载 " + asset.Name + " …");
            string downloadedFile = null;
            try
            {
                DownloadResult download = await Task.Run(() => Win.Updater.Download(
                    asset.Url, asset.Name, asset.Sha256,
                    (done, total) => Win.ReportProgress(total > 0 ? (double)done / total : 0,
                        "正在下载 " + Fs.HumanBytes(done) + " / " + Fs.HumanBytes(total)),
                    () => token.IsCancellationRequested), token);

                if (!download.Ok)
                {
                    Win.SetStatus(download.Cancelled ? "下载已取消。" : "下载失败：" + download.Message);
                    Win.AppendLog("扩展：下载失败：" + download.Message);
                    return;
                }
                downloadedFile = download.FilePath;

                Win.ReportProgress(1, "正在解压…");
                await Task.Run(() =>
                {
                    if (Directory.Exists(root)) Fs.DeleteDirectory(root);
                    Fs.EnsureDir(root);
                    LauncherInstaller.Extract(download.FilePath, root);
                }, token);

                entry.Root = root;
                entry.Exe = LauncherStore.FindExe(root);
                entry.Version = release.Tag;
                entry.InstalledAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");

                if (existing == null) Win.Launchers.Add(entry);
                Win.SaveLaunchers();

                Win.AppendLog("扩展：已安装 " + entry.Name + " " + release.Tag + " 到 " + root +
                              (entry.Exe != null ? "，启动程序 " + entry.Exe : "，未找到 exe，请手动指定"));
                Win.SetStatus(entry.Exe != null
                    ? "已导入 " + entry.Name + "（" + release.Tag + "）。"
                    : "已导入 " + entry.Name + "，但没找到 exe，请点「指定启动程序」。");
            }
            catch (Exception ex)
            {
                Win.SetStatus("导入出错：" + ex.Message);
                Win.AppendLog("扩展：导入出错：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
                if (!string.IsNullOrEmpty(downloadedFile))
                {
                    try
                    {
                        if (File.Exists(downloadedFile)) File.Delete(downloadedFile);
                    }
                    catch (Exception)
                    {
                        // the downloads folder is cleaned by the launcher anyway
                    }
                }
                Refresh();
                Win.RefreshAll();
            }
        }

        private void ImportFolder()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择要挂载的启动器文件夹";
                dialog.ShowNewFolderButton = false;
                if (dialog.ShowDialog(this.Root) != DialogResult.OK) return;

                string root = dialog.SelectedPath;
                string name = Path.GetFileName(root.TrimEnd('\\'));
                string exe = LauncherStore.FindExe(root);

                var entry = new LauncherEntry
                {
                    Id = LauncherStore.UniqueId(Win.Launchers, LauncherStore.SafeId(name)),
                    Name = string.IsNullOrEmpty(name) ? "本地启动器" : name,
                    Kind = "local",
                    Root = root,
                    Exe = exe,
                    Version = "本地",
                    InstalledAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
                };

                Win.Launchers.Add(entry);
                Win.SaveLaunchers();
                Win.AppendLog("扩展：已挂载本地文件夹 " + root + (exe != null ? "（" + exe + "）" : "（未找到 exe）"));
                Win.SetStatus("已挂载 " + entry.Name + "。");
                Refresh();
                Win.RefreshAll();
            }
        }

        private void ImportExe()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Filter = "程序 (*.exe)|*.exe|所有文件 (*.*)|*.*";
                dialog.Title = "选择要挂载的启动程序";
                if (dialog.ShowDialog(this.Root) != DialogResult.OK) return;

                string exe = dialog.FileName;
                string root = Path.GetDirectoryName(exe);
                string name = Path.GetFileNameWithoutExtension(exe);

                var entry = new LauncherEntry
                {
                    Id = LauncherStore.UniqueId(Win.Launchers, LauncherStore.SafeId(name)),
                    Name = name,
                    Kind = "local",
                    Root = root,
                    Exe = Path.GetFileName(exe),
                    Version = "本地",
                    InstalledAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
                };

                Win.Launchers.Add(entry);
                Win.SaveLaunchers();
                Win.AppendLog("扩展：已挂载 " + exe);
                Win.SetStatus("已挂载 " + entry.Name + "。");
                Refresh();
                Win.RefreshAll();
            }
        }

        private static bool TryParseRepo(string text, out string owner, out string repo)
        {
            owner = null;
            repo = null;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string value = text.Trim();
            int scheme = value.IndexOf("github.com/", StringComparison.OrdinalIgnoreCase);
            if (scheme >= 0) value = value.Substring(scheme + "github.com/".Length);
            value = value.Trim('/');
            int releases = value.IndexOf("/releases", StringComparison.OrdinalIgnoreCase);
            if (releases >= 0) value = value.Substring(0, releases);
            value = value.Trim('/');

            string[] parts = value.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return false;
            owner = parts[0];
            repo = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase)
                ? parts[1].Substring(0, parts[1].Length - 4)
                : parts[1];
            return owner.Length > 0 && repo.Length > 0;
        }

        // ------------------------------------------------------------------ actions

        private void LaunchSelected()
        {
            LauncherEntry entry = Selected();
            if (entry == null)
            {
                Win.SetStatus("先选一个启动器。");
                return;
            }
            try
            {
                LauncherInstaller.Launch(entry);
                Win.AppendLog("扩展：已启动 " + entry.Name + "（" + entry.ExePath + "）");
                Win.SetStatus("已启动 " + entry.Name + "。");
            }
            catch (Exception ex)
            {
                Win.SetStatus("启动失败：" + ex.Message);
                Win.AppendLog("扩展：启动 " + entry.Name + " 失败：" + ex.Message);
            }
        }

        private async void CheckUpdateSelected()
        {
            LauncherEntry entry = Selected();
            if (entry == null)
            {
                Win.SetStatus("先选一个启动器。");
                return;
            }
            if (!entry.IsGithub)
            {
                SlateDialog.Info(this.Root, "没有更新源", "「" + entry.Name + "」是本地挂载的启动器，没有 GitHub 发布页可以检查。");
                return;
            }

            GithubSource source = LauncherInstaller.SourceFor(entry);
            CancellationToken token = Win.BeginRun("正在读取 " + source.Owner + "/" + source.Repo + " 的发布…");
            List<GithubRelease> releases;
            try
            {
                releases = await Task.Run(() => LauncherInstaller.LoadReleases(Win.Http, source), token);
            }
            catch (Exception ex)
            {
                Win.SetStatus("读取发布列表失败：" + ex.Message);
                Win.EndRun();
                return;
            }
            Win.EndRun();

            GithubRelease newest = releases.FirstOrDefault(r => LauncherInstaller.PickAsset(r) != null);
            if (newest == null)
            {
                SlateDialog.Info(this.Root, "没有可安装的包", "这个仓库的发布里没有 zip 或 exe 资产。");
                return;
            }

            if (string.Equals(newest.Tag, entry.Version, StringComparison.OrdinalIgnoreCase))
            {
                Win.SetStatus(entry.Name + " 已是最新（" + newest.Tag + "）。");
                SlateDialog.Info(this.Root, "已是最新", entry.Name + " 当前是 " + entry.Version + "，没有更新的版本。");
                return;
            }

            string question = "发现新版本：\n" + LauncherInstaller.DescribeRelease(newest) + "\n\n当前：" + (entry.Version ?? "未知") +
                              "\n\n下载并覆盖安装到：\n" + entry.Root;
            if (SlateDialog.Confirm(this.Root, "更新 " + entry.Name, question, "更新", "取消") != DialogResult.Yes) return;

            await InstallFromGithub(source, newest, entry, entry.Name);
        }

        private void OpenSelectedDir()
        {
            LauncherEntry entry = Selected();
            if (entry == null || string.IsNullOrEmpty(entry.Root))
            {
                Win.SetStatus("先选一个启动器。");
                return;
            }
            Win.OpenFolder(entry.Root);
        }

        private void PickExeSelected()
        {
            LauncherEntry entry = Selected();
            if (entry == null)
            {
                Win.SetStatus("先选一个启动器。");
                return;
            }

            using (var dialog = new OpenFileDialog())
            {
                dialog.Filter = "程序 (*.exe)|*.exe|所有文件 (*.*)|*.*";
                dialog.Title = "选择 " + entry.Name + " 的启动程序";
                if (!string.IsNullOrEmpty(entry.Root) && Directory.Exists(entry.Root)) dialog.InitialDirectory = entry.Root;
                if (dialog.ShowDialog(this.Root) != DialogResult.OK) return;

                entry.Exe = LauncherStore.Relative(entry.Root ?? Path.GetDirectoryName(dialog.FileName), dialog.FileName);
                if (string.IsNullOrEmpty(entry.Root)) entry.Root = Path.GetDirectoryName(dialog.FileName);
                Win.SaveLaunchers();
                Win.SetStatus("已把启动程序设为 " + entry.Exe + "。");
                Refresh();
                Win.RefreshAll();
            }
        }

        private void RenameSelected()
        {
            LauncherEntry entry = Selected();
            if (entry == null)
            {
                Win.SetStatus("先选一个启动器。");
                return;
            }
            string name = PromptDialog.AskName(this.Root, "改名", "给这个启动器起个好认的名字。", entry.Name);
            if (string.IsNullOrWhiteSpace(name)) return;
            entry.Name = name.Trim();
            Win.SaveLaunchers();
            Refresh();
            Win.RefreshAll();
        }

        private void RemoveSelected()
        {
            LauncherEntry entry = Selected();
            if (entry == null)
            {
                Win.SetStatus("先选一个启动器。");
                return;
            }

            bool owned = IsOwned(entry);
            string question = "将移除「" + entry.Name + "」。\n\n" +
                              (owned
                                  ? "它安装在启动器的「扩展」文件夹里，文件会一起删除：\n" + entry.Root
                                  : "它是外部挂载的，只取消挂载，硬盘上的文件不动：\n" + entry.Root);
            if (SlateDialog.Confirm(this.Root, "移除启动器", question, "移除", "取消", true) != DialogResult.Yes) return;

            if (owned && Directory.Exists(entry.Root))
            {
                try
                {
                    Fs.DeleteDirectory(entry.Root);
                    Win.AppendLog("扩展：已删除 " + entry.Root);
                }
                catch (Exception ex)
                {
                    Win.SetStatus("删除文件失败：" + ex.Message);
                    return;
                }
            }

            Win.Launchers.RemoveAll(e => string.Equals(e.Id, entry.Id, StringComparison.OrdinalIgnoreCase));
            Win.SaveLaunchers();
            Win.SetStatus("已移除 " + entry.Name + "。");
            Refresh();
            Win.RefreshAll();
        }

        private bool IsOwned(LauncherEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Root)) return false;
            try
            {
                return Fs.IsInside(LauncherStore.RootDir(Win.Paths), entry.Root);
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ------------------------------------------------------------------ self test

        /// <summary>
        /// Developer smoke test: LARP_LAUNCHER_AUTOTEST=ext. Exercises the whole mount pipeline without
        /// touching the network or the user's real entries: zip extraction (with zip-slip guard), exe
        /// discovery, store round-trip, sidebar rebuild and removal.
        /// </summary>
        private void RunAutotest()
        {
            string autotest = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST");
            if (string.IsNullOrEmpty(autotest) || !autotest.Contains("ext") || _autotestStarted) return;
            _autotestStarted = true;

            var timer = new System.Windows.Forms.Timer { Interval = 1200 };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                timer.Dispose();
                try { AutotestExt(); }
                catch (Exception ex) { Log("自检异常：" + ex.Message); }
            };
            timer.Start();
        }

        private static void Log(string line)
        {
            try
            {
                string path = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
                if (!string.IsNullOrEmpty(path))
                    File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss") + " " + line + Environment.NewLine);
            }
            catch (Exception)
            {
                // diagnostics only
            }
        }

        private void AutotestExt()
        {
            string temp = Path.Combine(Path.GetTempPath(), "larp-ext-selftest");
            string zip = Path.Combine(temp, "pkg.zip");
            string target = Path.Combine(temp, "out");
            int before = Win.Launchers.Count;
            int navBefore = Win.MountedNavCount();

            try
            {
                if (Directory.Exists(temp)) Fs.DeleteDirectory(temp);
                Directory.CreateDirectory(temp);

                // 1) a clean release zip: one root folder, an exe and a nested file -> must be flattened
                string cleanZip = Path.Combine(temp, "clean.zip");
                using (var archive = System.IO.Compression.ZipFile.Open(cleanZip, System.IO.Compression.ZipArchiveMode.Create))
                {
                    AddEntry(archive, "MyLauncher-1.0/MyLauncher.exe", "fake-exe");
                    AddEntry(archive, "MyLauncher-1.0/bin/helper.dll", "fake-dll");
                    AddEntry(archive, "MyLauncher-1.0/readme.txt", "hello");
                }
                LauncherInstaller.Extract(cleanZip, target);
                bool flattened = File.Exists(Path.Combine(target, "MyLauncher.exe"));
                bool nested = File.Exists(Path.Combine(target, "bin", "helper.dll"));
                Log("clean zip -> flattened=" + flattened + " nested=" + nested);

                // 2) a hostile zip: a path-traversal entry must be refused
                string evilZip = Path.Combine(temp, "evil.zip");
                string evilTarget = Path.Combine(temp, "evil-out");
                using (var archive = System.IO.Compression.ZipFile.Open(evilZip, System.IO.Compression.ZipArchiveMode.Create))
                {
                    AddEntry(archive, "pkg/ok.txt", "fine");
                    AddEntry(archive, "../evil.txt", "should-not-exist");
                }
                LauncherInstaller.Extract(evilZip, evilTarget);
                bool noEvil = !File.Exists(Path.Combine(temp, "evil.txt")) &&
                              !File.Exists(Path.Combine(Path.GetDirectoryName(evilTarget) ?? temp, "evil.txt"));
                Log("hostile zip -> zipSlipBlocked=" + noEvil + " keptOk=" + File.Exists(Path.Combine(evilTarget, "pkg", "ok.txt")));

                string exe = LauncherStore.FindExe(target);
                Log("findExe=" + (exe ?? "null"));

                var entry = new LauncherEntry
                {
                    Id = LauncherStore.UniqueId(Win.Launchers, "selftest"),
                    Name = "自检启动器",
                    Kind = "local",
                    Root = target,
                    Exe = exe,
                    Version = "本地",
                    InstalledAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
                };
                Win.Launchers.Add(entry);
                Win.SaveLaunchers();

                string store = LauncherStore.FilePath(Win.Paths);
                List<LauncherEntry> reloaded = LauncherStore.Load(store);
                LauncherEntry round = reloaded.FirstOrDefault(x => x.Id == entry.Id);
                Log("store exists=" + File.Exists(store) + " roundTrip=" + (round != null) +
                    " name=" + (round == null ? "-" : round.Name) + " exe=" + (round == null ? "-" : round.Exe) +
                    " ready=" + (round != null && round.Ready));
                Log("sidebar before=" + navBefore + " after=" + Win.MountedNavCount() + " list=" + Win.Launchers.Count);

                Win.Launchers.RemoveAll(x => string.Equals(x.Id, entry.Id, StringComparison.OrdinalIgnoreCase));
                Win.SaveLaunchers();
                Log("after remove list=" + Win.Launchers.Count + " sidebar=" + Win.MountedNavCount() +
                    " storeEmpty=" + (LauncherStore.Load(store).Count == 0) + " (before=" + before + ")");
            }
            finally
            {
                try { if (Directory.Exists(temp)) Fs.DeleteDirectory(temp); }
                catch (Exception) { /* ignore */ }
                Refresh();
                Win.RefreshAll();
            }
        }

        private static void AddEntry(System.IO.Compression.ZipArchive archive, string name, string content)
        {
            var entry = archive.CreateEntry(name);
            using (var writer = new StreamWriter(entry.Open()))
            {
                writer.Write(content);
            }
        }
    }
}
