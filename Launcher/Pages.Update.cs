using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>Online update (official repo + AMD fork), manual import, backups and rollback.</summary>
    internal sealed class UpdatePage : PageBase
    {
        private GithubSource _source = GithubSource.Official;
        private Channel _channel = Channel.Amd;
        private bool _includePrerelease;
        private List<GithubRelease> _releases = new List<GithubRelease>();
        private readonly List<GithubRelease> _shown = new List<GithubRelease>();

        private Segmented _sourceSeg;
        private Segmented _channelSeg;
        private SlateSwitch _prereleaseSwitch;
        private ListBox _releaseList;
        private SlateField _releaseDetail;
        private Label _assetValue;
        private Label _installedValue;
        private Label _installedDetail;
        private ListBox _backupList;
        private readonly List<BackupInfo> _backups = new List<BackupInfo>();
        private bool _suppress;
        private bool _channelTouched;
        private bool _sourceTouched;

        public UpdatePage(MainWindow win) : base(win)
        {
        }

        protected override void BuildContent()
        {
            if (!_channelTouched)
            {
                _channel = Win.EffectiveChannel;
                _includePrerelease = _channel == Channel.Amd;
            }

            // The official repo now ships NVIDIA and AMD packages side by side, so the default
            // source is always official and the channel follows the detected GPU.
            if (!_sourceTouched) _source = GithubSource.Official;

            AddHeader("内核更新", "在线安装 / 更新官方 LARP 与 AMD 分支，或手动导入压缩包、文件夹；更新前会自动快照存档与配置。");
            AddBackToCores();

            // ---------------- installed
            var installed = new SlateCard("当前安装", "gpu");
            var layout = new CardLayout(installed);
            _installedValue = layout.Value("", Theme.Ink, Theme.Ui, 24);
            _installedDetail = layout.Value("", Theme.Subtext, Theme.Small, 44);
            layout.StartButtons();
            var openRuntime = layout.Button("打开运行时目录", ButtonKind.Ghost, "folder", 150, 30);
            var openDownloads = layout.Button("打开下载目录", ButtonKind.Ghost, "folder", 140, 30);
            var oldFolder = layout.Button("官方旧目录导入", ButtonKind.Ghost, "swap", 150, 30);
            layout.EndButtons();
            openRuntime.Click += (s, e) => Win.OpenFolder(Win.Paths.LarpRoot);
            openDownloads.Click += (s, e) => Win.OpenFolder(Win.Updater.DownloadDir);
            oldFolder.Click += (s, e) => RunUpdateFromOldFolder();
            Stack.AddCard(installed, layout.Y);

            // ---------------- online update
            var online = new SlateCard("在线更新", "download");
            layout = new CardLayout(online);

            layout.Text("来源", layout.X, layout.Y + Theme.Px(2), Theme.Px(60), Theme.Px(24), Theme.Dim, Theme.Small);
            _sourceSeg = new Segmented();
            _sourceSeg.SetItems(new[] { GithubSource.Official.Title, GithubSource.AmdFork.Title },
                _source.Id == GithubSource.AmdFork.Id ? 1 : 0);
            layout.Put(_sourceSeg, layout.X + Theme.Px(66), layout.Y, Theme.Px(280), Theme.Px(30));
            layout.Gap(38);

            layout.Text("渠道", layout.X, layout.Y + Theme.Px(2), Theme.Px(60), Theme.Px(24), Theme.Dim, Theme.Small);
            _channelSeg = new Segmented();
            _channelSeg.SetItems(new[] { "AMD", "NVIDIA" }, _channel == Channel.Nvidia ? 1 : 0);
            layout.Put(_channelSeg, layout.X + Theme.Px(66), layout.Y, Theme.Px(200), Theme.Px(30));
            layout.Text("包含预发布", layout.X + Theme.Px(290), layout.Y + Theme.Px(2), Theme.Px(90), Theme.Px(24), Theme.Dim, Theme.Small);
            _prereleaseSwitch = new SlateSwitch { Checked = _includePrerelease };
            layout.Put(_prereleaseSwitch, layout.X + Theme.Px(384), layout.Y, Theme.Px(40), Theme.Px(26));
            layout.Gap(38);

            layout.StartButtons();
            var check = layout.Button("检查更新", ButtonKind.Secondary, "refresh", 120, 32);
            var openPage = layout.Button("打开发布页", ButtonKind.Ghost, "external", 130, 32);
            layout.EndButtons();
            layout.Note(_source.Blurb, Theme.Faint);
            layout.Note("渠道按显卡自动选；只列 Windows 包。", Theme.Faint);

            _releaseList = Widgets.List(layout.W, Theme.Px(5 * 30 + 6));
            layout.Put(Widgets.Frame(_releaseList), layout.X, layout.Y, layout.W, _releaseList.Height + 2);
            layout.Gap(_releaseList.Height + 12);

            _assetValue = layout.Value("先点「检查更新」，再在上方选择一个版本。", Theme.Subtext, Theme.Small, 22);

            _releaseDetail = new SlateField(true, false, true);
            layout.Put(_releaseDetail, layout.X, layout.Y, layout.W, Theme.Px(150));
            layout.Gap(158);

            layout.StartButtons();
            var installFull = layout.Button("安装完整包", ButtonKind.Primary, "download", 130, 34);
            var installUpdate = layout.Button("安装增量包", ButtonKind.Secondary, "download", 130, 34);
            var installExe = layout.Button("仅替换 larp.exe", ButtonKind.Ghost, "save", 150, 34);
            layout.EndButtons();
            layout.Note("完整包会覆盖整个运行时目录（不含存档）；增量包只替换变化的文件。两种安装都会先快照 data\\、cache\\、options.ini 等用户数据。", Theme.Faint);

            _sourceSeg.SelectedIndexChanged += (s, e) =>
            {
                if (_suppress) return;
                _sourceTouched = true;
                _source = _sourceSeg.SelectedIndex == 1 ? GithubSource.AmdFork : GithubSource.Official;
                _releases.Clear();
                _shown.Clear();
                _releaseList.Items.Clear();
                _releaseDetail.Text = string.Empty;
                _assetValue.Text = "来源已切换，点「检查更新」重新读取。";
                Rebuild();
            };
            _channelSeg.SelectedIndexChanged += (s, e) =>
            {
                if (_suppress) return;
                _channelTouched = true;
                _channel = _channelSeg.SelectedIndex == 1 ? Channel.Nvidia : Channel.Amd;
                // Official AMD builds live in separate "-amd" tags that are published as pre-releases.
                _includePrerelease = _channel == Channel.Amd;
                _suppress = true;
                _prereleaseSwitch.Checked = _includePrerelease;
                _suppress = false;
                FillReleases();
            };
            _prereleaseSwitch.CheckedChanged += (s, e) =>
            {
                if (_suppress) return;
                _includePrerelease = _prereleaseSwitch.Checked;
                FillReleases();
            };
            check.Click += (s, e) => CheckReleases();
            openPage.Click += (s, e) => Win.OpenUrl(_source.ReleasesPage);
            _releaseList.SelectedIndexChanged += (s, e) => ShowRelease();
            installFull.Click += (s, e) => InstallSelected("FULL");
            installUpdate.Click += (s, e) => InstallSelected("UPDATE");
            installExe.Click += (s, e) => InstallSelected("EXE");
            Stack.AddCard(online, layout.Y);

            // ---------------- manual import
            var manual = new SlateCard("手动导入", "folder");
            layout = new CardLayout(manual);
            layout.Note("已经有下载好的包时用这里：可以导入 ZIP，也可以直接指定一个已经解压好的 LARP 文件夹（里面要有 bin\\larp.exe）。", Theme.Faint);
            layout.StartButtons();
            var importZip = layout.Button("导入 ZIP…", ButtonKind.Secondary, "folder", 130, 34);
            var importFolder = layout.Button("导入文件夹…", ButtonKind.Secondary, "folder", 150, 34);
            layout.EndButtons();
            importZip.Click += (s, e) => ImportZip();
            importFolder.Click += (s, e) => ImportFolder();
            Stack.AddCard(manual, layout.Y);

            // ---------------- backups
            var backups = new SlateCard("备份与回滚", "clock");
            layout = new CardLayout(backups);
            layout.Note("每次安装 / 导入 / 回滚前都会在 backups 里留一份完整备份。", Theme.Faint);
            _backupList = Widgets.List(layout.W, Theme.Px(4 * 30 + 6));
            layout.Put(Widgets.Frame(_backupList), layout.X, layout.Y, layout.W, _backupList.Height + 2);
            layout.Gap(_backupList.Height + 12);
            layout.StartButtons();
            var rollback = layout.Button("回滚到所选", ButtonKind.Secondary, "clock", 130, 32);
            var refreshBackups = layout.Button("刷新", ButtonKind.Ghost, "refresh", 84, 32);
            var openBackups = layout.Button("打开备份目录", ButtonKind.Ghost, "folder", 140, 32);
            layout.EndButtons();
            rollback.Click += (s, e) => RollbackSelected();
            refreshBackups.Click += (s, e) => LoadBackups();
            openBackups.Click += (s, e) => Win.OpenFolder(Win.Paths.BackupsRoot);
            Stack.AddCard(backups, layout.Y);

            // ---------------- advisories
            var notes = new SlateCard("提示", "warn");
            layout = new CardLayout(notes);
            layout.Note("· 渠道按显卡自动选：AMD 卡装 AMD 包，NVIDIA 卡装 NVIDIA 包。\n" +
                        "· 装完第一次启动要重编全部着色器，20-60 分钟，期间不要关窗口。只发生一次。\n" +
                        "· 换大版本会全量重建着色器缓存；同版本内升级不用。\n" +
                        "· 已知问题：RX 6000 系列进游戏几秒后可能被移除设备，先把超分和补帧关掉再试。",
                        Theme.Subtext);
            Stack.AddCard(notes, layout.Y);

            LoadBackups();
            Refresh();
            RunAutotest();
            AutotestInstallLocal();
        }

        private bool _autotestStarted;

        /// <summary>Developer smoke test: LARP_LAUNCHER_AUTOTEST=check[-amd-fork][-nvidia][-prerelease].</summary>
        private void RunAutotest()
        {
            string autotest = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST");
            if (string.IsNullOrEmpty(autotest) || _autotestStarted) return;
            _autotestStarted = true;

            if (autotest.Contains("amd-fork")) _source = GithubSource.AmdFork;
            if (autotest.Contains("official")) _source = GithubSource.Official;
            if (autotest.Contains("nvidia")) _channel = Channel.Nvidia;
            if (autotest.Contains("prerelease")) _includePrerelease = true;
            _channelTouched = true;
            _sourceTouched = true;
            Rebuild();

            var timer = new System.Windows.Forms.Timer { Interval = 900 };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                timer.Dispose();
                CheckReleases();
            };
            timer.Start();
        }

        // ------------------------------------------------------------------ installed / backups

        public override void Refresh()
        {
            if (_installedValue == null) return;

            // Follow the launcher's channel until the user picks one on this page.
            if (!_channelTouched && _channelSeg != null)
            {
                Channel effective = Win.EffectiveChannel;
                if (effective != _channel)
                {
                    _channel = effective;
                    _includePrerelease = _channel == Channel.Amd;
                    _suppress = true;
                    _channelSeg.SelectedIndex = _channel == Channel.Nvidia ? 1 : 0;
                    _prereleaseSwitch.Checked = _includePrerelease;
                    _suppress = false;
                    FillReleases();
                }
            }

            // Keep the source in step with the channel until the user picks one here.
            if (!_sourceTouched && _sourceSeg != null)
            {
                if (GithubSource.Official.Id != _source.Id)
                {
                    _source = GithubSource.Official;
                    _releases.Clear();
                    _shown.Clear();
                    Rebuild();
                    return; // Rebuild() already refreshed this page
                }
            }

            InstalledBuild build = Win.Build;
            if (build.Known)
            {
                _installedValue.Text = build.Describe() + "　·　来源：" + (string.IsNullOrEmpty(build.Source) ? "未知" : build.Source);
                _installedDetail.Text = "标签 " + build.Tag + "　·　安装于 " + build.InstalledAt +
                                        "　·　SHA-256 " + Short(build.Sha256) + "　·　" + Win.Paths.LarpExe;
                _installedDetail.ForeColor = File.Exists(Win.Paths.LarpExe) ? Theme.Subtext : Theme.Danger;
            }
            else
            {
                _installedValue.Text = "尚未安装 LARP 运行时";
                _installedDetail.Text = "可以在下面在线安装，或手动导入一个包。";
                _installedDetail.ForeColor = Theme.Danger;
            }
        }

        private static string Short(string sha)
        {
            if (string.IsNullOrEmpty(sha)) return "未知";
            return sha.Length <= 16 ? sha : sha.Substring(0, 16) + "…";
        }

        private void LoadBackups()
        {
            if (_backupList == null) return;
            _backups.Clear();
            _backupList.Items.Clear();
            try
            {
                _backups.AddRange(Win.Updater.ListBackups());
            }
            catch (Exception ex)
            {
                Win.SetStatus("读取备份失败：" + ex.Message);
            }
            foreach (BackupInfo backup in _backups) _backupList.Items.Add(backup.Describe());
            if (_backups.Count == 0) _backupList.Items.Add("（还没有备份）");
        }

        // ------------------------------------------------------------------ online

        /// <summary>
        /// Developer check: LARP_LAUNCHER_AUTOTEST=classify dumps how every release and asset was
        /// classified, so the AMD / NVIDIA split and the Linux exclusion can be verified against the
        /// live feed instead of assumed.
        /// </summary>
        private void DumpClassification(List<GithubRelease> releases)
        {
            var text = new System.Text.StringBuilder();
            text.AppendLine("source     : " + _source.Owner + "/" + _source.Repo);
            text.AppendLine("releases   : " + releases.Count);
            text.AppendLine();
            int problems = 0;

            foreach (GithubRelease release in releases)
            {
                text.AppendLine(release.Tag + "   title=" + release.Title);
                text.AppendLine("   nonWindows=" + release.NonWindows + "  releaseChannel=" + release.ReleaseChannel +
                                "  prerelease=" + release.Prerelease + "  assets=" + release.Assets.Count);
                if (release.Assets.Count == 0 && release.NonWindows)
                    text.AppendLine("   (非本启动器可装的包：Linux / Intel Arc，全部资源已排除，符合预期)");

                foreach (GithubAsset asset in release.Assets)
                {
                    text.AppendLine("   · " + asset.Name.PadRight(42) + " kind=" + asset.Kind.PadRight(7) +
                                    " channel=" + asset.Channel + "  " + asset.SizeText);

                    // A Windows asset must never stay on Auto: that would let the NVIDIA build show up
                    // in the AMD channel and the other way round.
                    if (!release.NonWindows && asset.Channel == Channel.Auto)
                    {
                        text.AppendLine("     !! 渠道未判定（Auto），会在两个渠道里都出现");
                        problems++;
                    }
                }

                // A Linux release must never keep an installable asset.
                if (release.NonWindows && release.Assets.Count > 0)
                {
                    text.AppendLine("   !! Linux 发布里仍有可安装资源");
                    problems++;
                }
                // A release must not offer both channels.
                bool hasAmd = release.HasChannel(Channel.Amd);
                bool hasNvidia = release.HasChannel(Channel.Nvidia);
                if (!release.NonWindows && hasAmd && hasNvidia)
                {
                    text.AppendLine("   !! 同一个发布同时提供 AMD 与 NVIDIA 包");
                    problems++;
                }
                text.AppendLine();
            }

            text.AppendLine("problems   : " + problems);
            text.AppendLine(problems == 0 ? "RESULT     : PASS" : "RESULT     : FAIL");

            string path = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
            if (string.IsNullOrEmpty(path)) path = Path.Combine(Win.Paths.LauncherLogsDir, "classify-report.txt");
            Fs.EnsureParent(path);
            File.WriteAllText(path, text.ToString());
            Win.SetStatus("渠道分类自检完成，问题 " + problems + " 个。");
        }

        private async void CheckReleases()
        {
            if (Win.Busy)
            {
                // 以前这里直接 return，底栏被占用时点「检查更新」就像按钮坏了一样。
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再检查更新。");
                return;
            }
            CancellationToken token = Win.BeginRun("正在读取 " + _source.Title + " 的发布列表…");
            try
            {
                GithubSource source = _source;
                List<GithubRelease> releases = await Task.Run(() => GithubClient.ListReleases(Win.Http, source), token);
                await Task.Run(() =>
                {
                    foreach (GithubRelease release in releases.Take(10))
                    {
                        if (token.IsCancellationRequested) return;
                        try
                        {
                            GithubClient.LoadAssets(Win.Http, source, release);
                        }
                        catch (Exception)
                        {
                            // a single release without readable assets is skipped
                        }
                    }
                }, token);

                _releases = releases;
                FillReleases();
                Win.SetStatus("已读取 " + releases.Count + " 个发布。");

                string autotest = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST");
                if (!string.IsNullOrEmpty(autotest) && autotest.Contains("classify"))
                {
                    DumpClassification(releases);
                }
                if (!string.IsNullOrEmpty(autotest) && autotest.Contains("download"))
                {
                    var timer = new System.Windows.Forms.Timer { Interval = 1500 };
                    timer.Tick += (s, e) =>
                    {
                        timer.Stop();
                        timer.Dispose();
                        AutotestDownload();
                    };
                    timer.Start();
                }
            }
            catch (Exception ex)
            {
                Win.SetStatus("读取发布列表失败：" + ex.Message);
                Win.AppendLog("读取发布列表失败：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
            }
        }

        private void FillReleases()
        {
            if (_releaseList == null) return;
            _shown.Clear();
            _releaseList.Items.Clear();

            foreach (GithubRelease release in _releases)
            {
                // Linux / Proton / Steam Deck packages can never be installed on Windows.
                if (release.NonWindows) continue;
                if (release.Prerelease && !_includePrerelease) continue;
                if (!release.AssetsLoaded) continue;
                if (!release.HasChannel(_channel)) continue;
                _shown.Add(release);
            }

            foreach (GithubRelease release in _shown)
            {
                GithubAsset full = release.Find("FULL", _channel);
                GithubAsset update = release.Find("UPDATE", _channel);
                string sizes = (full != null ? "完整 " + full.SizeText : string.Empty) +
                               (full != null && update != null ? " / " : string.Empty) +
                               (update != null ? "增量 " + update.SizeText : string.Empty);
                _releaseList.Items.Add((release.Prerelease ? "[预发布] " : string.Empty) + release.Tag +
                                       "　·　" + release.ShortDate + (sizes.Length > 0 ? "　·　" + sizes : string.Empty));
            }

            if (_shown.Count == 0)
            {
                _releaseList.Items.Add(_releases.Count == 0
                    ? "（还没有读取发布列表）"
                    : "（「" + Gpu.ChannelName(_channel) + "」渠道在这个来源里没有包；切到「AMD 分支」或打开「包含预发布」再试）");
                _releaseDetail.Text = string.Empty;
                _assetValue.Text = "没有可选版本。";
                return;
            }

            _releaseList.SelectedIndex = 0;
        }

        private GithubRelease SelectedRelease()
        {
            if (_releaseList == null || _releaseList.SelectedIndex < 0 || _releaseList.SelectedIndex >= _shown.Count) return null;
            return _shown[_releaseList.SelectedIndex];
        }

        private void ShowRelease()
        {
            GithubRelease release = SelectedRelease();
            if (release == null)
            {
                _releaseDetail.Text = string.Empty;
                _assetValue.Text = "先选择一个版本。";
                return;
            }

            var text = new System.Text.StringBuilder();
            text.AppendLine(release.Title);
            text.AppendLine("标签：" + release.Tag + "　发布于 " + release.ShortDate + (release.Prerelease ? "　（预发布）" : string.Empty));
            text.AppendLine();
            foreach (GithubAsset asset in release.Assets)
            {
                text.AppendLine("· " + asset.Name + "　" + asset.SizeText + "　[" + asset.Kind + "]" +
                                (asset.Sha256 != null ? "　sha256 " + asset.Sha256.Substring(0, Math.Min(16, asset.Sha256.Length)) + "…" : string.Empty));
            }
            text.AppendLine();
            text.AppendLine(string.IsNullOrEmpty(release.Notes) ? "（没有发布说明）" : release.Notes.Trim());
            _releaseDetail.Text = text.ToString();

            GithubAsset full = release.Find("FULL", _channel);
            GithubAsset update = release.Find("UPDATE", _channel);
            GithubAsset exe = release.Find("EXE", _channel);
            _assetValue.Text = "可用：完整包 " + (full != null ? full.SizeText : "无") +
                               "　·　增量包 " + (update != null ? update.SizeText : "无") +
                               "　·　单独 larp.exe " + (exe != null ? exe.SizeText : "无");
        }

        private void InstallSelected(string kind)
        {
            GithubRelease release = SelectedRelease();
            if (release == null)
            {
                Win.SetStatus("先选择一个版本。");
                return;
            }
            GithubAsset asset = release.Find(kind, _channel);
            if (asset == null)
            {
                Win.SetStatus("这个版本没有 " + kind + " 包。");
                return;
            }
            string exeSha = FindExeSha(release.Notes);
            Install(asset, release.Tag, VersionFromTag(release.Tag), _source.Title + " " + release.Tag, exeSha, _channel);
        }

        private static string FindExeSha(string notes)
        {
            if (string.IsNullOrEmpty(notes)) return null;
            Match match = Regex.Match(notes, "larp\\.exe[^0-9a-fA-F]{0,40}([0-9a-fA-F]{64})", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null;
        }

        private static string VersionFromTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return "未知";
            Match match = Regex.Match(tag, "(\\d+\\.\\d+\\.\\d+)");
            if (match.Success) return match.Groups[1].Value;
            return tag.TrimStart('v', 'V');
        }

        private async void Install(GithubAsset asset, string tag, string version, string sourceLabel, string exeSha, Channel channel)
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再安装。");
                return;
            }

            string question = "将下载并安装：\n" + asset.Name + "（" + asset.SizeText + "）\n\n" +
                              "来源：" + sourceLabel + "\n" +
                              "渠道：" + Gpu.ChannelName(channel) + "\n\n" +
                              "安装前会自动快照存档、缓存与 options.ini；安装后如果新包缺少这些内容会自动恢复。";

            // v1.2.4 的发布说明里写着 Shader Cache Impact: FULL —— 装完第一次启动要重建整套着色器缓存，
            // 提前说一句，免得以为是卡死。
            GithubRelease picked = SelectedRelease();
            if (picked != null && !string.IsNullOrEmpty(picked.Notes) &&
                Regex.IsMatch(picked.Notes, "Shader Cache Impact[^\\r\\n]*FULL", RegexOptions.IgnoreCase))
            {
                question += "\n\n注意：这一版的发布说明写着着色器缓存会全量重建（Shader Cache Impact: FULL），" +
                            "装完第一次启动要 7.5～60 分钟，期间不要关游戏。";
            }

            if (SlateDialog.Confirm(this.Root, "安装 LARP 运行时", question, "安装", "取消") != DialogResult.Yes) return;

            var notes = new List<string>();
            string snapshot = null;
            try
            {
                snapshot = UserDataGuard.Snapshot(Win.Paths, out notes);
                foreach (string note in notes) Win.AppendLog("快照：" + note);
            }
            catch (Exception ex)
            {
                Win.AppendLog("快照失败：" + ex.Message);
            }

            string dxgiBefore = ShaOfDxgi();

            CancellationToken token = Win.BeginRun("正在下载 " + asset.Name + " …");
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
                    Win.AppendLog("下载失败：" + download.Message);
                    return;
                }

                Win.ReportProgress(1, "正在校验压缩包…");
                ZipLayout layout = ZipLayout.Inspect(download.FilePath);
                Win.AppendLog("压缩包：" + layout.Message);
                if (!layout.Ok)
                {
                    Win.SetStatus(layout.Message);
                    return;
                }

                if (token.IsCancellationRequested)
                {
                    Win.SetStatus("已取消，没有安装。");
                    return;
                }

                Win.SetStatus("正在安装…");
                ApplyResult result = await Task.Run(() => Win.Updater.ApplyZip(
                    download.FilePath, channel, version, tag, sourceLabel, exeSha), token);

                foreach (string note in result.Notes) Win.AppendLog("安装：" + note);
                Win.AppendLog(result.Ok ? "安装完成：" + result.Message : "安装失败：" + result.Message);

                var restoreNotes = new List<string>();
                UserDataGuard.Restore(Win.Paths, snapshot, restoreNotes);
                foreach (string note in restoreNotes) Win.AppendLog("恢复：" + note);

                VerifyAddonsAfterInstall(dxgiBefore);

                if (result.Ok)
                {
                    if (Win.Settings.Channel != Channel.Auto && Win.Settings.Channel != result.Channel)
                    {
                        Win.Settings.Channel = result.Channel;
                        Win.SaveSettings();
                        Win.AppendLog("已把启动渠道切换为 " + Gpu.ChannelName(result.Channel) + "。");
                    }
                    Win.SetStatus("已安装 " + result.Version + "（" + Gpu.ChannelName(result.Channel) + "）。");
                }
                else
                {
                    Win.SetStatus("安装失败：" + result.Message);
                }
            }
            catch (Exception ex)
            {
                Win.SetStatus("安装出错：" + ex.Message);
                Win.AppendLog("安装出错：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
                LoadBackups();
                Win.RefreshAll();
            }
        }

        // ------------------------------------------------------------------ add-ons after an update

        private string ShaOfDxgi()
        {
            try
            {
                string dll = Path.Combine(Win.Paths.BinDir, "dxgi.dll");
                return File.Exists(dll) ? Fs.Sha256File(dll) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// 装完官方包之后确认外挂还在位。官方包（v1.2.4 起）不带 dxgi.dll / SDL3.dll，也不带 mfg、streamline，
        /// 所以正常情况下它们都不会被动；但只要哪天官方开始带同名文件，就要重新确认这些外挂文件还在不在。
        /// </summary>
        private void VerifyAddonsAfterInstall(string dxgiBefore)
        {
            try
            {
                // Menyoo 现在是 mods 库里的模组，官方包不会覆盖它，这里只需要确认它还在。
                Win.AppendLog(Win.Menyoo.Installed
                    ? "外挂：mods\\MenyooDX12.dll 与 menyooStuff 没有被新包改动。"
                    : "外挂：mods 库里没有 Menyoo，去「内置修改器」页点「下载并更新」装回。");

                // OptiScaler 外挂是启动器挂上去的：新包会把 bin\ 里的代理 DLL 冲掉，
                // 这里按启动器记的「哪些内核开着」自动装回去，省得用户以为失效了到处找。
                try
                {
                    OptiScalerMount.RestoreAll(Win.Paths, Win.AppendLog);
                    Win.AppendLog("外挂：" + OptiScalerMount.Describe(Win.Paths));
                }
                catch (Exception ex) { Win.AppendLog("OptiScaler 恢复失败：" + ex.Message); }

                if (!File.Exists(Path.Combine(Win.Paths.BinDir, "SDL3.dll")))
                    Win.AppendLog("提示：bin\\SDL3.dll 不在。v1.2.4 起官方包不再附带它，需要手柄支持时把它放回 bin\\ 即可。");
            }
            catch (Exception ex)
            {
                Win.AppendLog("外挂检查失败：" + ex.Message);
            }
        }

        /// <summary>v1.2.4 起官方 FULL 包自带 update-from-old-folder.cmd：把旧 Larp 目录的存档 / 配置 / 缓存搬过来。</summary>
        private void RunUpdateFromOldFolder()
        {
            string script = Path.Combine(Win.Paths.LarpRoot, "update-from-old-folder.cmd");
            if (!File.Exists(script))
            {
                SlateDialog.Info(this.Root, "这个包里没有这个脚本",
                    "没有找到 " + script + "。\n\n它从 v1.2.4 起随官方完整包一起发布；先装一次完整包再用。");
                return;
            }

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(script)
                {
                    WorkingDirectory = Win.Paths.LarpRoot,
                    UseShellExecute = true
                });
                Win.SetStatus("已打开官方 update-from-old-folder.cmd：选 Copy 可以把旧目录的缓存一起搬过来。");
            }
            catch (Exception ex)
            {
                Win.SetStatus("打不开脚本：" + ex.Message);
            }
        }

        /// <summary>
        /// 自检（LARP_LAUNCHER_AUTOTEST=larp-install）：用环境变量给定的本地 zip 直接走一遍安装流程，
        /// 用来在没有界面点击的情况下验证「官方 AMD 分支完整包」这条路径。
        /// 环境变量：LARP_LAUNCHER_AUTOTEST_ZIP、LARP_LAUNCHER_AUTOTEST_CHANNEL(amd/nvidia)、
        /// LARP_LAUNCHER_AUTOTEST_TAG、LARP_LAUNCHER_AUTOTEST_VERSION。
        /// </summary>
        private void AutotestInstallLocal()
        {
            string autotest = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST");
            if (string.IsNullOrEmpty(autotest) || autotest.IndexOf("larp-install", StringComparison.OrdinalIgnoreCase) < 0) return;

            string zip = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_ZIP");
            if (string.IsNullOrEmpty(zip) || !File.Exists(zip)) return;

            string channelText = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_CHANNEL");
            Channel channel = string.Equals(channelText, "nvidia", StringComparison.OrdinalIgnoreCase) ? Channel.Nvidia : Channel.Amd;
            string tag = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_TAG") ?? "自检";
            string version = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_VERSION") ?? VersionFromTag(tag);

            var timer = new System.Windows.Forms.Timer { Interval = 2500 };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                timer.Dispose();

                var text = new System.Text.StringBuilder();
                string report = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
                if (string.IsNullOrEmpty(report)) report = Path.Combine(Win.Paths.LauncherLogsDir, "larp-install-report.txt");

                try
                {
                    var notes = new List<string>();
                    string snapshot = UserDataGuard.Snapshot(Win.Paths, out notes);
                    foreach (string note in notes) text.AppendLine("快照：" + note);

                    string dxgiBefore = ShaOfDxgi();
                    ZipLayout layout = ZipLayout.Inspect(zip);
                    text.AppendLine("压缩包：" + layout.Message);

                    ApplyResult result = Win.Updater.ApplyZip(zip, channel, version, tag, "自检 " + tag, null);
                    foreach (string note in result.Notes) text.AppendLine("安装：" + note);
                    text.AppendLine((result.Ok ? "安装完成：" : "安装失败：") + result.Message);

                    var restoreNotes = new List<string>();
                    UserDataGuard.Restore(Win.Paths, snapshot, restoreNotes);
                    foreach (string note in restoreNotes) text.AppendLine("恢复：" + note);

                    VerifyAddonsAfterInstall(dxgiBefore);
                    text.AppendLine("渠道：" + Gpu.ChannelName(result.Channel) + "　版本：" + result.Version);
                    text.AppendLine("RESULT   : " + (result.Ok ? "PASS" : "FAIL"));
                }
                catch (Exception ex)
                {
                    text.AppendLine("EXCEPTION: " + ex);
                }

                Fs.EnsureParent(report);
                File.WriteAllText(report, text.ToString());
                Win.SetStatus("本地包安装自检完成。");
            };
            timer.Start();
        }

        // ------------------------------------------------------------------ manual import

        /// <summary>Developer smoke test: downloads and inspects the selected FULL package without installing.</summary>
        private async void AutotestDownload()
        {
            Action<string> log = line =>
            {
                Win.AppendLog("[自检] " + line);
                try
                {
                    string path = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
                    if (!string.IsNullOrEmpty(path))
                    {
                        File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss") + " " + line + Environment.NewLine);
                    }
                }
                catch (Exception)
                {
                    // diagnostics only
                }
            };

            GithubRelease release = SelectedRelease();
            GithubAsset asset = release?.Find("FULL", _channel);
            if (asset == null)
            {
                log("没有可下载的完整包。");
                return;
            }

            log("下载 " + asset.Name + "（" + asset.SizeText + "） url=" + asset.Url + " sha=" + (asset.Sha256 ?? "无"));
            CancellationToken token = Win.BeginRun("[自检] 下载 " + asset.Name);
            try
            {
                DownloadResult download = await Task.Run(() => Win.Updater.Download(
                    asset.Url, asset.Name, asset.Sha256,
                    (done, total) => Win.ReportProgress(total > 0 ? (double)done / total : 0,
                        "自检下载 " + Fs.HumanBytes(done) + " / " + Fs.HumanBytes(total)),
                    () => token.IsCancellationRequested), token);

                log("下载" + (download.Ok ? "成功：" + download.FilePath : "失败：" + download.Message));
                if (!download.Ok) return;

                ZipLayout layout = ZipLayout.Inspect(download.FilePath);
                log("压缩包：" + layout.Message);
                log("前缀=[" + layout.Prefix + "] 条目=" + layout.Entries + " 含data=" + layout.HasData);
                Win.SetStatus("[自检] 下载与校验完成（未安装）。");

                try
                {
                    File.Delete(download.FilePath);
                    log("已删除自检下载文件。");
                }
                catch (Exception ex)
                {
                    log("删除失败：" + ex.Message);
                }
            }
            catch (Exception ex)
            {
                log("异常：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
            }
        }

        private void ImportZip()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Filter = "LARP 压缩包 (*.zip)|*.zip|所有文件 (*.*)|*.*";
                dialog.Title = "选择 LARP 运行时压缩包";
                if (dialog.ShowDialog(this.Root) != DialogResult.OK) return;

                ZipLayout layout = ZipLayout.Inspect(dialog.FileName);
                Win.AppendLog("压缩包：" + layout.Message);
                if (!layout.Ok)
                {
                    SlateDialog.Info(this.Root, "这不是 LARP 运行时包", layout.Message);
                    return;
                }

                string[] meta = AskMeta(dialog.FileName);
                if (meta == null) return;

                Channel channel = meta[0] == "NVIDIA" ? Channel.Nvidia : Channel.Amd;
                var notes = new List<string>();
                string snapshot = UserDataGuard.Snapshot(Win.Paths, out notes);
                foreach (string note in notes) Win.AppendLog("快照：" + note);

                try
                {
                    ApplyResult result = Win.Updater.ApplyZip(dialog.FileName, channel, meta[1], meta[2], "手动导入：" + Path.GetFileName(dialog.FileName), null);
                    foreach (string note in result.Notes) Win.AppendLog("导入：" + note);
                    var restoreNotes = new List<string>();
                    UserDataGuard.Restore(Win.Paths, snapshot, restoreNotes);
                    foreach (string note in restoreNotes) Win.AppendLog("恢复：" + note);
                    Win.SetStatus(result.Ok ? "已导入 " + result.Version + "。" : "导入失败：" + result.Message);
                }
                catch (Exception ex)
                {
                    Win.SetStatus("导入出错：" + ex.Message);
                }
                LoadBackups();
                Win.RefreshAll();
            }
        }

        private void ImportFolder()
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择已经解压的 LARP 文件夹（里面要有 bin\\larp.exe）";
                if (dialog.ShowDialog(this.Root) != DialogResult.OK) return;

                if (!File.Exists(Path.Combine(dialog.SelectedPath, "bin", "larp.exe")))
                {
                    SlateDialog.Info(this.Root, "文件夹里没有 bin\\larp.exe", "请选择 LARP 运行时所在的文件夹（里面有 bin、series-x.cmd 等）。");
                    return;
                }

                string[] meta = AskMeta(dialog.SelectedPath);
                if (meta == null) return;

                Channel channel = meta[0] == "NVIDIA" ? Channel.Nvidia : Channel.Amd;
                var notes = new List<string>();
                string snapshot = UserDataGuard.Snapshot(Win.Paths, out notes);
                foreach (string note in notes) Win.AppendLog("快照：" + note);

                try
                {
                    ApplyResult result = Win.Updater.ImportFolder(dialog.SelectedPath, channel, meta[1], meta[2], "手动导入：" + dialog.SelectedPath, null);
                    foreach (string note in result.Notes) Win.AppendLog("导入：" + note);
                    var restoreNotes = new List<string>();
                    UserDataGuard.Restore(Win.Paths, snapshot, restoreNotes);
                    foreach (string note in restoreNotes) Win.AppendLog("恢复：" + note);
                    Win.SetStatus(result.Ok ? "已导入 " + result.Version + "。" : "导入失败：" + result.Message);
                }
                catch (Exception ex)
                {
                    Win.SetStatus("导入出错：" + ex.Message);
                }
                LoadBackups();
                Win.RefreshAll();
            }
        }

        private string[] AskMeta(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path) ?? string.Empty;
            string lower = name.ToLowerInvariant();
            int channelIndex = lower.Contains("nvidia") ? 1 : 0;

            Match version = Regex.Match(name, "(\\d+\\.\\d+\\.\\d+)");
            string versionText = version.Success ? version.Groups[1].Value : string.Empty;

            Match tag = Regex.Match(name, "(v\\d+\\.\\d+\\.\\d+(?:-(?:amd|nvidia))?)", RegexOptions.IgnoreCase);
            string tagText = tag.Success ? tag.Groups[1].Value : "手动导入-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");

            string[] values = PromptDialog.Ask(this.Root, "导入信息",
                "确认渠道与版本号（会写进 larp-channel.txt，界面按它显示已安装版本）。",
                PromptField.Choice("渠道", new[] { "AMD", "NVIDIA" }, channelIndex),
                PromptField.Text("版本号", versionText),
                PromptField.Text("标签", tagText));

            if (values == null) return null;
            if (string.IsNullOrEmpty(values[1])) values[1] = "未知";
            if (string.IsNullOrEmpty(values[2])) values[2] = "手动导入";
            return values;
        }

        // ------------------------------------------------------------------ rollback

        private void RollbackSelected()
        {
            if (_backupList == null || _backupList.SelectedIndex < 0 || _backupList.SelectedIndex >= _backups.Count)
            {
                Win.SetStatus("先选择一个备份。");
                return;
            }
            BackupInfo backup = _backups[_backupList.SelectedIndex];
            string question = "将回滚到：\n" + backup.Describe() + "\n\n目录：" + backup.Directory +
                              "\n\n当前运行时会被这份备份替换（存档与配置也一起回到备份时的状态）。";
            if (SlateDialog.Confirm(this.Root, "回滚", question, "回滚", "取消", true) != DialogResult.Yes) return;

            try
            {
                ApplyResult result = Win.Updater.Rollback(backup.Directory);
                foreach (string note in result.Notes) Win.AppendLog("回滚：" + note);
                Win.SetStatus(result.Ok ? "已回滚到所选备份。" : "回滚失败：" + result.Message);
            }
            catch (Exception ex)
            {
                Win.SetStatus("回滚出错：" + ex.Message);
            }
            LoadBackups();
            Win.RefreshAll();
        }
    }
}
