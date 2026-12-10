using System.Text;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    internal sealed class LogsPage : PageBase
    {
        private readonly List<string> _lines = new List<string>();
        private SlateField _buffer;
        private SlateField _filter;
        private SlateSwitch _errorsOnly;
        private ListBox _fileList;
        private readonly List<string> _filePaths = new List<string>();
        private Label _crashValue;

        public LogsPage(MainWindow win) : base(win)
        {
        }

        protected override void BuildContent()
        {
            AddHeader("日志与诊断", "出问题先看这里。可以按关键字筛、只看报错，或者一键打包发出去。");

            var buffer = new SlateCard("启动器输出", "terminal");
            var layout = new CardLayout(buffer);
            layout.Text("筛选", layout.X, layout.Y + Theme.Px(3), Theme.Px(40), Theme.Px(24), Theme.Dim, Theme.Small);
            _filter = new SlateField(false, false, false);
            
            layout.Put(_filter, layout.X + Theme.Px(46), layout.Y, layout.W - Theme.Px(46) - Theme.Px(150), Theme.Px(30));
            _errorsOnly = new SlateSwitch();
            layout.Put(_errorsOnly, layout.Right - Theme.Px(140), layout.Y, Theme.Px(30), Theme.Px(30));
            layout.Text("只看报错", layout.Right - Theme.Px(104), layout.Y + Theme.Px(3), Theme.Px(100), Theme.Px(24), Theme.Dim, Theme.Small);
            layout.Gap(38);

            _buffer = new SlateField(true, true, true);
            layout.Put(_buffer, layout.X, layout.Y, layout.W, Theme.Px(260));
            layout.Gap(268);
            layout.StartButtons();
            var clear = layout.Button("清空", ButtonKind.Ghost, "trash", 84, 30);
            var copy = layout.Button("复制全部", ButtonKind.Ghost, "save", 110, 30);
            var save = layout.Button("保存到文件", ButtonKind.Ghost, "save", 130, 30);
            var bundle = layout.Button("一键打包诊断信息", ButtonKind.Primary, "download", 190, 30);
            layout.EndButtons();
            clear.Click += (s, e) =>
            {
                _lines.Clear();
                _buffer.Text = string.Empty;
            };
            copy.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(string.Join(Environment.NewLine, _lines));
                    Win.SetStatus("已复制到剪贴板。");
                }
                catch (Exception ex)
                {
                    Win.SetStatus("复制失败：" + ex.Message);
                }
            };
            save.Click += (s, e) => SaveBuffer();
            bundle.Click += (s, e) => BundleDiagnostics();
            _filter.TextChanged += (s, e) => Rerender();
            _errorsOnly.CheckedChanged += (s, e) => Rerender();
            Stack.AddCard(buffer, layout.Y);

            var files = new SlateCard("运行时日志文件", "book");
            layout = new CardLayout(files);
            _fileList = Widgets.List(layout.W, Theme.Px(5 * 30 + 6));
            layout.Put(Widgets.Frame(_fileList), layout.X, layout.Y, layout.W, _fileList.Height + 2);
            layout.Gap(_fileList.Height + 12);
            layout.StartButtons();
            var open = layout.Button("打开所选", ButtonKind.Secondary, "external", 120, 30);
            var openDir = layout.Button("打开日志目录", ButtonKind.Ghost, "folder", 140, 30);
            var zip = layout.Button("打包日志（larp.exe zip-logs）", ButtonKind.Ghost, "download", 250, 30);
            var refresh = layout.Button("刷新", ButtonKind.Ghost, "refresh", 84, 30);
            layout.EndButtons();
            open.Click += (s, e) =>
            {
                if (_fileList.SelectedIndex < 0 || _fileList.SelectedIndex >= _filePaths.Count)
                {
                    Win.SetStatus("先选择一个日志文件。");
                    return;
                }
                Win.OpenFile(_filePaths[_fileList.SelectedIndex]);
            };
            openDir.Click += (s, e) => Win.OpenFolder(Win.Paths.LarpLogsDir);
            refresh.Click += (s, e) => Refresh();
            zip.Click += (s, e) => RunZipLogs();
            Stack.AddCard(files, layout.Y);

            var crash = new SlateCard("最近一次崩溃", "warn");
            layout = new CardLayout(crash);
            _crashValue = layout.Value("", Theme.Subtext, Theme.Small, 22);
            layout.Note("从 Windows 应用程序事件日志里找 larp.exe 最近一次崩溃记录到的模块名；" +
                        "「device removed / device hung」通常说明显卡驱动或着色器管线出了问题。", Theme.Faint);
            Stack.AddCard(crash, layout.Y);

            Refresh();
        }

        public void Append(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            _lines.Add("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + line);
            if (_lines.Count > 3000) _lines.RemoveRange(0, 500);
            if (_buffer == null) return;
            try
            {
                _buffer.Box.AppendText(_lines[_lines.Count - 1] + Environment.NewLine);
            }
            catch (Exception)
            {
                // the control may not be created yet
            }
        }

        /// <summary>按关键字 / 只看报错重新渲染输出框。</summary>
        private void Rerender()
        {
            if (_buffer == null) return;
            string key = _filter == null ? null : _filter.Text;
            bool errorsOnly = _errorsOnly != null && _errorsOnly.Checked;

            var sb = new StringBuilder();
            foreach (string line in _lines)
            {
                if (errorsOnly && !LooksLikeError(line)) continue;
                if (!string.IsNullOrWhiteSpace(key) &&
                    line.IndexOf(key, StringComparison.OrdinalIgnoreCase) < 0) continue;
                sb.AppendLine(line);
            }
            _buffer.Text = sb.ToString();
        }

        private static bool LooksLikeError(string line)
        {
            return line.IndexOf("失败", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("错误", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("异常", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("fail", StringComparison.OrdinalIgnoreCase) >= 0
                || line.IndexOf("崩溃", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// 把排查问题需要的东西一次收齐：启动器输出、各内核日志、崩溃记录、当前配置和硬件信息。
        /// 打成一个 zip 放到桌面，直接发出去就行。
        /// </summary>
        private void BundleDiagnostics()
        {
            try
            {
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "诊断包-" + stamp);
                Directory.CreateDirectory(dir);

                File.WriteAllLines(Path.Combine(dir, "启动器输出.txt"), _lines);

                try
                {
                    if (Directory.Exists(Win.Paths.LarpLogsDir))
                        foreach (string f in Directory.GetFiles(Win.Paths.LarpLogsDir))
                        {
                            var info = new FileInfo(f);
                            if (info.Length > 8 * 1024 * 1024) continue;
                            File.Copy(f, Path.Combine(dir, "log-" + info.Name), true);
                        }
                }
                catch (Exception) { }

                var report = new StringBuilder();
                report.AppendLine("时间：" + DateTime.Now);
                report.AppendLine("游戏目录：" + Win.Settings.GameDir);
                report.AppendLine("显卡：" + (Win.PrimaryGpu == null ? "未知" : Win.PrimaryGpu.Name));
                if (Win.Sys != null)
                    report.AppendLine("内存：" + Win.Sys.RamText + "　虚拟内存：" + Win.Sys.PagefileText);
                report.AppendLine("渠道：" + Gpu.ChannelName(Win.EffectiveChannel));
                File.WriteAllText(Path.Combine(dir, "环境.txt"), report.ToString());

                Win.OpenFolder(dir);
                Win.SetStatus("诊断信息已打包到桌面：" + dir);
            }
            catch (Exception ex)
            {
                Win.SetStatus("打包失败：" + ex.Message);
            }
        }

        private void SaveBuffer()
        {
            try
            {
                Fs.EnsureDir(Win.Paths.LauncherLogsDir);
                string path = Path.Combine(Win.Paths.LauncherLogsDir, "launcher-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
                File.WriteAllLines(path, _lines);
                Win.SetStatus("已保存到 " + path);
            }
            catch (Exception ex)
            {
                Win.SetStatus("保存失败：" + ex.Message);
            }
        }

        private void RunZipLogs()
        {
            if (!File.Exists(Win.Paths.LarpExe))
            {
                Win.SetStatus("没有 larp.exe，无法打包日志。");
                return;
            }
            try
            {
                LaunchPlan plan = Planner.BuildSimple(Win.Paths, "打包日志", new[] { "zip-logs" });
                Win.AppendLog("== " + plan.Title + " ==");
                Win.AppendLog(plan.CommandLine);
                RunResult result = LarpRunner.Run(plan, Win.AppendLog, Win.AppendLog, () => false);
                Win.SetStatus("日志打包完成，退出码 " + result.ExitCode + "（ZIP 在 logs 目录）。");
            }
            catch (Exception ex)
            {
                Win.SetStatus("打包失败：" + ex.Message);
            }
            Refresh();
        }

        public override void Refresh()
        {
            if (_fileList == null) return;

            _fileList.Items.Clear();
            _filePaths.Clear();
            foreach (string dir in new[] { Win.Paths.LarpLogsDir, Win.Paths.LauncherLogsDir })
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string file in Directory.GetFiles(dir).OrderByDescending(File.GetLastWriteTime))
                {
                    var info = new FileInfo(file);
                    _fileList.Items.Add(info.Name + "　·　" + Fs.HumanBytes(info.Length) + "　·　" + info.LastWriteTime.ToString("MM-dd HH:mm"));
                    _filePaths.Add(file);
                }
            }
            if (_filePaths.Count == 0) _fileList.Items.Add("（还没有日志文件）");

            string module = CrashInfo.FindFaultingModule("larp.exe");
            _crashValue.Text = module == null ? "事件日志里没有 larp.exe 的崩溃记录。" : "最近一次崩溃模块：" + module;
            _crashValue.ForeColor = module == null ? Theme.Subtext : Theme.Accent;
        }
    }

    internal sealed class AboutPage : PageBase
    {
        private Label _systemValue;
        private Label _adviceValue;
        private Label _coresValue;
        private SlateCard _systemCard;

        public AboutPage(MainWindow win) : base(win)
        {
        }

        protected override void BuildContent()
        {
            AddHeader("关于", "启动器版本、目录位置与本机硬件情况。");

            var info = new SlateCard("启动器", "info");
            var layout = new CardLayout(info);
            // 版本号直接读程序集，别再写死（以前这里写死 1.0，和 csproj 的版本对不上）
            Version av = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version;
            string ver = av == null ? "1.0" : av.Major + "." + av.Minor + (av.Build > 0 ? "." + av.Build : string.Empty);
            layout.Value("豆姐SuperGTA启动器 " + ver + "　·　LARP / Doomsday / Nerr / jaxe / ReVIctory 多内核管理", Theme.Ink, Theme.Ui, 24);
            layout.Note("启动器目录：" + Win.Paths.ExeDir + "\n" +
                        "运行时目录：" + Win.Paths.LarpRoot + "\n" +
                        "数据目录：" + Win.Paths.StateRoot + "\n" +
                        "游戏目录：" + (string.IsNullOrEmpty(Win.Settings.GameDir) ? "（未设置）" : Win.Settings.GameDir),
                        Theme.Subtext);
            layout.Note("本软件完全免费，禁止任何形式的倒卖。如果你花钱买到了它，说明你上当受骗了。", Theme.Amber);
            Stack.AddCard(info, layout.Y);

            // 界面语言：默认跟着系统走，也可以手动切；切完立刻重建，不用重启。
            var lang = new SlateCard("界面语言", "info");
            layout = new CardLayout(lang);
            layout.Note("默认按系统语言自动选择；也可以在这里手动切换，切换后立即生效。", Theme.Subtext);
            var langSeg = new Segmented();
            langSeg.SetItems(new[] { "自动", "中文", "English" },
                Loc.Mode == "zh" ? 1 : (Loc.Mode == "en" ? 2 : 0));
            layout.Put(langSeg, layout.X, layout.Y, Theme.Px(360), Theme.Px(32));
            layout.Gap(42);
            langSeg.SelectedIndexChanged += (s, e) =>
            {
                string mode = langSeg.SelectedIndex == 1 ? "zh" : (langSeg.SelectedIndex == 2 ? "en" : "auto");
                Win.Prefs.Set(Loc.PrefKey, mode);
                Win.Prefs.Save();
                Win.ApplyLanguage();
            };
            Stack.AddCard(lang, layout.Y);

            var system = new SlateCard("本机硬件", "gpu");
            layout = new CardLayout(system);
            _systemValue = layout.Block("", Theme.Ink, Theme.Small, 8);
            _adviceValue = layout.Block("", Theme.Accent, Theme.Small, 10);
            _systemCard = system;
            Stack.AddCard(system, layout.Y);

            // 已装内核：出问题要报版本的时候，第一眼就能看到，不用再翻内核管理页。
            var cores = new SlateCard("已装内核", "cpu");
            layout = new CardLayout(cores);
            _coresValue = layout.Block("", Theme.Ink, Theme.Small, 10);
            layout.StartButtons();
            var goCores = layout.Button("打开内核管理", ButtonKind.Ghost, "cpu", 150, 30);
            goCores.Click += (s, e) => Win.ShowPage("cores");
            layout.EndButtons();
            Stack.AddCard(cores, layout.Y);

            // 常见操作：把「出事了怎么办」直接写在页面上，省得再问。
            var help = new SlateCard("遇到问题怎么办", "help");
            layout = new CardLayout(help);
            layout.Note(
                "启动失败：先看「日志与诊断」页，点「一键打包诊断信息」，把桌面上的文件夹发出来。\n" +
                "进游戏黑屏或卡死：去「画质与性能」把超分和补帧都关掉再启动。\n" +
                "闪退：同一页看「最近一次崩溃」，显示 device removed 基本就是显卡驱动或着色器的问题。\n" +
                "想换一套配置：去「配置档」页新建一个再切换，原来的不会被覆盖。",
                Theme.Subtext);
            layout.StartButtons();
            var goLogs = layout.Button("打开日志与诊断", ButtonKind.Ghost, "terminal", 160, 30);
            goLogs.Click += (s, e) => Win.ShowPage("logs");
            var goGuide = layout.Button("回到使用引导", ButtonKind.Ghost, "info", 150, 30);
            goGuide.Click += (s, e) => Win.ShowPage("guide");
            layout.EndButtons();
            Stack.AddCard(help, layout.Y);

            var links = new SlateCard("链接与目录", "external");
            layout = new CardLayout(links);
            layout.StartButtons();
            var official = layout.Button("官方仓库", ButtonKind.Ghost, "external", 120, 30);
            var fork = layout.Button("AMD 分支", ButtonKind.Ghost, "external", 120, 30);
            var releases = layout.Button("官方发布页", ButtonKind.Ghost, "external", 130, 30);
            var forkReleases = layout.Button("分支发布页", ButtonKind.Ghost, "external", 130, 30);
            layout.EndButtons();
            layout.StartButtons();
            var openData = layout.Button("数据目录", ButtonKind.Ghost, "folder", 110, 30);
            var openBackups = layout.Button("备份目录", ButtonKind.Ghost, "folder", 110, 30);
            var openProfiles = layout.Button("配置档目录", ButtonKind.Ghost, "folder", 120, 30);
            var openMenyoo = layout.Button("Menyoo 目录", ButtonKind.Ghost, "folder", 120, 30);
            layout.EndButtons();

            official.Click += (s, e) => Win.OpenUrl("https://github.com/gamingwithhomie/larp");
            fork.Click += (s, e) => Win.OpenUrl("https://github.com/iceboerg00/larp-amd");
            releases.Click += (s, e) => Win.OpenUrl(GithubSource.Official.ReleasesPage);
            forkReleases.Click += (s, e) => Win.OpenUrl(GithubSource.AmdFork.ReleasesPage);
            openData.Click += (s, e) => Win.OpenFolder(Win.Paths.StateRoot);
            openBackups.Click += (s, e) => Win.OpenFolder(Win.Paths.BackupsRoot);
            openProfiles.Click += (s, e) => Win.OpenFolder(Win.Paths.ProfilesRoot);
            openMenyoo.Click += (s, e) => Win.OpenFolder(Win.Paths.MenyooRoot);
            Stack.AddCard(links, layout.Y);

            Refresh();
        }

        public override void Refresh()
        {
            if (_systemValue == null) return;

            if (_coresValue != null)
            {
                var sb = new System.Text.StringBuilder();
                try
                {
                    var mgr = new CoreManager(Win.Paths);
                    var list = mgr.List();
                    string active = mgr.ActiveId;
                    int ready = 0;
                    foreach (InstalledCore c in list)
                    {
                        if (!c.Ready) continue;
                        ready++;
                        sb.AppendLine((c.Def.Id == active ? "▶ " : "　") + c.Def.Title +
                                      "　·　" + (string.IsNullOrEmpty(c.Version) ? "未知版本" : c.Version));
                    }
                    if (ready == 0) sb.AppendLine("还没有装任何内核。");
                }
                catch (Exception ex)
                {
                    sb.AppendLine("读取内核列表失败：" + ex.Message);
                }
                string coresText = sb.ToString().TrimEnd();
                _coresValue.Text = coresText;
                CardLayout.Measure(_coresValue, coresText);
                Stack.Relayout();
            }

            var text = new System.Text.StringBuilder();
            if (Win.Adapters.Count == 0)
            {
                text.AppendLine("显卡：未能识别");
            }
            else
            {
                foreach (AdapterInfo adapter in Win.Adapters)
                {
                    text.AppendLine("显卡：" + adapter.Name + "　·　" + adapter.VramText +
                                    (adapter.IsSoftware ? "　（软件渲染）" : string.Empty) +
                                    (adapter == Win.PrimaryGpu ? "　← 启动器使用" : string.Empty));
                }
            }
            text.AppendLine("内存：" + Win.Sys.RamText + "　·　提交 " + Win.Sys.CommitText);
            text.AppendLine("页面文件：" + Win.Sys.PagefileText + "　·　系统盘剩余 " + Fs.HumanBytes(Win.Sys.SystemDriveFreeBytes));
            text.AppendLine("推荐渠道：" + Gpu.ChannelName(Gpu.RecommendedChannel(Win.PrimaryGpu?.Vendor ?? GpuVendor.Unknown)));
            string systemText = text.ToString().TrimEnd();

            // Both blocks are measured here: the card height has to follow the real text, otherwise
            // the next card paints over the overflow.
            CardLayout.Measure(_systemValue, systemText);
            string advice = Win.Sys.HealthAdvice ?? string.Empty;
            _adviceValue.Visible = advice.Length > 0;
            CardLayout.Measure(_adviceValue, advice);
            _adviceValue.Top = _systemValue.Bottom + Theme.Px(8);
            if (_systemCard != null)
            {
                _systemCard.Fit((_adviceValue.Visible ? _adviceValue.Bottom : _systemValue.Bottom) + Theme.Px(10));
                Stack.Relayout();
            }
        }
    }
}
