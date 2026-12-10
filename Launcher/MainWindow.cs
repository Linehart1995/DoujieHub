using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    internal partial class MainWindow : Form
    {
        // ---- layout metrics (unscaled)
        private const int WinW = 1200;
        private const int WinH = 800;
        private const int TopH = 48;
        private const int SideW = 226;
        private const int SideWMin = 168;
        private const int SideWMax = 420;
        private const int SplitW = 6;
        private int _sideW = SideW;          // 未缩放的设计宽度，可拖拽
        private Panel _splitter;
        private bool _draggingSplit;
        private int _dragStartX;
        private int _dragStartW;
        private const int DockH = 66;

        // ---- services
        internal AppPaths Paths;
        private string _layoutReport;
        internal LauncherSettings Settings;
        internal LauncherPrefs Prefs = new LauncherPrefs();
        internal List<AdapterInfo> Adapters = new List<AdapterInfo>();
        internal AdapterInfo PrimaryGpu;
        internal SystemSnapshot Sys;
        internal HttpClient Http;
        internal ReleaseClient Releases;
        internal Updater Updater;
        internal ProfileManager Profiles;
        internal MenyooManager Menyoo;
        internal InstalledBuild Build = new InstalledBuild();

        internal bool Busy;
        internal CancellationTokenSource Cts;

        internal Channel EffectiveChannel => Gpu.Resolve(Settings.Channel, PrimaryGpu?.Vendor ?? GpuVendor.Unknown);

        // ---- shell controls
        private Panel _top;
        private Panel _sidebar;
        private Panel _stage;
        private Panel _dock;
        private Label _titleLabel;
        private Label _buildLabel;
        private GpuChip _gpuChip;
        private ToolTip _gpuTip;
        private Label _statusLabel;
        private Label _progressLabel;
        private Segmented _channelSeg;
        private SlateProgress _progress;
        private SlateButton _cancelButton;
        private SlateButton _playButton;
        private WindowButton _minimize;
        private WindowButton _maximize;
        private WindowButton _close;
        private readonly List<NavItem> _navItems = new List<NavItem>();
        private readonly List<Panel> _pages = new List<Panel>();
        private readonly System.Windows.Forms.Timer _resizeTimer;
        private readonly System.Windows.Forms.Timer _locTimer;
        private string _currentPage = "play";
        private bool _suppressChannelEvent;
        // The window is fixed size (MinimumSize == MaximumSize), so the only Resize events that ever
        // arrive are the minimise / restore pair. Rebuilding the page for those produced a blank frame
        // every time the window came back from the taskbar, so both are tracked and skipped.
        private Size _lastClientSize;
        private bool _wasIconic;

        // ---- pages
        internal PlayPage Play;
        internal SettingsPage Options;
        internal GameOptionsPage Game;
        internal ProfilesPage ProfilePage;
        internal CoresPage Cores;
        internal new UpdatePage Update;
        internal LogsPage Logs;
        internal AboutPage About;
        internal CachePage Cache;
        internal InGamePage InGame;
        internal ControlsPage Bindings;
        internal ModsPage Mods;
        internal VoicePage Voice;
        internal TrainersPage Trainers;
        internal UpscalePage Upscale;
        internal GuidePage Guide;

        public MainWindow()
        {
            Theme.Scale = Math.Max(1f, DeviceDpi / 96f);

            // 根目录整理：把旧布局（Larp / 启动器数据 / Menyoo）一次性搬成新布局
            // （内核\larp / 启动器数据 / 修改器）。必须早于 Paths 构造，否则路径已按旧名算好。
            // 真正的搬家逻辑在 DoujieHub.Core 的 AppPaths.Migrate 里，搬完会写 .layout-v3 标记，
            // 之后每次启动都直接跳过。
            _layoutReport = AppPaths.Migrate(AppDomain.CurrentDomain.BaseDirectory);
            string menyooMoved = AppPaths.MigrateMenyooToLibrary(AppDomain.CurrentDomain.BaseDirectory);
            if (!string.IsNullOrEmpty(menyooMoved)) _layoutReport = _layoutReport + "；" + menyooMoved;
            string v5 = AppPaths.MigrateV5(AppDomain.CurrentDomain.BaseDirectory);
            string v6 = AppPaths.MigrateV6(AppDomain.CurrentDomain.BaseDirectory);
            if (!string.IsNullOrEmpty(v5)) _layoutReport = _layoutReport + "；" + v5;
            if (!string.IsNullOrEmpty(v6)) _layoutReport = _layoutReport + "；" + v6;
            // 根目录下的中文目录改成英文名。放在其它搬家之后：旧布局先把东西搬到根目录，这里再统一改名。
            string en = AppPaths.MigrateEnglishDirs(AppDomain.CurrentDomain.BaseDirectory);
            if (!string.IsNullOrEmpty(en)) _layoutReport = _layoutReport + "；" + en;
            // 存档槽位并进 gamedata\：profiles\save → gamedata\slots。必须在改名之后做。
            string slots = AppPaths.MigrateSaveSlots(AppDomain.CurrentDomain.BaseDirectory);
            if (!string.IsNullOrEmpty(slots)) _layoutReport = _layoutReport + "；" + slots;
            MigrateBackups();

            Text = "豆姐SuperGTA启动器";
            // Set the window icon explicitly from the embedded multi-frame icon: relying on the exe's
            // default resource left the taskbar showing a stale, badly downscaled image.
            try { Icon = AppIcon.Load(); }
            catch (Exception) { /* keep the exe default */ }
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Theme.Night;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.Px(WinW), Theme.Px(WinH));
            MaximizeBox = true;
            MinimizeBox = true;
            ControlBox = true;
            ShowInTaskbar = true;
            // 窗口现在可以缩放：下限是设计尺寸，上限交给屏幕（最大化时由 WM_GETMINMAXINFO 夹到工作区）。
            MinimumSize = Size;
            MaximumSize = new Size(0, 0);
            DoubleBuffered = true;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _lastClientSize = ClientSize;

            _resizeTimer = new System.Windows.Forms.Timer { Interval = 220 };
            _resizeTimer.Tick += (s, e) =>
            {
                _resizeTimer.Stop();
                // Minimise / restore never changes the layout, and rebuilding the page while the
                // window is coming back is exactly what made it flash empty.
                if (WindowState == FormWindowState.Minimized) return;
                LayoutShell();
                if (!Busy) RebuildCurrent();
            };
            Resize += (s, e) =>
            {
                if (_stage == null) return;
                if (WindowState == FormWindowState.Minimized || ClientSize == _lastClientSize)
                {
                    _resizeTimer.Stop();
                    return;
                }
                _lastClientSize = ClientSize;
                // 壳层面板必须立刻跟着窗口走。之前只等 220ms 的防抖定时器，
                // 于是拖动过程中四周一直是没重绘的空白，松手后整体才跳一下——就是那个「卡屏闪一下」。
                // 贵的页面重建仍然交给定时器，只让排版实时跟上。
                LayoutShell();
                _resizeTimer.Stop();
                _resizeTimer.Start();
            };

            Paths = AppPaths.FromBaseDirectory();
            Paths.EnsureStateDirs();
            UiTiming.Mark("启动：路径与状态目录");

            Settings = new LauncherSettings();
            Settings.Load(Paths.LauncherIni);
            if (string.IsNullOrEmpty(Settings.GameDir)) Settings.GameDir = Paths.ReadGameDir() ?? string.Empty;
            Prefs.Load(Path.Combine(Paths.StateRoot, "launcher-prefs.ini"));
            Loc.Init(Prefs.Get(Loc.PrefKey));
            CustomEnvStore.Adopt(Paths, Settings);
            UiTiming.Mark("启动：配置");

            UiTiming.Time("启动：显卡探测", () =>
            {
                Adapters = GpuProbe.Enumerate();
                PrimaryGpu = GpuProbe.PickPrimary(Adapters);
            });
            UiTiming.Time("启动：系统信息", () => Sys = SystemInfo.Read());
            UiTiming.Mark("启动：硬件探测完成");

            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
            }
            catch (NotSupportedException)
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }
            Http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            Http.DefaultRequestHeaders.Add("User-Agent", "LARP-Launcher/2.0 (+local)");
            Releases = new ReleaseClient(Http);
            Updater = new Updater(Paths, Http);
            Profiles = new ProfileManager(Paths);
            Menyoo = new MenyooManager(Paths);
            // 游戏存档 + 游戏设置：全部内核共用 <启动器根>\gamedata\，
            // 每个内核的 data\ 都是指向它的联接。开机顺手接一遍（幂等，已经接好就什么也不做）。
            UiTiming.Time("启动：共用游戏数据", () =>
            {
                try
                {
                    var mgr = new CoreManager(Paths);
                    int linked = 0;
                    foreach (InstalledCore c in mgr.List())
                    {
                        if (string.IsNullOrEmpty(c.Root) || !Directory.Exists(c.Root)) continue;
                        CoreData.LinkResult r = CoreData.LinkGameData(Paths, c.Root, c.Def.DataRel);
                        if (r.Ok && r.Steps.Count > 0)
                        {
                            linked++;
                            foreach (string s in r.Steps) AppendLog("[gamedata] " + c.Def.Title + "：" + s);
                        }
                        else if (!r.Ok) AppendLog("[gamedata] " + c.Def.Title + " 没接上：" + r.Message);
                    }
                    if (linked > 0) AppendLog("[gamedata] " + linked + " 个内核已接到共用目录");
                }
                catch (Exception ex) { AppendLog("[gamedata] 接线失败：" + ex.Message); }
            });
            // 统一模组库摊平同步进每个内核的 mods\，这样任何内核都读得到同一份模组。
            try
            {
                int n = new CoreManager(Paths).SyncModLibrary();
                if (n > 0) AppendLog("[模组库] 已同步 " + n + " 项到全部内核");
            }
            catch (Exception ex) { AppendLog("[模组库] 同步失败：" + ex.Message); }
            UiTiming.Mark("启动：服务对象就绪");

            UiTiming.Time("启动：外壳（顶栏/侧栏/底栏）", BuildShell);
            UiTiming.Time("启动：全部页面构建", BuildPages);
            if (!string.IsNullOrEmpty(GpuProbe.LastError)) AppendLog("[显卡探测] " + GpuProbe.LastError);
            UiTiming.Time("启动：RefreshAll", RefreshAll);
            UiTiming.Time("启动：ShowPage(guide)", () => ShowPage("guide"));
            // 界面语言：首屏先翻一遍，之后每秒再扫一次，兜住运行中才填上去的动态文字。
            _locTimer = new System.Windows.Forms.Timer { Interval = 900 };
            _locTimer.Tick += (s, e) => Loc.Apply(this);
            _locTimer.Start();
            Loc.Apply(this);
            string startPage = Environment.GetEnvironmentVariable("LARP_LAUNCHER_PAGE");
            if (!string.IsNullOrEmpty(startPage)) ShowPage(startPage);
            SetStatus("就绪。" + (PrimaryGpu == null ? "未能识别显卡，渠道按 NVIDIA 稳定版处理。" : string.Empty));
            UiTiming.Mark("启动：首屏可交互");
            RunSelfTest();

            // 第一次启动弹一次「本软件免费，禁止倒卖」，看过就不再弹
            Shown += (s, e) => ShowFreeNoticeOnce();
        }

        /// <summary>写进 launcher-prefs.ini 的键名：看过「本软件免费」声明。</summary>
        private const string NoticePrefKey = "free_notice_ack";

        /// <summary>第一次启动弹一次「本软件免费，禁止倒卖」，点了「我知道了」之后不再弹。</summary>
        private void ShowFreeNoticeOnce()
        {
            try
            {
                // 自动化巡检 / 自检跑的时候不要弹，不然截图和自检都会被一个模态框挡住
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LARP_LAUNCHER_PAGE"))) return;
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST"))) return;
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LARP_LOC_DUMP"))) return;

                if (string.Equals(Prefs.Get(NoticePrefKey), "1", StringComparison.Ordinal)) return;

                SlateDialog.Notice(this, "本软件免费",
                    "本软件完全免费，禁止任何形式的倒卖。\n如果你花钱买到了它，说明你上当受骗了。");
                Prefs.Set(NoticePrefKey, "1");
                Prefs.Save();
            }
            catch (Exception)
            {
                // 弹不出来也不能影响启动
            }
        }

        /// <summary>Developer smoke test: LARP_LAUNCHER_AUTOTEST=scroll visits every page and dumps its metrics.</summary>
        /// <summary>
        /// 把 backups 根目录下的散装备份按功能归位。跑一次就结束，靠 .backups-v2 标记挡住。
        /// 之后每个功能都只往自己的子目录里写：controls / cores / branch-profiles /
        /// menyoo / worldsmith / mods / ext / launcher / voicepack / upscale。
        /// </summary>
        private void MigrateBackups()
        {
            try
            {
                // 注意：这里不能用 Paths.BackupsRoot——布局迁移跑在 Paths 构造之前，
                // 那时属性还是空的。直接按 exe 目录拼。
                string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "backups");
                if (!Directory.Exists(root)) return;
                string marker = Path.Combine(root, ".backups-v2");
                if (File.Exists(marker)) return;

                foreach (string dir in Directory.GetDirectories(root))
                {
                    string name = Path.GetFileName(dir);
                    string bucket = null;

                    if (name.Length == 15 && name[8] == '-'
                        && System.Text.RegularExpressions.Regex.IsMatch(name, @"^\d{8}-\d{6}$"))
                        bucket = "controls";                      // 按键设置页的裸时间戳备份
                    else if (name.StartsWith("menyoo-payload-", StringComparison.OrdinalIgnoreCase)
                          || name.StartsWith("menyoo-upgrade-", StringComparison.OrdinalIgnoreCase))
                        bucket = "menyoo";
                    else if (name.StartsWith("worldsmith-", StringComparison.OrdinalIgnoreCase))
                        bucket = "worldsmith";
                    else if (name.StartsWith("mfg-mount", StringComparison.OrdinalIgnoreCase))
                        bucket = "upscale";
                    else if (name.StartsWith("mods-", StringComparison.OrdinalIgnoreCase))
                        bucket = "mods";
                    else if (name.StartsWith("ext-", StringComparison.OrdinalIgnoreCase))
                        bucket = "ext";

                    if (bucket == null) continue;

                    string dest = Path.Combine(root, bucket, name);
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        if (!Directory.Exists(dest)) Directory.Move(dir, dest);
                    }
                    catch (Exception) { /* 单个搬不动就留着，不影响别的 */ }
                }

                File.WriteAllText(marker, DateTime.Now.ToString("o"));
            }
            catch (Exception) { }
        }

        private void RunSelfTest()
        {
            string autotest = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST");
            if (!string.IsNullOrEmpty(autotest) && autotest.IndexOf("scroll", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var timer = new System.Windows.Forms.Timer { Interval = 2500 };
                timer.Tick += (s, e) =>
                {
                    timer.Stop();
                    timer.Dispose();
                    try { DumpPages(); }
                    catch (Exception ex) { SetStatus("自检失败：" + ex.Message); }
                };
                timer.Start();
            }

            // LARP_LAUNCHER_AUTOTEST=busy 验证底栏占用 / 取消状态机：任务结束后「取消」必须消失、
            // 「启动游戏」必须恢复可点，迟到的进度回调不能把底栏复活，取消按钮必须真的取消。
            if (!string.IsNullOrEmpty(autotest) && autotest.IndexOf("busy", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var busyTimer = new System.Windows.Forms.Timer { Interval = 2500 };
                busyTimer.Tick += (s, e) =>
                {
                    busyTimer.Stop();
                    busyTimer.Dispose();

                    var text = new System.Text.StringBuilder();
                    bool ok = true;
                    Action<string, bool> check = (name, pass) =>
                    {
                        text.AppendLine((pass ? "PASS  " : "FAIL  ") + name);
                        if (!pass) ok = false;
                    };

                    try
                    {
                        check("初始：未占用（取消隐藏、启动游戏可点）", !Busy && !_cancelButton.Visible && _playButton.Enabled);

                        CancellationToken token = BeginRun("自检任务");
                        check("BeginRun：进入占用（取消出现、启动游戏灰置）",
                            Busy && _cancelButton.Visible && _cancelButton.Enabled && !_playButton.Enabled);

                        ReportProgress(0.5, "自检进度", 5, 10);
                        check("ReportProgress：进度条与百分比可见", _progressLabel.Visible && _progress.Value > 0);

                        EndRun();
                        check("EndRun：取消按钮消失、启动游戏恢复可点、进度清空",
                            !Busy && !_cancelButton.Visible && !_progress.Visible && !_progressLabel.Visible && _playButton.Enabled);

                        ReportProgress(0.9, "迟到的回调");
                        ReportIndeterminate("迟到的回调");
                        check("迟到的进度回调不会复活底栏",
                            !Busy && !_progressLabel.Visible && !_cancelButton.Visible && _playButton.Enabled);

                        CancellationToken token2 = BeginRun("自检取消");
                        check("再次 BeginRun：进入占用", Busy && _cancelButton.Visible);
                        CancelRun();
                        check("取消：任务令牌真的被取消，按钮置灰", token2.IsCancellationRequested && !_cancelButton.Enabled);
                        CancelRun();
                        check("再点一次取消：强制解除占用", !Busy && !_cancelButton.Visible && _playButton.Enabled);

                        SetBusy(true, "自检无令牌占用");
                        CancelRun();
                        check("无令牌的占用：取消可直接解除", !Busy && _playButton.Enabled);
                    }
                    catch (Exception ex)
                    {
                        ok = false;
                        text.AppendLine("EXCEPTION: " + ex);
                    }

                    try { SetBusy(false); } catch (Exception) { }
                    text.AppendLine("RESULT  : " + (ok ? "PASS" : "FAIL"));

                    try
                    {
                        string report = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
                        if (string.IsNullOrEmpty(report)) report = System.IO.Path.Combine(Paths.LauncherLogsDir, "busy-report.txt");
                        Fs.EnsureParent(report);
                        System.IO.File.WriteAllText(report, text.ToString());
                        SetStatus("底栏状态机自检完成：" + (ok ? "通过" : "有失败项"));
                    }
                    catch (Exception ex) { SetStatus("自检报告写入失败：" + ex.Message); }
                };
                busyTimer.Start();
            }

            // LARP_LAUNCHER_AUTOTEST=geom sweeps every page and reports buttons that are misaligned,
            // controls that overlap, children outside their parent and text that does not fit.
            if (!string.IsNullOrEmpty(autotest) && autotest.IndexOf("geom", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var geomTimer = new System.Windows.Forms.Timer { Interval = 3500 };
                geomTimer.Tick += (s, e) =>
                {
                    geomTimer.Stop();
                    geomTimer.Dispose();
                    try { DumpGeometry(); }
                    catch (Exception ex) { SetStatus("界面几何自检失败：" + ex.Message); }
                };
                geomTimer.Start();
            }

            // LARP_LAUNCHER_AUTOTEST=timing walks every page twice (cold build, then warm switch) and
            // reports how long each step took, so a laggy tab can be traced to a concrete step.
            if (!string.IsNullOrEmpty(autotest) && autotest.IndexOf("timing", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var timingTimer = new System.Windows.Forms.Timer { Interval = 2500 };
                timingTimer.Tick += (s, e) =>
                {
                    timingTimer.Stop();
                    timingTimer.Dispose();
                    try { DumpTiming(); }
                    catch (Exception ex) { SetStatus("耗时自检失败：" + ex.Message); }
                };
                timingTimer.Start();
            }

            // LARP_LAUNCHER_AUTOTEST=plan dumps the launch plan (command line + environment) without starting the game.
            if (!string.IsNullOrEmpty(autotest) && autotest.IndexOf("plan", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var planTimer = new System.Windows.Forms.Timer { Interval = 1500 };
                planTimer.Tick += (s, e) =>
                {
                    planTimer.Stop();
                    planTimer.Dispose();
                    try { DumpPlan(); }
                    catch (Exception ex) { SetStatus("启动计划自检失败：" + ex.Message); }
                };
                planTimer.Start();
            }

            // LARP_LAUNCHER_AUTOTEST=drift scrolls every page, refreshes it and checks that the content
            // did not drift down (the bug that pushed a whole page below the fold after a refresh).
            if (!string.IsNullOrEmpty(autotest) && autotest.IndexOf("drift", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var driftTimer = new System.Windows.Forms.Timer { Interval = 3000 };
                driftTimer.Tick += (s, e) =>
                {
                    driftTimer.Stop();
                    driftTimer.Dispose();
                    try { DumpDrift(); }
                    catch (Exception ex) { SetStatus("漂移自检失败：" + ex.Message); }
                };
                driftTimer.Start();
            }

            // LARP_LAUNCHER_AUTOTEST=pins applies the pinned settings.ini keys and reports what the file
            // now holds, so the "launcher overrides the in-game menu" path can be verified without
            // starting the game.
            if (!string.IsNullOrEmpty(autotest) && autotest.IndexOf("pins", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var pinsTimer = new System.Windows.Forms.Timer { Interval = 2000 };
                pinsTimer.Tick += (s, e) =>
                {
                    pinsTimer.Stop();
                    pinsTimer.Dispose();
                    try { DumpPins(); }
                    catch (Exception ex) { SetStatus("固定项自检失败：" + ex.Message); }
                };
                pinsTimer.Start();
            }

            // LARP_LAUNCHER_AUTOTEST=gaps verifies the v1.2.4 / branch-4.6 gap fixes without starting
            // the game: last-wins ini reads, the controls.ini search order, the renamed fork keys, the
            // new environment variables and the extra command-line arguments.
            if (!string.IsNullOrEmpty(autotest) && autotest.IndexOf("gaps", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var gapsTimer = new System.Windows.Forms.Timer { Interval = 2500 };
                gapsTimer.Tick += (s, e) =>
                {
                    gapsTimer.Stop();
                    gapsTimer.Dispose();
                    try { DumpGaps(); }
                    catch (Exception ex) { SetStatus("缺口自检失败：" + ex.Message); }
                };
                gapsTimer.Start();
            }

            // LARP_LAUNCHER_SCROLL=<px> scrolls the start page, so screenshots can look further down.
            string scroll = Environment.GetEnvironmentVariable("LARP_LAUNCHER_SCROLL");
            int offset;
            if (string.IsNullOrEmpty(scroll) || !int.TryParse(scroll, out offset) || offset <= 0) return;

            var scrollTimer = new System.Windows.Forms.Timer { Interval = 1800 };
            scrollTimer.Tick += (s, e) =>
            {
                scrollTimer.Stop();
                scrollTimer.Dispose();
                try
                {
                    PageBase page = CurrentPage();
                    if (page == null) return;
                    Panel root = page.Root;
                    root.AutoScrollPosition = new Point(0, offset);
                    root.PerformLayout();
                }
                catch (Exception)
                {
                    // screenshot helper only
                }
            };
            scrollTimer.Start();
        }

        /// <summary>Applies the launcher pins and reports the resulting settings.ini values.</summary>
        private void DumpPins()
        {
            var report = new StringBuilder();
            report.AppendLine("== pinned settings.ini keys " + DateTime.Now.ToString("HH:mm:ss") + " ==");
            int applied = UpscalePins.Apply(Paths, Prefs, line => report.AppendLine("log: " + line));
            report.AppendLine("applied=" + applied);

            try
            {
                List<GameOption> options = GameSettings.Load(Paths.TitleSettingsIni);
                foreach (string key in UpscalePins.PinKeys)
                {
                    GameOption option = options.FirstOrDefault(o => string.Equals(o.Key, key, StringComparison.OrdinalIgnoreCase));
                    string pref = Prefs.Get(UpscalePins.PrefKeyFor(key)) ?? "(none)";
                    report.AppendLine(key + "  pref=" + pref + "  ini=" + (option != null ? option.Value : "(missing)"));
                }
            }
            catch (Exception ex)
            {
                report.AppendLine("read back failed: " + ex.Message);
            }

            string outFile = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
            if (string.IsNullOrEmpty(outFile)) outFile = Path.Combine(Paths.LauncherLogsDir, "pins.txt");
            Fs.WriteAllTextAtomic(outFile, report.ToString());
            SetStatus("固定项自检完成。");
        }

        /// <summary>
        /// 界面几何自检：逐页走一遍控件树，报告错位 / 重叠 / 越界 / 文字被裁。
        /// 每次改界面之后都应该跑一遍，这是唯一能稳定抓住「某个按钮比旁边高 2 像素」的办法。
        /// </summary>
        private void DumpGeometry()
        {
            var text = new StringBuilder();
            text.AppendLine("== 界面几何自检 " + DateTime.Now.ToString("HH:mm:ss") + " ==");
            int total = 0;

            foreach (string key in PageKeys)
            {
                try
                {
                    ShowPage(key);
                    PageBase page = PageByKey(key);
                    if (page == null)
                    {
                        text.AppendLine("== " + key + " ==  MISSING");
                        continue;
                    }

                    // LARP_LAUNCHER_CORE 让带内核下拉的页面按指定内核重建一遍，
                    // 这样「换个内核之后页面长什么样」也能被自检覆盖到。
                    string forceCore = Environment.GetEnvironmentVariable("LARP_LAUNCHER_CORE");
                    var scoped = page as CoreScopedPage;
                    if (scoped != null && !string.IsNullOrEmpty(forceCore)) scoped.ForceCore(forceCore);

                    page.Root.PerformLayout();
                    Application.DoEvents();

                    List<UiGeometry.Issue> issues = UiGeometry.Analyze(key, page.Root);
                    total += issues.Count;
                    text.Append(UiGeometry.Report(key, issues));

                    // 现有检查只比「子控件 vs 父容器」，抓不到「页面比舞台宽、右边被窗口切掉」这种情况：
                    // 父容器自己也超宽时，子控件相对它永远不越界。这里补一条按舞台可视区算的。
                    total += CheckStageOverflow(key, page.Root, text);
                }
                catch (Exception ex)
                {
                    text.AppendLine("== " + key + " ==  EXCEPTION " + ex.Message);
                    total++;
                }
            }

            // 顶栏、侧栏、底栏也要查
            foreach (var pair in new[] { new { Key = "top", C = (Control)_top }, new { Key = "sidebar", C = (Control)_sidebar }, new { Key = "dock", C = (Control)_dock } })
            {
                if (pair.C == null) continue;
                List<UiGeometry.Issue> issues = UiGeometry.Analyze(pair.Key, pair.C);
                total += issues.Count;
                text.Append(UiGeometry.Report(pair.Key, issues));
            }

            text.AppendLine();
            text.AppendLine("问题总数: " + total);
            text.AppendLine(total == 0 ? "RESULT  : PASS" : "RESULT  : FAIL");

            string outFile = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
            if (string.IsNullOrEmpty(outFile)) outFile = Path.Combine(Paths.LauncherLogsDir, "geom.txt");
            Fs.WriteAllTextAtomic(outFile, text.ToString());
            SetStatus("界面几何自检完成，问题 " + total + " 个。");
        }

        /// <summary>
        /// 按舞台的可视宽度检查：任何控件的右边只要超过舞台右边缘，就说明它被窗口切掉了。
        /// 返回问题数。
        /// </summary>
        private int CheckStageOverflow(string key, Control root, StringBuilder text)
        {
            if (_stage == null || root == null) return 0;
            int stageWidth = _stage.ClientSize.Width;
            int count = 0;
            var bad = new List<string>();

            void Walk(Control c, int depth)
            {
                if (c == null || !c.Visible) return;
                if (depth > 0 && c.Width > 0 && c.Height > 0)
                {
                    try
                    {
                        Point tl = _stage.PointToClient(c.PointToScreen(Point.Empty));
                        int right = tl.X + c.Width;
                        if (right > stageWidth + 1)
                        {
                            bad.Add(c.GetType().Name + " 右边 " + right + " > 舞台 " + stageWidth
                                    + "（宽 " + c.Width + "，文本「" + Truncate(c.Text, 18) + "」）");
                        }
                    }
                    catch (Exception) { }
                }
                foreach (Control kid in c.Controls) Walk(kid, depth + 1);
            }

            Walk(root, 0);

            if (bad.Count > 0)
            {
                text.AppendLine("   [舞台越界] " + bad.Count + " 个控件右边被切：");
                foreach (string b in bad.Take(12)) text.AppendLine("      · " + b);
                if (bad.Count > 12) text.AppendLine("      · …… 另有 " + (bad.Count - 12) + " 个");
                count = bad.Count;
            }

            // 卡片内边距：内容右边应该离卡片右边至少一点距离，贴上去就是截图里那种「被切断」的样子。
            int pad = Theme.Px(10);
            var tight = new List<string>();
            void WalkCards(Control c)
            {
                if (c == null) return;
                if (c.GetType().Name == "SlateCard")
                {
                    foreach (Control kid in c.Controls)
                    {
                        if (!kid.Visible || kid.Width <= 0) continue;
                        if (kid.Right > c.ClientSize.Width - pad)
                        {
                            tight.Add(c.GetType().Name + " 内 " + kid.GetType().Name
                                      + " 右边 " + kid.Right + "，卡片宽 " + c.ClientSize.Width
                                      + "（文本「" + Truncate(kid.Text, 16) + "」）");
                        }
                    }
                }
                foreach (Control kid in c.Controls) WalkCards(kid);
            }
            WalkCards(root);

            if (tight.Count > 0)
            {
                text.AppendLine("   [贴边] " + tight.Count + " 个控件右边贴住卡片边缘：");
                foreach (string t in tight.Take(12)) text.AppendLine("      · " + t);
                if (tight.Count > 12) text.AppendLine("      · …… 另有 " + (tight.Count - 12) + " 个");
                count += tight.Count;
            }

            return count;
        }

        private static string Truncate(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length <= n ? s : s.Substring(0, n) + "…";
        }

        /// <summary>
        /// 耗时自检：先把每页从头构建一遍（冷启动），再切一遍（热切换），两次都分开记
        /// 「布局/构建」和「刷新读盘」。用户说的「启动卡一下」对应前者，「切标签卡一下」对应后者。
        /// </summary>
        private void DumpTiming()
        {
            UiTiming.Add("—— 以下：逐页冷构建 ——", 0);

            foreach (string key in PageKeys)
            {
                PageBase page = PageByKey(key);
                if (page == null) continue;
                try
                {
                    var sw = Stopwatch.StartNew();
                    page.Rebuild();
                    double rebuildMs = sw.Elapsed.TotalMilliseconds;
                    sw.Restart();
                    page.Refresh();
                    double refreshMs = sw.Elapsed.TotalMilliseconds;
                    UiTiming.Add("冷 " + key + "  重建", rebuildMs);
                    UiTiming.Add("冷 " + key + "  刷新", refreshMs);
                }
                catch (Exception ex)
                {
                    UiTiming.Add("冷 " + key + "  异常 " + ex.Message, 0);
                }
            }

            UiTiming.Add("—— 以下：逐页热切换（已构建过）——", 0);

            foreach (string key in PageKeys)
            {
                try
                {
                    ShowPage(key);
                }
                catch (Exception ex)
                {
                    UiTiming.Add("热 " + key + "  异常 " + ex.Message, 0);
                }
            }

            UiTiming.Dump(Path.Combine(Paths.LauncherLogsDir, "timing.txt"));
            SetStatus("耗时自检完成。");
        }

        private void DumpDrift()
        {
            var text = new StringBuilder();
            text.AppendLine("== scroll drift test " + DateTime.Now.ToString("HH:mm:ss") + " ==");
            text.AppendLine("(expect firstVirtualTop near " + Theme.Px(18) + " and scrollMax = contentBottom + 11)");
            foreach (string key in PageKeys)
            {
                try
                {
                    ShowPage(key);
                    PageBase page = PageByKey(key);
                    if (page == null)
                    {
                        text.AppendLine(key + "  MISSING");
                        continue;
                    }

                    Panel root = page.Root;
                    root.PerformLayout();

                    int max = Math.Max(0, root.VerticalScroll.Maximum - root.ClientSize.Height);
                    int target = Math.Min(200, max);
                    root.AutoScrollPosition = new Point(0, target);
                    root.PerformLayout();

                    page.Refresh();
                    root.PerformLayout();

                    int offset = root.DisplayRectangle.Y;
                    int firstTop = int.MaxValue;
                    int bottom = 0;
                    foreach (Control child in root.Controls)
                    {
                        int virtualTop = child.Top - offset;
                        if (virtualTop < firstTop) firstTop = virtualTop;
                        bottom = Math.Max(bottom, child.Bottom - offset);
                    }

                    text.AppendLine(key +
                                    "  scrolled=" + target +

                                    "  firstVirtualTop=" + firstTop +
                                    "  contentBottom=" + bottom +
                                    "  scrollMax=" + root.VerticalScroll.Maximum +
                                    "  autoMin=" + root.AutoScrollMinSize.Height);
                }
                catch (Exception ex)
                {
                    text.AppendLine(key + "  ERROR " + ex.Message);
                }
            }

            string path = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
            if (string.IsNullOrEmpty(path)) path = Path.Combine(Paths.LauncherLogsDir, "drift.txt");
            try
            {
                Fs.EnsureParent(path);
                File.WriteAllText(path, text.ToString());
                SetStatus("漂移自检完成：" + path);
            }
            catch (Exception ex)
            {
                SetStatus("漂移自检写入失败：" + ex.Message);
            }
        }

        private void DumpGaps()
        {
            var text = new StringBuilder();
            text.AppendLine("== v1.2.4 / 分支 4.6 缺口自检 " + DateTime.Now.ToString("HH:mm:ss") + " ==");
            bool ok = true;
            Action<string, bool> check = (name, pass) =>
            {
                text.AppendLine((pass ? "PASS  " : "FAIL  ") + name);
                if (!pass) ok = false;
            };

            // ---- ① + ② last-wins ini on a scratch file
            try
            {
                string scratch = Path.Combine(Path.GetTempPath(), "larp-gaps-" + Guid.NewGuid().ToString("N") + ".ini");
                File.WriteAllText(scratch, "profile = modern\r\nmove_up = W\r\nmove_up = W, NUM8\r\njump = SPACE\r\n");
                IniFile ini = IniFile.Load(scratch);

                check("① 重复键：GetLast 取最后一行（W, NUM8）", ini.GetLast(null, "move_up") == "W, NUM8");
                check("① 重复键：Get 仍取第一行（W）", ini.Get(null, "move_up") == "W");
                check("① 重复键：CountKeys = 2", ini.CountKeys(null, "move_up") == 2);

                ini.SetLast(null, "move_up", "X");
                ini.Save();
                IniFile again = IniFile.Load(scratch);
                check("① SetLast 只改最后一行", again.Get(null, "move_up") == "W" && again.GetLast(null, "move_up") == "X");

                again.RemoveLast(null, "move_up");
                again.Save();
                IniFile third = IniFile.Load(scratch);
                check("① RemoveLast 只删最后一行", third.Get(null, "move_up") == "W" && third.CountKeys(null, "move_up") == 1);
                check("① 其它键不受影响", third.GetLast(null, "jump") == "SPACE");

                IniFile missing = IniFile.Load(scratch);
                missing.SetLast(null, "focus", "CAPSLOCK");
                missing.Save();
                check("① 键不存在时 SetLast 会新增", IniFile.Load(scratch).GetLast(null, "focus") == "CAPSLOCK");

                try { File.Delete(scratch); } catch (Exception) { }
            }
            catch (Exception ex)
            {
                ok = false;
                text.AppendLine("EXCEPTION ①: " + ex);
            }

            // ---- ② controls.ini search order
            try
            {
                string state = Bindings == null ? "(no controls page)" : Bindings.DebugState();
                text.AppendLine("controls: " + state);
                check("② 解析出了 controls.ini 路径", state.IndexOf("path=", StringComparison.Ordinal) >= 0 &&
                                                   state.IndexOf("path=(null)", StringComparison.Ordinal) < 0);
            }
            catch (Exception ex)
            {
                ok = false;
                text.AppendLine("EXCEPTION ②: " + ex);
            }

            // ---- ③ + ④ fork keys: probe, options.ini write, env / cli wiring
            try
            {
                text.AppendLine("probe:");
                foreach (string line in UpscalePage.DebugProbeReport(Paths).Split('\n'))
                {
                    if (line.Trim().Length > 0) text.AppendLine("  " + line.TrimEnd());
                }

                string optionsIni = Paths.OptionsIni;
                bool hadOptions = !string.IsNullOrEmpty(optionsIni) && File.Exists(optionsIni);
                string original = hadOptions ? File.ReadAllText(optionsIni) : null;

                var scratchPrefs = new LauncherPrefs();
                scratchPrefs.Set(UpscalePage.PrefOptGameTaa, "keep");
                scratchPrefs.Set(UpscalePage.PrefOptCompileThreads, "max");
                scratchPrefs.Set(UpscalePage.PrefOptFgHudless, "off");
                scratchPrefs.Set(UpscalePage.PrefOptWaveLanes, "32");

                var log = new List<string>();
                UpscalePins.Apply(Paths, scratchPrefs, line => log.Add(line));
                string written = hadOptions || File.Exists(optionsIni) ? File.ReadAllText(optionsIni) : string.Empty;
                check("③ options.ini 写出 game_taa = keep", written.IndexOf("game_taa = keep", StringComparison.OrdinalIgnoreCase) >= 0);
                check("④ options.ini 写出 compile_threads = max", written.IndexOf("compile_threads = max", StringComparison.OrdinalIgnoreCase) >= 0);
                check("④ options.ini 写出 fg_hudless = off", written.IndexOf("fg_hudless = off", StringComparison.OrdinalIgnoreCase) >= 0);
                check("④ options.ini 写出 wave_lanes = 32", written.IndexOf("wave_lanes = 32", StringComparison.OrdinalIgnoreCase) >= 0);

                // put the user's file back exactly as it was
                if (hadOptions)
                {
                    Fs.WriteAllTextAtomic(optionsIni, original);
                    check("③ options.ini 已还原", File.ReadAllText(optionsIni) == original);
                }
                else if (File.Exists(optionsIni))
                {
                    File.Delete(optionsIni);
                    check("③ 自检建的 options.ini 已删除", !File.Exists(optionsIni));
                }

                LaunchPlan plan = Planner.BuildPlay(Paths, Settings, EffectiveChannel, Settings.GameDir ?? string.Empty, false);
                PlanTweaks.Apply(plan, Paths, Settings, scratchPrefs);
                PlanTweaks.ApplyArgs(plan, Paths, scratchPrefs);

                bool exeHasCli = UpscalePins.ExeHasFlag(Paths, "--game-taa");
                check("③ 命令行参数：只有 exe 真有该参数时才追加",
                    plan.Args.Contains("--game-taa") == exeHasCli);
                check("④ fg_hudless=off → LARP_FG_HUDLESS=0",
                    plan.Env.TryGetValue("LARP_FG_HUDLESS", out string hudless) && hudless == "0");
                check("④ compile_threads=max → LARP_PRELOAD_THREADS=max",
                    plan.Env.TryGetValue("LARP_PRELOAD_THREADS", out string threads) && threads == "max");
                text.AppendLine("cmd(scratch): " + plan.CommandLine);
            }
            catch (Exception ex)
            {
                ok = false;
                text.AppendLine("EXCEPTION ③④: " + ex);
            }

            // ---- ⑥ extra command-line arguments
            try
            {
                List<string> tokens = PlanTweaks.SplitArguments("  --lang zh-CN   --card-budget \"2000\"  ");
                check("⑥ 参数切分：空白与引号", tokens.Count == 4 && tokens[0] == "--lang" && tokens[1] == "zh-CN" &&
                                                 tokens[2] == "--card-budget" && tokens[3] == "2000");
                check("⑥ 空串不产生参数", PlanTweaks.SplitArguments("   ").Count == 0);

                var extraPrefs = new LauncherPrefs();
                extraPrefs.Set("extra_args", "--lang zh-CN");
                LaunchPlan plan = Planner.BuildPlay(Paths, Settings, EffectiveChannel, Settings.GameDir ?? string.Empty, false);
                int before = plan.Args.Count;
                PlanTweaks.ApplyArgs(plan, Paths, extraPrefs);
                int separator = plan.Args.IndexOf("--");
                int langAt = plan.Args.IndexOf("--lang");
                check("⑥ 附加参数写进 larp 的参数区（在 -- 之前）",
                    plan.Args.Count == before + 2 && langAt >= 0 &&
                    (separator < 0 || langAt < separator) &&
                    plan.Args[langAt + 1] == "zh-CN");
                text.AppendLine("cmd(extra): " + plan.CommandLine);
            }
            catch (Exception ex)
            {
                ok = false;
                text.AppendLine("EXCEPTION ⑥: " + ex);
            }

            // ---- ⑤ new environment variables reach the plan through custom_env
            try
            {
                var env = new CustomEnv();
                env.Load("LARP_DLSS_PRESET=K\nLARP_KEPT_MIPS_MB=256\nLARP_NATIVE_SHADERS=191ecaed66eea3b1\nLARP_DSTORAGE_FILE_READS=2");
                check("⑤ 四个新变量都能写进 custom_env",
                    env.Get("LARP_DLSS_PRESET") == "K" && env.Get("LARP_KEPT_MIPS_MB") == "256" &&
                    env.Get("LARP_NATIVE_SHADERS") == "191ecaed66eea3b1" && env.Get("LARP_DSTORAGE_FILE_READS") == "2");
                var reread = new CustomEnv();
                reread.Load(env.Serialize());
                check("⑤ 序列化后能读回", reread.Get("LARP_DLSS_PRESET") == "K" &&
                                       reread.Get("LARP_DSTORAGE_FILE_READS") == "2");
            }
            catch (Exception ex)
            {
                ok = false;
                text.AppendLine("EXCEPTION ⑤: " + ex);
            }

            text.AppendLine("RESULT  : " + (ok ? "PASS" : "FAIL"));

            string path = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
            if (string.IsNullOrEmpty(path)) path = Path.Combine(Paths.LauncherLogsDir, "gaps-report.txt");
            try
            {
                Fs.EnsureParent(path);
                File.WriteAllText(path, text.ToString());
                SetStatus("缺口自检完成：" + (ok ? "通过" : "有失败项"));
            }
            catch (Exception ex)
            {
                SetStatus("缺口自检写入失败：" + ex.Message);
            }
        }

        private void DumpPlan()
        {
            var text = new StringBuilder();
            text.AppendLine("== launch plan " + DateTime.Now.ToString("HH:mm:ss") + " ==");
            try
            {
                LaunchPlan plan = Planner.BuildPlay(Paths, Settings, EffectiveChannel, Settings.GameDir ?? string.Empty, false);
                PlanTweaks.Apply(plan, Paths, Settings, Prefs);
                PlanTweaks.ApplyArgs(plan, Paths, Prefs);
                CoreTweaks.Apply(plan, Paths, Settings, Prefs);
                text.AppendLine("title: " + plan.Title);
                text.AppendLine("cmd: " + plan.CommandLine);
                text.AppendLine("== env ==");
                var keys = new List<string>();
                foreach (KeyValuePair<string, string> pair in plan.Env) keys.Add(pair.Key);
                keys.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string key in keys) text.AppendLine(key + " = " + plan.Env[key]);
            }
            catch (Exception ex)
            {
                text.AppendLine("ERROR " + ex.Message);
            }

            string path = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
            if (string.IsNullOrEmpty(path)) path = Path.Combine(Paths.LauncherLogsDir, "plan-dump.txt");
            try
            {
                Fs.EnsureParent(path);
                File.WriteAllText(path, text.ToString());
                SetStatus("启动计划已导出：" + path);
            }
            catch (Exception ex)
            {
                SetStatus("启动计划导出失败：" + ex.Message);
            }
        }

        private PageBase CurrentPage()
        {
            foreach (string key in PageKeys)
            {
                PageBase page = PageByKey(key);
                if (page != null && page.Root != null && page.Root.Visible) return page;
            }
            return null;
        }

        private void DumpPages()
        {
            var text = new StringBuilder();
            text.AppendLine("== page metrics " + DateTime.Now.ToString("HH:mm:ss") + " ==");
            foreach (string key in PageKeys)
            {
                try
                {
                    ShowPage(key);
                    PageBase page = PageByKey(key);
                    if (page == null)
                    {
                        text.AppendLine(key + "  MISSING");
                        continue;
                    }

                    Panel root = page.Root;
                    root.PerformLayout();
                    int offset = root.DisplayRectangle.Y;
                    int bottom = 0;
                    string worst = "-";
                    foreach (Control child in root.Controls)
                    {
                        int childBottom = child.Bottom - offset;
                        if (childBottom <= bottom) continue;
                        bottom = childBottom;
                        worst = child.GetType().Name + " h=" + child.Height;
                    }

                    text.AppendLine(key +
                                    "  client=" + root.ClientSize.Width + "x" + root.ClientSize.Height +
                                    "  scrollMax=" + root.VerticalScroll.Maximum +
                                    "  scrollVisible=" + root.VerticalScroll.Visible +
                                    "  contentBottom=" + bottom + " (" + worst + ")" +
                                    "  autoMin=" + root.AutoScrollMinSize.Height);
                }
                catch (Exception ex)
                {
                    text.AppendLine(key + "  ERROR " + ex.Message);
                }
            }

            text.AppendLine("== nav ==");
            foreach (NavItem item in _navItems)
            {
                text.AppendLine(item.Key + "  " + item.Text + "  " + item.Bounds);
            }

            string path = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
            if (string.IsNullOrEmpty(path)) path = Path.Combine(Paths.LauncherLogsDir, "selftest.txt");
            try
            {
                Fs.EnsureParent(path);
                File.WriteAllText(path, text.ToString());
                SetStatus("自检完成：" + path);
            }
            catch (Exception ex)
            {
                SetStatus("自检写入失败：" + ex.Message);
            }
        }

        // ------------------------------------------------------------------ shell

        private void BuildShell()
        {
            _top = new Panel { BackColor = Theme.Night };
            // 双击标题栏 = 最大化 / 还原，和普通窗口一样。
            _top.DoubleClick += (s, e) => ToggleMaximize();
            _top.Paint += (s, e) =>
            {
                Theme.SetupGraphics(e.Graphics);
                using (var pen = new Pen(Theme.Hairline, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, _top.Height - 1, _top.Width, _top.Height - 1);
                }
                using (var brush = new SolidBrush(Theme.Accent))
                {
                    e.Graphics.FillRectangle(brush, Theme.Px(18), Theme.Px(16), Theme.Px(3), Theme.Px(16));
                }
            };
            _top.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                Native.ReleaseCapture();
                Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, Native.HTCAPTION, IntPtr.Zero);
            };

            _titleLabel = Widgets.Label("豆姐SuperGTA启动器", Theme.Ink, Theme.UiBold);
            _titleLabel.AutoSize = true;
            _buildLabel = Widgets.Label("", Theme.Dim, Theme.Small);
            _buildLabel.AutoEllipsis = true;
            _gpuChip = new GpuChip();
            _gpuTip = new ToolTip();

            // 标题和构建信息是 _top 的子控件，会吃掉鼠标事件，导致只有标题栏的空白处能拖窗口。
            // 这里给它们补上同样的拖动 / 双击行为。
            foreach (Label lbl in new[] { _titleLabel, _buildLabel })
            {
                lbl.MouseDown += (s, e) =>
                {
                    if (e.Button != MouseButtons.Left) return;
                    Native.ReleaseCapture();
                    Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, Native.HTCAPTION, IntPtr.Zero);
                };
                lbl.DoubleClick += (s, e) => ToggleMaximize();
            }

            _channelSeg = new Segmented();
            _channelSeg.SetItems(new[] { "自动", "NVIDIA", "AMD" }, (int)Settings.Channel);
            _channelSeg.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressChannelEvent) return;
                Settings.Channel = (Channel)_channelSeg.SelectedIndex;
                SaveSettings();
                Options.Rebuild();
                RefreshAll();
            };

            _minimize = new WindowButton("minimize");
            _minimize.Click += (s, e) => MinimizeAnimated();
            _maximize = new WindowButton("maximize");
            _maximize.Click += (s, e) => ToggleMaximize();
            _close = new WindowButton("close");
            _close.Click += (s, e) => Close();

            _top.Controls.Add(_titleLabel);
            _titleLabel.DoubleClick += (s, e) => ToggleMaximize();
            _top.Controls.Add(_buildLabel);
            _top.Controls.Add(_gpuChip);
            _top.Controls.Add(_channelSeg);
            _top.Controls.Add(_minimize);
            _top.Controls.Add(_maximize);
            _top.Controls.Add(_close);

            _sidebar = new Panel { BackColor = Theme.Night, AutoScroll = true };
            Widgets.ApplyDarkScrollbars(_sidebar);

            // 卡片区与功能区之间的竖线：横向拖拽改卡片区宽度，双击恢复默认。
            _splitter = new Panel { BackColor = Theme.Hairline, Cursor = Cursors.SizeWE };
            _splitter.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                _draggingSplit = true;
                _dragStartX = Cursor.Position.X;
                _dragStartW = _sideW;
                _splitter.Capture = true;
            };
            _splitter.MouseMove += (s, e) =>
            {
                if (!_draggingSplit) return;
                int dx = Cursor.Position.X - _dragStartX;
                int want = _dragStartW + (int)(dx / Theme.Scale);
                if (want < SideWMin) want = SideWMin;
                if (want > SideWMax) want = SideWMax;
                if (want == _sideW) return;
                _sideW = want;
                // 拖拽过程中每次移动都在重排整个壳层，不挂起布局就会留下一串旧竖线残影。
                // 整棵树挂起 -> 一次重排 -> 整体失效重绘，残影就没了。
                SuspendLayout();
                try { LayoutShell(); }
                finally
                {
                    ResumeLayout(false);
                    Invalidate(true);
                }
            };
            _splitter.MouseUp += (s, e) =>
            {
                if (!_draggingSplit) return;
                _draggingSplit = false;
                _splitter.Capture = false;
                BuildNav();
            };
            _splitter.DoubleClick += (s, e) =>
            {
                _sideW = SideW;
                LayoutShell();
                BuildNav();
            };
            _splitter.Paint += (s, e) =>
            {
                Theme.SetupGraphics(e.Graphics);
                int cx = _splitter.Width / 2;
                int cy = _splitter.Height / 2;
                using (var pen = new Pen(Theme.BorderCrisp, 1f))
                {
                    for (int i = -1; i <= 1; i++)
                        e.Graphics.DrawLine(pen, cx + i * Theme.Px(2), cy - Theme.Px(9), cx + i * Theme.Px(2), cy + Theme.Px(9));
                }
            };
            _splitter.MouseEnter += (s, e) => _splitter.BackColor = Theme.Accent;
            _splitter.MouseLeave += (s, e) => { if (!_draggingSplit) _splitter.BackColor = Theme.Hairline; };
            Controls.Add(_splitter);

            // 无边框窗口的边缘缩放：WM_NCHITTEST 会被铺满客户区的子面板吃掉，永远到不了窗口本身。
            // 所以直接在各个壳层面板上判边缘，命中就发 NCLBUTTONDOWN 让系统去缩放。
            foreach (Panel shell in new[] { _top, _sidebar, _stage, _dock })
                WireEdgeResize(shell);
            foreach (Control c in new Control[] { _top, _sidebar, _stage, _dock, _splitter })
                EnableDoubleBuffer(c);
            _sidebar.Paint += (s, e) =>
            {
                Theme.SetupGraphics(e.Graphics);
                using (var pen = new Pen(Theme.Hairline, 1f))
                {
                    e.Graphics.DrawLine(pen, _sidebar.Width - 1, 0, _sidebar.Width - 1, _sidebar.Height);
                }
            };
            BuildNav();

            _stage = new Panel { BackColor = Theme.Stage };

            _dock = new Panel { BackColor = Theme.Night };
            _dock.Paint += (s, e) =>
            {
                Theme.SetupGraphics(e.Graphics);
                using (var pen = new Pen(Theme.Hairline, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, 0, _dock.Width, 0);
                }
            };

            _statusLabel = Widgets.Label("", Theme.Subtext, Theme.Small);
            _statusLabel.AutoEllipsis = true;

            _progressLabel = Widgets.Label("", Theme.Accent, Theme.Tiny, ContentAlignment.MiddleLeft);
            _progressLabel.AutoEllipsis = true;
            _progressLabel.Visible = false;

            _progress = new SlateProgress { Visible = false };

            _cancelButton = Widgets.Button("取消", ButtonKind.Ghost, null, 70, 30);
            _cancelButton.Visible = false;
            _cancelButton.Click += (s, e) => CancelRun();

            _playButton = Widgets.Button("启动游戏", ButtonKind.Primary, "play", 180, 38);
            _playButton.Click += (s, e) => Play.RunGame(false);

            _dock.Controls.Add(_statusLabel);
            _dock.Controls.Add(_progressLabel);
            _dock.Controls.Add(_progress);
            _dock.Controls.Add(_cancelButton);
            _dock.Controls.Add(_playButton);

            Controls.Add(_stage);
            Controls.Add(_sidebar);
            Controls.Add(_top);
            Controls.Add(_dock);

            // 边缘缩放走应用级消息过滤器，不往窗口里加任何控件。
            // 之前试过在窗口上铺一层透明抓手面板，结果要么去画父控件背景糊出色块，
            // 要么留一块不重绘的区域出现虚线虚影。过滤器不参与绘制，没有这些副作用。
            Application.AddMessageFilter(new EdgeResizeFilter(this));

            LayoutShell();
        }

        /// <summary>
        /// 无边框窗口的边缘缩放。
        /// WM_NCHITTEST 在鼠标位于子控件上时发给子控件，永远到不了窗口本身；
        /// 所以这里用应用级过滤器拦下所有 WM_LBUTTONDOWN / WM_MOUSEMOVE，
        /// 自己判边缘，命中就把按下转成系统的边框拖拽。
        /// </summary>
        private sealed class EdgeResizeFilter : IMessageFilter
        {
            private const int WM_LBUTTONDOWN = 0x0201;
            private const int WM_MOUSEMOVE = 0x0200;
            private const int WM_SETCURSOR = 0x0020;

            private readonly MainWindow _win;
            private Cursor _last;

            public EdgeResizeFilter(MainWindow win)
            {
                _win = win;
            }

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != WM_LBUTTONDOWN && m.Msg != WM_MOUSEMOVE && m.Msg != WM_SETCURSOR) return false;
                if (_win == null || _win.IsDisposed || !_win.Visible) return false;
                if (_win.WindowState != FormWindowState.Normal) return false;

                int hit = HitTest();

                // 光标必须走 WM_SETCURSOR 并把消息吃掉。
                // 之前在 WM_MOUSEMOVE 里设 Cursor.Current，但没吃掉消息，
                // 下面那个子控件紧接着又把它自己的光标设回去，于是鼠标来回闪。
                if (m.Msg == WM_SETCURSOR)
                {
                    if (hit == 0) return false;
                    // 必须直接调 Win32 的 SetCursor。Cursor.Current 只是改 .NET 的属性，
                    // 消息被吃掉之后系统不会立刻用它，光标看着就没变。
                    SetCursor(CursorFor(hit).Handle);
                    return true;
                }

                if (m.Msg == WM_MOUSEMOVE) return false;

                if (hit == 0) return false;
                Native.ReleaseCapture();
                Native.SendMessage(_win.Handle, Native.WM_NCLBUTTONDOWN, (IntPtr)hit, IntPtr.Zero);
                return true;
            }

            private int HitTest()
            {
                Point c = _win.PointToClient(Cursor.Position);
                int w = _win.ClientSize.Width, h = _win.ClientSize.Height;
                int grip = Theme.Px(6);
                int corner = Theme.Px(13);

                bool left = c.X <= grip;
                bool right = c.X >= w - grip;
                bool top = c.Y <= grip;
                bool bottom = c.Y >= h - grip;
                bool nearCorner = c.X <= corner || c.X >= w - corner;

                if (left && top) return HTTOPLEFT;
                if (right && top) return HTTOPRIGHT;
                if (left && bottom) return HTBOTTOMLEFT;
                if (right && bottom) return HTBOTTOMRIGHT;
                if (left) return HTLEFT;
                if (right) return HTRIGHT;
                // 顶边中段留给标题栏拖动，只在靠两端时才当缩放边。
                if (top && nearCorner) return HTTOP;
                if (bottom) return HTBOTTOM;
                return 0;
            }

            private static Cursor CursorFor(int hit)
            {
                switch (hit)
                {
                    case HTLEFT:
                    case HTRIGHT: return Cursors.SizeWE;
                    case HTTOP:
                    case HTBOTTOM: return Cursors.SizeNS;
                    case HTTOPLEFT:
                    case HTBOTTOMRIGHT: return Cursors.SizeNWSE;
                    case HTTOPRIGHT:
                    case HTBOTTOMLEFT: return Cursors.SizeNESW;
                    default: return Cursors.Default;
                }
            }
        }

        /// <summary>Rebuilds the sidebar: the fixed pages grouped by purpose, then one entry per mounted launcher.</summary>
        private void BuildNav()
        {
            if (_sidebar == null) return;

            _sidebar.Controls.Clear();
            _navItems.Clear();

            // key, label, icon, section
            // 「内核更新」入口在「画质与性能」页里；「游玩」「外部启动器」两页已删除；
            // 「超分与补帧」并入「画质」；性能调优（全是 LARP_OPT_* 环境变量）移到「内核选项」。
            string[,] nav = new string[,]
            {
                { "guide", "使用引导", "info", "游戏" },
                { "cores", "内核管理", "cpu", "" },
                { "profiles", "配置档", "layers", "" },
                { "upscale", "画质与性能", "maximize", "" },
                { "cache", "着色器与缓存", "flame", "" },
                { "ingame", "游戏内菜单", "list", "" },
                { "controls", "按键设置", "terminal", "" },
                { "settings", "内核选项", "gear", "启动器" },
                { "game", "启动参数", "gpu", "" },
                { "mods", "模组管理", "plus", "" },
                { "trainers", "内置修改器", "edit", "" },
                { "voice", "杂项", "volume", "" },
                { "logs", "日志与诊断", "terminal", "维护" },
                { "about", "关于", "info", "" }
            };

            int navY = Theme.Px(12);
            string section = null;
            for (int i = 0; i < nav.GetLength(0); i++)
            {
                if (!string.IsNullOrEmpty(nav[i, 3]) && nav[i, 3] != section)
                {
                    section = nav[i, 3];
                    var caption = Widgets.Label(section, Theme.Faint, Theme.Tiny, ContentAlignment.MiddleLeft);
                    caption.Bounds = new Rectangle(Theme.Px(24), navY, Theme.Px(_sideW) - Theme.Px(40), Theme.Px(18));
                    _sidebar.Controls.Add(caption);
                    navY += Theme.Px(24);
                }

                var item = new NavItem(nav[i, 0], nav[i, 1], nav[i, 2]);
                item.Bounds = new Rectangle(Theme.Px(10), navY, Theme.Px(_sideW) - Theme.Px(20), Theme.Px(38));
                item.Click += (s, e) => ShowPage(item.Key);
                _sidebar.Controls.Add(item);
                _navItems.Add(item);
                navY += Theme.Px(42);
            }

            _sidebar.AutoScrollMinSize = new Size(0, navY);
        }

        /// <summary>
        /// 侧边栏跟随宽度重排，并且只在内容真的放不下时才出滚动条。
        /// 条目宽度必须跟着 ClientSize 走，否则一旦出了竖滚动条，
        /// 客户区变窄，条目就会溢出，再连带出一条横向滚动条。
        /// </summary>
        private void LayoutNav()
        {
            if (_sidebar == null) return;
            int cw = _sidebar.ClientSize.Width;
            if (cw <= 0) return;

            int contentH = 0;
            foreach (Control c in _sidebar.Controls)
            {
                bool isCaption = !(c is NavItem);
                int pad = isCaption ? Theme.Px(40) : Theme.Px(20);
                c.Left = isCaption ? Theme.Px(24) : Theme.Px(10);
                c.Width = Math.Max(Theme.Px(40), cw - pad);
                if (c.Bottom > contentH) contentH = c.Bottom;
            }
            contentH += Theme.Px(12);

            bool need = contentH > _sidebar.ClientSize.Height;
            if (_sidebar.AutoScroll != need) _sidebar.AutoScroll = need;
            _sidebar.AutoScrollMinSize = new Size(0, need ? contentH : 0);
            if (need)
            {
                // 只留竖向滚动，横向一律关掉。
                _sidebar.HorizontalScroll.Enabled = false;
                _sidebar.HorizontalScroll.Visible = false;
            }
        }

        /// <summary>Positions the whole shell from the current client size; safe to call on resize.</summary>
        /// <summary>给控件开双缓冲。DoubleBuffered 是 protected，只能反射设。</summary>
        private static void EnableDoubleBuffer(Control c)
        {
            if (c == null) return;
            try
            {
                typeof(Control).GetProperty("DoubleBuffered",
                    BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(c, true, null);
            }
            catch { /* 反射失败不影响功能 */ }
        }

        /// <summary>
        /// 壳层面板铺满整个客户区，窗口的 WM_NCHITTEST 收不到边缘命中。
        /// 这里在面板上自己判：靠近窗口哪条边就发对应的 NCLBUTTONDOWN，交给系统去缩放。
        /// </summary>
        private void WireEdgeResize(Panel shell)
        {
            if (shell == null) return;
            shell.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (WindowState != FormWindowState.Normal) return;

                Point p = shell.PointToScreen(e.Location);
                Point c = PointToClient(p);
                int grip = Theme.Px(6);
                int corner = Theme.Px(12);
                int w = ClientSize.Width, h = ClientSize.Height;

                bool left = c.X <= grip;
                bool right = c.X >= w - grip;
                bool top = c.Y <= grip;
                bool bottom = c.Y >= h - grip;
                bool nearCorner = c.X <= corner || c.X >= w - corner;

                int hit = 0;
                if (left && top) hit = HTTOPLEFT;
                else if (right && top) hit = HTTOPRIGHT;
                else if (left && bottom) hit = HTBOTTOMLEFT;
                else if (right && bottom) hit = HTBOTTOMRIGHT;
                else if (left) hit = HTLEFT;
                else if (right) hit = HTRIGHT;
                else if (top && nearCorner) hit = HTTOP;
                else if (bottom) hit = HTBOTTOM;

                if (hit == 0) return;
                Native.ReleaseCapture();
                Native.SendMessage(Handle, Native.WM_NCLBUTTONDOWN, (IntPtr)hit, IntPtr.Zero);
            };
        }

        private void LayoutShell()
        {
            if (_top == null) return;

            int w = ClientSize.Width;
            int h = ClientSize.Height;
            int top = Theme.Px(TopH);
            int side = Theme.Px(_sideW);
            int dock = Theme.Px(DockH);

            _top.Bounds = new Rectangle(0, 0, w, top);
            _sidebar.Bounds = new Rectangle(0, top, side, h - top - dock);
            LayoutNav();
            if (_splitter != null)
                _splitter.Bounds = new Rectangle(side, top, Theme.Px(SplitW), h - top - dock);
            _stage.Bounds = new Rectangle(side + Theme.Px(SplitW), top, w - side - Theme.Px(SplitW), h - top - dock);
            _dock.Bounds = new Rectangle(0, h - dock, w, dock);

            // 顶栏只留标题 + 窗口按钮。显卡条和渠道切换器都删掉了：显卡信息「关于」页有，
            // 渠道切换「内核管理」页有，放顶栏只是占地方。
            int winLeft = w - Theme.Px(138);
            int leftX = Theme.Px(30);
            int leftW = winLeft - leftX - Theme.Px(18);
            if (leftW < Theme.Px(80)) leftW = Theme.Px(80);

            // 标题在 48px 顶栏里垂直居中，左边只留它一个；构建信息挪到右边靠窗口按钮，
            // 左边这一块就不会挤成一坨。
            _titleLabel.AutoSize = false;
            _titleLabel.AutoEllipsis = true;
            _titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            _titleLabel.Bounds = new Rectangle(leftX, Theme.Px(13), leftW, Theme.Px(22));

            // 构建信息从顶栏撤掉（内核管理 / 关于页里都有），左边只留标题，不再挤成一坨。
            _buildLabel.Visible = false;

            if (_gpuChip != null) _gpuChip.Visible = false;
            if (_channelSeg != null) _channelSeg.Visible = false;
            _minimize.Bounds = new Rectangle(w - Theme.Px(138), 0, Theme.Px(46), top);
            _maximize.Bounds = new Rectangle(w - Theme.Px(92), 0, Theme.Px(46), top);
            _close.Bounds = new Rectangle(w - Theme.Px(46), 0, Theme.Px(46), top);

            int statusWidth = w - Theme.Px(212) - Theme.Px(20) - Theme.Px(86);
            _statusLabel.Bounds = new Rectangle(Theme.Px(20), Theme.Px(9), statusWidth, Theme.Px(22));
            _progressLabel.Bounds = new Rectangle(Theme.Px(20), Theme.Px(31), statusWidth, Theme.Px(18));
            _cancelButton.Bounds = new Rectangle(w - Theme.Px(212) - Theme.Px(80), Theme.Px(18), Theme.Px(70), Theme.Px(30));
            _playButton.Bounds = new Rectangle(w - Theme.Px(212), Theme.Px(14), Theme.Px(180), Theme.Px(38));
            // The progress line lives under the buttons so it can never cover them.
            _progress.Bounds = new Rectangle(Theme.Px(20), dock - Theme.Px(13), w - Theme.Px(40), Theme.Px(6));

            foreach (Panel page in _pages)
            {
                page.Bounds = new Rectangle(0, 0, _stage.Width, _stage.Height);
            }

            // Cards measure their children before the stack assigns bounds, so publish the width up front.
            Theme.CardWidth = _stage.Width - Theme.Px(18) * 2 - SystemInformation.VerticalScrollBarWidth;
        }

        private void BuildPages()
        {
            Play = new PlayPage(this);
            Options = new SettingsPage(this);
            Game = new GameOptionsPage(this);
            ProfilePage = new ProfilesPage(this);
            Cores = new CoresPage(this);
            Update = new UpdatePage(this);
            Logs = new LogsPage(this);
            About = new AboutPage(this);
            Cache = new CachePage(this);
            InGame = new InGamePage(this);
            Bindings = new ControlsPage(this);
            Mods = new ModsPage(this);
            Voice = new VoicePage(this);
            Trainers = new TrainersPage(this);
            Upscale = new UpscalePage(this);
            Guide = new GuidePage(this);

            foreach (PageBase page in AllPages())
            {
                page.Root.Visible = false;
                _stage.Controls.Add(page.Root);
                _pages.Add(page.Root);
            }

            LayoutShell();

            // Pages are built lazily, on their first ShowPage. Building all 14 up front cost ~600 ms
            // before the first frame, and every page the user never opened was wasted work. Each
            // page's Refresh() already guards on its controls being null, so RefreshAll() below just
            // skips whatever has not been built yet.
        }

        /// <summary>Every page in navigation order, used for building, routing and the self tests.</summary>
        internal IEnumerable<PageBase> AllPages()
        {
            yield return Guide;
            yield return Cache;
            yield return InGame;
            yield return Bindings;
            yield return ProfilePage;
            yield return Cores;
            yield return Options;
            yield return Game;
            yield return Mods;
            yield return Voice;
            yield return Trainers;
            yield return Upscale;
            yield return Update;
            yield return Logs;
            yield return About;
        }

        internal PageBase PageByKey(string key)
        {
            switch (key)
            {
                case "guide": return Guide;
                case "cache": return Cache;
                case "ingame": return InGame;
                case "controls": return Bindings;
                case "profiles": return ProfilePage;
                case "cores": return Cores;
                case "settings": return Options;
                case "game": return Game;
                case "mods": return Mods;
                case "voice": return Voice;
                case "trainers": return Trainers;
                case "upscale": return Upscale;
                case "update": return Update;
                case "logs": return Logs;
                case "about": return About;
                default: return null;
            }
        }

        internal static readonly string[] PageKeys =
        {
            "guide", "cache", "ingame", "controls", "profiles", "cores", "settings", "game",
            "mods", "voice", "trainers", "upscale", "update", "logs", "about"
        };

        private void RebuildCurrent()
        {
            PageBase page = PageByKey(_currentPage);
            if (page == null) return;
            page.Rebuild();
            page.Refresh();
        }

        internal void ShowPage(string key)
        {
            _currentPage = key;
            foreach (NavItem item in _navItems) item.Active = item.Key == key;

            foreach (PageBase page in AllPages()) page.Root.Visible = false;

            PageBase target = PageByKey(key);
            if (target == null) return;
            target.Root.Visible = true;

            if (!UiTiming.On)
            {
                target.EnsureLayout();
                target.OnShown();
                return;
            }

            // 切标签卡顿只会出在两处：首次进入要整页构建（EnsureLayout），每次进入都要重新读盘
            // （OnShown → Refresh）。分开计时才知道该优化哪一个。
            var sw = Stopwatch.StartNew();
            target.EnsureLayout();
            double layoutMs = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            target.OnShown();
            double shownMs = sw.Elapsed.TotalMilliseconds;
            UiTiming.Add("切页 " + key + "  布局/构建", layoutMs);
            UiTiming.Add("切页 " + key + "  刷新读盘", shownMs);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Theme.SetupGraphics(e.Graphics);
            using (var pen = new Pen(Theme.WindowBorder, 1f))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_SIZE = 0x0005;
            const int SIZE_MINIMIZED = 1;
            const int WM_NCHITTEST = 0x0084;
            const int WM_GETMINMAXINFO = 0x0024;

            // 无边框窗口要自己告诉系统「鼠标在边缘」才能拖拽缩放。
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if (WindowState == FormWindowState.Normal && m.Result.ToInt32() == HTCLIENT)
                {
                    Point p = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, (m.LParam.ToInt32() >> 16) & 0xFFFF));
                    int grip = Theme.Px(7);
                    int corner = Theme.Px(14);
                    bool left = p.X <= grip;
                    bool right = p.X >= ClientSize.Width - grip;
                    bool topEdge = p.Y <= grip;
                    bool bottom = p.Y >= ClientSize.Height - grip;
                    bool nearCorner = p.X <= corner || p.X >= ClientSize.Width - corner;

                    if (left && topEdge) m.Result = (IntPtr)HTTOPLEFT;
                    else if (right && topEdge) m.Result = (IntPtr)HTTOPRIGHT;
                    else if (left && bottom) m.Result = (IntPtr)HTBOTTOMLEFT;
                    else if (right && bottom) m.Result = (IntPtr)HTBOTTOMRIGHT;
                    else if (left) m.Result = (IntPtr)HTLEFT;
                    else if (right) m.Result = (IntPtr)HTRIGHT;
                    else if (topEdge && nearCorner) m.Result = (IntPtr)HTTOP;
                    else if (bottom) m.Result = (IntPtr)HTBOTTOM;
                }
                return;
            }

            // 无边框窗口最大化时默认会盖住任务栏，这里把它夹回工作区。
            if (m.Msg == WM_GETMINMAXINFO)
            {
                base.WndProc(ref m);
                var info = (MINMAXINFO)Marshal.PtrToStructure(m.LParam, typeof(MINMAXINFO));
                Screen scr = Screen.FromHandle(Handle);
                if (scr != null)
                {
                    Rectangle work = scr.WorkingArea;
                    Rectangle bounds = scr.Bounds;
                    info.MaxPosition = new Point(work.Left - bounds.Left, work.Top - bounds.Top);
                    info.MaxSize = new Size(work.Width, work.Height);
                    Marshal.StructureToPtr(info, m.LParam, true);
                }
                return;
            }

            const int WM_SYSCOMMAND = 0x0112;
            const int SC_MINIMIZE = 0xF020;

            // 系统菜单 / 快捷键触发的最小化也走动画，跟右上角按钮保持一致。
            if (m.Msg == WM_SYSCOMMAND && (m.WParam.ToInt32() & 0xFFF0) == SC_MINIMIZE)
            {
                MinimizeAnimated();
                m.Result = IntPtr.Zero;
                return;
            }

            base.WndProc(ref m);

            if (m.Msg != WM_SIZE) return;

            bool iconic = m.WParam.ToInt32() == SIZE_MINIMIZED;
            if (iconic)
            {
                _wasIconic = true;
                return;
            }
            if (!_wasIconic) return;

            // Coming back from the taskbar: Windows presents the restored surface before the message
            // loop gets a chance to paint, so the user sees one empty frame. Painting the whole window
            // synchronously here closes that gap — the first frame the user sees is already complete.
            _wasIconic = false;
            // 还原时不调 AnimateWindow：窗口已经可见，再叠一层动画窗口会留下一个残影。
            Invalidate(true);
            Update();
        }

        private const int HTCLIENT = 1;

        // ---- 最小化 / 还原动画
        private const int AW_HIDE = 0x00010000;
        private const int AW_ACTIVATE = 0x00020000;
        private const int AW_SLIDE = 0x00040000;
        private const int AW_BLEND = 0x00080000;
        private const int AW_MINIMIZE = 0x00020000;

        [DllImport("user32.dll")]
        private static extern bool AnimateWindow(IntPtr hWnd, int dwTime, int dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr SetCursor(IntPtr hCursor);

        /// <summary>
        /// FormBorderStyle.None 会把 WS_MINIMIZEBOX / WS_MAXIMIZEBOX 从窗口样式里拿掉，
        /// 光设 MinimizeBox / MaximizeBox 属性没用——那只是属性，窗口样式没变。
        /// 任务栏「再点一次最小化」靠的就是 WS_MINIMIZEBOX，所以这里把它加回窗口样式。
        /// </summary>
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                const int WS_MAXIMIZEBOX = 0x00010000;
                const int WS_MINIMIZEBOX = 0x00020000;
                cp.Style |= WS_MAXIMIZEBOX | WS_MINIMIZEBOX;
                return cp;
            }
        }

        /// <summary>
        /// 无边框窗口直接改 WindowState 的话，系统不会给缩小动画，看着像窗口直接没了。
        /// 这里自己调 AnimateWindow 补上。
        /// </summary>
        private void MinimizeAnimated()
        {
            if (WindowState == FormWindowState.Minimized) return;
            try
            {
                AnimateWindow(Handle, 200, AW_MINIMIZE | AW_HIDE);
            }
            catch (Exception) { }
            WindowState = FormWindowState.Minimized;
        }

        private void RestoreAnimated()
        {
            if (WindowState != FormWindowState.Minimized) return;
            WindowState = _restoreBounds.IsEmpty ? FormWindowState.Normal : FormWindowState.Normal;
            try
            {
                AnimateWindow(Handle, 200, AW_ACTIVATE | AW_HIDE);
            }
            catch (Exception) { }
        }
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public Point MaxPosition;
            public Size MaxSize;
            public Point MinTrackSize;
            public Point MaxTrackSize;
        }

        /// <summary>最大化 / 还原。还原时回到最大化之前的尺寸和位置。</summary>
        private void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
                if (_restoreBounds.Width > 0) Bounds = _restoreBounds;
            }
            else
            {
                _restoreBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                WindowState = FormWindowState.Maximized;
            }
            _lastClientSize = ClientSize;
            LayoutShell();
            if (!Busy) RebuildCurrent();
            Invalidate(true);
        }

        private Rectangle _restoreBounds;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int preference = Native.DWMWCP_ROUND;
                Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
            }
            catch (Exception)
            {
                // rounded corners are only available on Windows 11; the square frame is fine elsewhere
            }
        }

        // ------------------------------------------------------------------ shared helpers

        internal void SetStatus(string text)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => SetStatus(text)));
                return;
            }
            _statusLabel.Text = Loc.T(text ?? string.Empty);
        }

        internal void SetBusy(bool busy, string text = null)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => SetBusy(busy, text)));
                return;
            }
            Busy = busy;
            _progress.Visible = busy;
            _cancelButton.Visible = busy;
            _cancelButton.Enabled = busy;
            _playButton.Enabled = !busy;
            if (text != null) _statusLabel.Text = Loc.T(text);
            if (!busy)
            {
                // The job that owned the dock is over: drop its token so a later click on 取消 can
                // never cancel a finished job, and clear the counters so nothing stays on screen.
                _progressLabel.Visible = false;
                _progressLabel.Text = string.Empty;
                _progress.Value = 0;
                Cts = null;
            }
            else if (!_progressLabel.Visible)
            {
                _progressLabel.Text = "0%";
                _progressLabel.Visible = true;
            }
        }

        /// <summary>
        /// 结束一次 BeginRun 开始的任务。放在 finally 里调用，任务成功、失败、取消都一定会把底栏
        /// 恢复成可点击状态——旧版本里几个入口只在 finally 里清了进度条文字，占用标志一直留着，
        /// 于是「取消」按钮不消失、「启动游戏」一直是灰的、后面带进度条的功能全部被 Busy 挡住。
        /// </summary>
        internal void EndRun()
        {
            SetBusy(false);
        }

        /// <summary>
        /// 取消按钮：真的去取消当前任务；任务已经取消过（或根本没有可取消的任务）时直接解除占用，
        /// 所以再点一次一定能从卡死的底栏里出来。
        /// </summary>
        internal void CancelRun()
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(CancelRun));
                return;
            }
            if (!Busy) return;

            if (Cts == null)
            {
                SetBusy(false);
                SetStatus("已解除占用。");
                return;
            }

            if (Cts.IsCancellationRequested)
            {
                // Second click: the job did not come back. Release the dock anyway so the launcher
                // stays usable; the job itself keeps finishing in the background.
                AppendLog("取消：任务没有在预期时间内返回，已强制解除底栏占用。");
                SetBusy(false);
                SetStatus("已强制解除占用（后台任务可能仍在收尾）。");
                return;
            }

            try { Cts.Cancel(); }
            catch (Exception) { /* an already disposed source is nothing to report */ }

            _cancelButton.Enabled = false;
            SetStatus("正在取消…（下载立刻停；解压 / 安装会在当前文件完成后停下，再点一次可强制解除占用）");
        }

        /// <summary>
        /// Reports a fraction plus optional counters. The dock shows the percentage and how much is
        /// done / left, so a long job never looks like it has stalled.
        /// </summary>
        internal void ReportProgress(double fraction, string text = null, long done = -1, long total = -1)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => ReportProgress(fraction, text, done, total)));
                return;
            }
            // A late callback from a job that already finished must not bring the dock back.
            if (!Busy) return;
            _progress.Value = fraction;
            if (text != null) _statusLabel.Text = Loc.T(text);

            string percent = (Math.Max(0, Math.Min(1, fraction)) * 100).ToString("0") + "%";
            string counts = string.Empty;
            if (done >= 0 && total > 0)
            {
                counts = "　已完成 " + done.ToString("N0") + " / 共 " + total.ToString("N0") +
                         "　还差 " + Math.Max(0, total - done).ToString("N0");
            }
            else if (done >= 0)
            {
                counts = "　已完成 " + done.ToString("N0");
            }

            _progressLabel.Text = percent + counts;
            _progressLabel.Visible = true;
        }

        /// <summary>Shows 0% with an explanation; the caller reports real progress as soon as it is known.</summary>
        internal void ReportIndeterminate(string text)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => ReportIndeterminate(text)));
                return;
            }
            if (!Busy) return;
            _progress.Value = 0;
            _progressLabel.Text = "0%（总量未知，运行时开始后会按实际进度更新）";
            _progressLabel.Visible = true;
            if (text != null) _statusLabel.Text = Loc.T(text);
        }

        internal void AppendLog(string line)
        {
            if (line == null) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => AppendLog(line)));
                return;
            }
            Logs?.Append(line);
        }

        /// <summary>切换界面语言：重建已经建过的页面，再把整棵控件树翻一遍。不用重启。</summary>
        internal void ApplyLanguage()
        {
            Loc.Init(Prefs.Get(Loc.PrefKey));
            foreach (PageBase page in AllPages())
            {
                if (!page.IsBuilt) continue;
                try { page.Rebuild(); }
                catch (Exception) { }
            }
            Loc.Apply(this);
            Invalidate(true);
        }

        /// <summary>Trims the vendor prefix so the top bar keeps room for the build label.</summary>
        private static string ShortGpuName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "显卡";
            string text = name.Trim();
            string[] prefixes = { "AMD Radeon ", "NVIDIA GeForce ", "NVIDIA ", "Intel(R) ", "Intel " };
            foreach (string prefix in prefixes)
            {
                if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    text = text.Substring(prefix.Length);
                    break;
                }
            }
            return text.Trim();
        }

        internal void SaveSettings()
        {
            try
            {
                Settings.Save(Paths.LauncherIni);
            }
            catch (Exception ex)
            {
                SetStatus("保存设置失败：" + ex.Message);
            }
        }

        internal void RefreshAll()
        {
            Build = InstalledBuild.Read(Paths.ChannelMarker);
            Channel channel = EffectiveChannel;

            _suppressChannelEvent = true;
            try
            {
                _channelSeg.SelectedIndex = (int)Settings.Channel;
            }
            finally
            {
                _suppressChannelEvent = false;
            }

            _buildLabel.Text = (Build.Known ? "已安装 " + Build.Describe() : "未安装 LARP 运行时") +
                               (Build.Known && Build.Channel != channel ? "  ⚠ 与当前渠道不一致" : string.Empty);

            if (PrimaryGpu != null)
            {
                GpuVendor vendor = PrimaryGpu.Vendor;
                Channel recommended = Gpu.RecommendedChannel(vendor);
                _gpuChip.Title = ShortGpuName(PrimaryGpu.Name);
                _gpuChip.Subtitle = PrimaryGpu.VramText + " 显存 · 推荐 " + Gpu.ChannelName(recommended);
                _gpuChip.Accent = Theme.VendorColor(vendor);

                var tip = new StringBuilder();
                tip.AppendLine("启动器正在使用的显卡");
                tip.AppendLine();
                tip.AppendLine("型号：" + PrimaryGpu.Name);
                tip.AppendLine("显存：" + PrimaryGpu.VramText);
                tip.AppendLine("厂商：" + (vendor == GpuVendor.Amd ? "AMD" : vendor == GpuVendor.Nvidia ? "NVIDIA" : "未识别"));
                if (PrimaryGpu.IsSoftware) tip.AppendLine("注意：这是软件渲染，不是真实显卡。");
                tip.AppendLine();
                tip.AppendLine("LARP 的超分与补帧分成 NVIDIA（DLSS）和 AMD（FSR）两个版本，");
                tip.AppendLine("互相不通用，所以启动器按这张卡推荐用「" + Gpu.ChannelName(recommended) + "」渠道。");
                tip.AppendLine("当前选的是「" + Gpu.ChannelName(channel) + "」" +
                              (Settings.Channel == Channel.Auto ? "（自动识别）。" : "（手动指定）。"));
                tip.AppendLine();
                tip.AppendLine("右边那排按钮可以手动改；改成和推荐不一样时，下载页会提示。");
                _gpuTip.SetToolTip(_gpuChip, tip.ToString().TrimEnd());
            }
            else
            {
                _gpuChip.Title = "显卡未识别";
                _gpuChip.Subtitle = "按 NVIDIA 稳定版处理";
                _gpuChip.Accent = Theme.Dim;
                _gpuTip.SetToolTip(_gpuChip,
                    "启动器没能读到显卡信息。\r\n\r\n" +
                    "这种情况下没法判断该用 DLSS 还是 FSR 版本，\r\n" +
                    "所以默认按 NVIDIA 稳定版处理，你可以用右边那排按钮手动改。");
            }
            _gpuChip.Invalidate();

            // Pages build lazily on their first ShowPage, so only refresh the ones already built.
            RefreshBuiltPages();
        }

        /// <summary>
        /// Refreshes every page that has already been built. Pages that were never opened are skipped:
        /// they build on their first ShowPage, and their Refresh() would only return early anyway.
        /// </summary>
        internal void RefreshBuiltPages()
        {
            foreach (PageBase page in AllPages())
            {
                if (!page.IsBuilt) continue;
                page.Refresh();
            }
        }

        private bool _gameRunningCache;
        private DateTime _gameRunningAt = DateTime.MinValue;

        internal bool IsGameRunning()
        {
            // Process.GetProcessesByName enumerates every process on the machine (~10-30 ms) and the
            // play page asks on every tab switch, so the answer is reused for a second. That is far
            // below what a "is the game running" indicator needs.
            if ((DateTime.UtcNow - _gameRunningAt).TotalSeconds < 1) return _gameRunningCache;

            try
            {
                _gameRunningCache = Process.GetProcessesByName("larp").Length > 0;
            }
            catch (Exception)
            {
                _gameRunningCache = false;
            }
            _gameRunningAt = DateTime.UtcNow;
            return _gameRunningCache;
        }

        internal void OpenFile(params string[] candidates)
        {
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrEmpty(candidate) || !File.Exists(candidate)) continue;
                try
                {
                    Process.Start(new ProcessStartInfo(candidate) { UseShellExecute = true });
                    return;
                }
                catch (Exception ex)
                {
                    SetStatus("打开失败：" + ex.Message);
                    return;
                }
            }
            SetStatus("文件不存在。");
        }

        internal void OpenFolder(string path)
        {
            try
            {
                Fs.EnsureDir(path);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                SetStatus("打开目录失败：" + ex.Message);
            }
        }

        internal void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                SetStatus("打开链接失败：" + ex.Message);
            }
        }

        /// <summary>Runs a larp.exe command, streaming stdout/stderr into the log page.</summary>
        internal async Task<RunResult> RunPlanAsync(LaunchPlan plan, CancellationToken token)
        {
            AppendLog("== " + plan.Title + " ==");
            AppendLog(plan.CommandLine);
            // Pinned settings.ini keys and the AMD-branch options.ini keys are written back before the
            // runtime starts, so in-game edits to those keys are overridden on the next launch.
            try { UpscalePins.Apply(Paths, Prefs, AppendLog); }
            catch (Exception ex) { AppendLog("应用启动器固定项失败：" + ex.Message); }
            try
            {
                return await Task.Run(() => LarpRunner.Run(plan, AppendLog, AppendLog, () => token.IsCancellationRequested));
            }
            catch (Exception ex)
            {
                AppendLog("运行失败：" + ex.Message);
                return new RunResult { ExitCode = -1, Cancelled = false, LogFile = plan.LogFile };
            }
        }

        internal CancellationToken BeginRun(string statusText)
        {
            // A previous run that never ended (old builds left the dock stuck) must not keep its
            // token alive: cancel it first so the new job owns the dock.
            if (Cts != null)
            {
                try { Cts.Cancel(); }
                catch (Exception) { /* nothing to report */ }
            }
            Cts = new CancellationTokenSource();
            SetBusy(true, statusText);
            return Cts.Token;
        }

        // ------------------------------------------------------------------ small shell controls

        private sealed class NavItem : Control
        {
            private readonly string _icon;
            private bool _hover;

            public NavItem(string key, string text, string icon)
            {
                Key = key;
                Text = text;
                _icon = icon;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                         ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            public string Key { get; }

            private bool _active;
            public bool Active
            {
                get => _active;
                set { _active = value; Invalidate(); }
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                _hover = true;
                Invalidate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hover = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Theme.SetupGraphics(g);
                var r = new Rectangle(0, 0, Width, Height);

                if (_active)
                {
                    Theme.FillRounded(g, r, Theme.Px(2), Theme.Rgb(0x14171f));
                    using (var brush = new SolidBrush(Theme.Accent))
                    {
                        g.FillRectangle(brush, 0, Theme.Px(8), Theme.Px(3), Height - Theme.Px(16));
                    }
                }
                else if (_hover)
                {
                    Theme.FillRounded(g, r, Theme.Px(2), Theme.PanelHover);
                }

                Color color = _active ? Theme.Accent : (_hover ? Theme.Ink : Theme.Dim);
                int icon = Theme.Px(18);
                Icons.Draw(g, _icon, new Rectangle(Theme.Px(16), Height / 2 - icon / 2, icon, icon), color, 1.8f);

                Font font = _active ? Theme.UiBold : Theme.Ui;
                var textRect = new Rectangle(Theme.Px(46), 0, Width - Theme.Px(52), Height);
                Size need = TextRenderer.MeasureText(Text, font, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                if (need.Width > textRect.Width)
                {
                    // 英文导航名比中文长得多，缩一点字号，别被截成「Graphics & Performa…」
                    float px = Math.Max(9f, 13f * textRect.Width / (float)need.Width);
                    Font small = Theme.Font(px, _active ? FontStyle.Bold : FontStyle.Regular);
                    Theme.DrawText(g, Text, small, _active ? Theme.Ink : color, textRect, ContentAlignment.MiddleLeft, false);
                }
                else
                {
                    Theme.DrawText(g, Text, font, _active ? Theme.Ink : color, textRect, ContentAlignment.MiddleLeft, true);
                }
            }
        }

        private sealed class WindowButton : Control
        {
            private readonly string _icon;
            private bool _hover;

            public WindowButton(string icon)
            {
                _icon = icon;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                         ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                _hover = true;
                Invalidate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hover = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Theme.SetupGraphics(g);
                if (_hover)
                {
                    using (var brush = new SolidBrush(_icon == "close" ? Theme.CloseHot : Theme.PanelHover))
                    {
                        g.FillRectangle(brush, 0, 0, Width, Height);
                    }
                }
                int icon = Theme.Px(14);
                Icons.Draw(g, _icon, new Rectangle(Width / 2 - icon / 2, Height / 2 - icon / 2, icon, icon),
                    _hover ? Color.White : Theme.Dim, 1.7f);
            }
        }
    }

    /// <summary>Thin amber progress bar. Always percentage based: no looping marquee animation.</summary>
    internal sealed class SlateProgress : Control
    {
        private double _value;

        public SlateProgress()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public double Value
        {
            get => _value;
            set
            {
                _value = Math.Max(0, Math.Min(1, value));
                Invalidate();
            }
        }

        /// <summary>
        /// Kept for source compatibility only. Indeterminate work now shows 0% (and the dock label says
        /// so) instead of a looping animation; callers are expected to report real progress afterwards.
        /// </summary>
        public bool Marquee
        {
            get => false;
            set
            {
                if (!value) return;
                _value = 0;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.SetupGraphics(g);
            var r = new Rectangle(0, 0, Width, Height);
            Theme.FillRounded(g, r, Theme.Px(2), Theme.Rgb(0x1b1f29));

            int w = (int)(Width * _value);
            if (w > 0) Theme.FillRounded(g, new Rectangle(0, 0, w, Height), Theme.Px(2), _value >= 1 ? Theme.Good : Theme.Accent);
        }
    }
}
