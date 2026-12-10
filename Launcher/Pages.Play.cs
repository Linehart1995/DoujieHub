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
    /// <summary>Shared plumbing for the stage pages: an auto-scrolling host plus an explicit stack.</summary>
    internal abstract class PageBase
    {
        protected readonly MainWindow Win;
        private bool _built;
        private int _builtWidth;
        private System.Windows.Forms.Timer _relayoutTimer;
        private readonly List<string> _watch = new List<string>();
        private long _lastSignature = long.MinValue;

        protected PageBase(MainWindow win)
        {
            Win = win;
            Root = new Panel
            {
                BackColor = Theme.Stage,
                AutoScroll = true,
                Padding = new Padding(0)
            };
            Widgets.ApplyDarkScrollbars(Root);
            // 自定义缓动滚轮反复出问题（回滚、抖动），这里退回 WinForms 原生滚轮：
            // 原生方案不接管 MouseWheel，位置由系统自己管，不会被我们的定时器顶回去。
            // HookSmoothScroll();
        }

        private System.Windows.Forms.Timer _scrollTimer;
        private double _scrollTarget;
        private double _scrollCurrent;
        private bool _scrollAnimating;

        /// <summary>
        /// WinForms 默认滚轮一次跳一整行，而且每跳一步都要把整棵子树重排一遍，卡顿就来自这里。
        /// 这里接管滚轮：只累加目标值，然后用一个 60Hz 的定时器做缓动逼近，
        /// 每一帧只移动几个像素，观感是连续滑动而不是一格一格地蹦。
        /// </summary>
        private void HookSmoothScroll()
        {
            Root.MouseWheel += (s, e) =>
            {
                var he = e as HandledMouseEventArgs;
                if (he != null) he.Handled = true;
                if (!Root.Visible) return;

                // 鼠标停在某个带滚动条的列表上时，这一下滚轮归列表，整页不许跟着滚。
                if (CheckList.MouseOverAny(Root)) return;

                int max = Math.Max(0, Root.VerticalScroll.Maximum - Root.ClientSize.Height);
                if (max <= 0) return;

                if (!_scrollAnimating)
                {
                    _scrollCurrent = -Root.AutoScrollPosition.Y;
                    _scrollTarget = _scrollCurrent;
                }

                int step = Math.Max(Theme.Px(40), SystemInformation.MouseWheelScrollLines * Theme.Px(16));
                _scrollTarget += e.Delta > 0 ? -step : step;
                if (_scrollTarget < 0) _scrollTarget = 0;
                if (_scrollTarget > max) _scrollTarget = max;

                if (_scrollTimer == null)
                {
                    _scrollTimer = new System.Windows.Forms.Timer { Interval = 16 };
                    _scrollTimer.Tick += (s2, e2) =>
                    {
                        // 页面被切走或内容变短了就立刻收手，别把位置写到一个已经不对的范围里。
                        // 注意不能拿 AutoScroll 当条件：它一被关掉滚动偏移就没了，
                        // 那正是「滚到一半跳回顶部」的样子。
                        if (!Root.Visible) { StopScroll(); return; }

                        int max = Math.Max(0, Root.VerticalScroll.Maximum - Root.ClientSize.Height);
                        if (_scrollTarget > max) _scrollTarget = max;
                        if (_scrollCurrent > max) _scrollCurrent = max;

                        double diff = _scrollTarget - _scrollCurrent;
                        if (Math.Abs(diff) < 0.6)
                        {
                            _scrollCurrent = _scrollTarget;
                            ApplyScroll((int)Math.Round(_scrollCurrent));
                            StopScroll();
                            return;
                        }

                        _scrollCurrent += diff * 0.28;
                        _scrollAnimating = true;
                        ApplyScroll((int)Math.Round(_scrollCurrent));
                    };
                }
                _scrollTimer.Stop();
                _scrollTimer.Start();
            };
        }

        /// <summary>
        /// 写滚动位置。这里绝对不能挂起布局：AutoScrollPosition 要靠一次布局才真正生效，
        /// 布局被 SuspendLayout 压住之后，下一次布局会按旧位置重算，滚到哪都会被顶回去 —— 就是「回滚」。
        /// </summary>
        private void ApplyScroll(int y)
        {
            if (y < 0) y = 0;
            if (y == -Root.AutoScrollPosition.Y) return;
            // 只写位置，不要再 Invalidate(true)：AutoScrollPosition 本身已经把内容滚过去了，
            // 再整棵子树强制重绘一次，每帧都全屏重画，看起来就是「抖」。
            Root.AutoScrollPosition = new Point(0, y);
        }

        private void StopScroll()
        {
            _scrollAnimating = false;
            if (_scrollTimer != null) _scrollTimer.Stop();
        }

        public Panel Root { get; }

        protected Stack Stack { get; private set; }

        /// <summary>False until the page has been shown for the first time.</summary>
        public bool IsBuilt => _built;

        public void Build()
        {
            if (_built) return;
            _built = true;
            Stack = new Stack(Root);
            BuildContent();
            SyncScrollRange();
            Loc.Apply(Root);
            // Track the outer width, not ClientSize.Width: once the scroll range is set the vertical
            // scrollbar appears and ClientSize.Width drops by the scrollbar width, which made every
            // page look "resized" on its first ShowPage and triggered a full rebuild while visible
            // (measured at 300 ms on the in-game page, ~10x the cost of building it hidden).
            _builtWidth = Root.Width;
        }

        protected abstract void BuildContent();

        public virtual void Refresh()
        {
        }

        /// <summary>
        /// 页面依赖的目录 / 文件。切页时只看它们的修改时间有没有变，没变就不重读磁盘。
        /// 之前每次进页面都无条件 Refresh()，把 trainers.ini、scripts、profiles 全重读一遍，
        /// 这就是「每个标签切换加载半天」的来源。
        /// </summary>
        protected void Watch(string path)
        {
            if (!string.IsNullOrEmpty(path) && !_watch.Contains(path)) _watch.Add(path);
        }

        private long StaleSignature()
        {
            long h = 17;
            foreach (string p in _watch)
            {
                try
                {
                    if (Directory.Exists(p)) h = h * 31 + Directory.GetLastWriteTimeUtc(p).Ticks;
                    else if (File.Exists(p)) h = h * 31 + File.GetLastWriteTimeUtc(p).Ticks;
                    else h = h * 31 + 1;
                }
                catch (Exception) { h = h * 31 + 2; }
            }
            return h;
        }

        /// <summary>Called every time the page becomes visible; pages with fully dynamic content rebuild.</summary>
        public virtual void OnShown()
        {
            // 没有任何监听项的页面保持原来的行为（每次都刷）；有监听项的只在依赖变了时才刷。
            if (_watch.Count == 0) { Refresh(); Loc.Apply(Root); return; }
            long sig = StaleSignature();
            if (sig == _lastSignature && _built) return;
            _lastSignature = sig;
            Refresh();
            Loc.Apply(Root);
        }

        /// <summary>强制下次显示时刷新（写操作之后调用）。</summary>
        protected void Invalidate() => _lastSignature = long.MinValue;

        public virtual void Rebuild()
        {
            if (!_built)
            {
                Build();
                Refresh();
                return;
            }
            int keepY = -Root.AutoScrollPosition.Y;
            Root.Controls.Clear();
            Root.AutoScrollPosition = Point.Empty;
            Stack = new Stack(Root);
            BuildContent();
            SyncScrollRange();
            _builtWidth = Root.Width;
            // The controls a Refresh() fills in were just re-created, so the page has to fill them in
            // again; without this a rebuild leaves every dynamic label empty (and the toggles off).
            Refresh();
            Loc.Apply(Root);

            // 重建会把滚动位置清零。还原回去，否则滚到一半只要触发一次重建（切页、文件变动、
            // 宽度变化后的防抖重建）页面就跳回顶部——这就是「滚动会回滚」。
            if (keepY > 0)
            {
                try
                {
                    int max = Math.Max(0, Root.VerticalScroll.Maximum - Root.ClientSize.Height);
                    if (keepY > max) keepY = max;
                    Root.AutoScrollPosition = new Point(0, keepY);
                }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// Pins the scrollable area to the stacked content. WinForms derives the range from the child
        /// bounds it last laid out, which can keep a stale, taller range after a card shrank; setting
        /// the minimum size explicitly makes the range follow the content again.
        /// </summary>
        protected void SyncScrollRange()        {
            if (Stack == null || Root == null) return;

            // 改 AutoScroll / AutoScrollMinSize 会把滚动位置直接清零，
            // 所以必须先记下当前位置，改完再还原——否则滚到一半只要同步一次范围就跳回顶部。
            int keepY = 0;
            try { keepY = -Root.AutoScrollPosition.Y; } catch (Exception) { }

            // Child bounds are relative to the visible client area, so a scrolled host reports them
            // shifted by the scroll offset; add it back to get the real content bottom.
            int offset = Root.DisplayRectangle.Y;
            int bottom = Stack.Y;
            foreach (Control child in Root.Controls) bottom = Math.Max(bottom, child.Bottom - offset);

            // 内容放得下就一律不出滚动条。留 2px 容差，避免因为取整差几个像素
            // 就凭空多出一条竖滚动条（横向同理，一律关掉）。
            int clientH = Root.ClientSize.Height;
            bool need = bottom > clientH + 2;

            // 绝对不要把 AutoScroll 关掉：关掉会把滚动偏移直接丢掉，页面瞬间跳回顶部，
            // 而滚到一半正好赶上一次范围同步的话，看起来就是「回滚」。
            // 保持 AutoScroll 常开，用 AutoScrollMinSize 决定要不要出滚动条。
            if (!Root.AutoScroll) Root.AutoScroll = true;
            Root.AutoScrollMinSize = new Size(0, need ? Math.Max(0, bottom) : 0);
            if (need)
            {
                Root.HorizontalScroll.Enabled = false;
                Root.HorizontalScroll.Visible = false;
            }

            if (keepY > 0)
            {
                try
                {
                    int max = Math.Max(0, Root.VerticalScroll.Maximum - Root.ClientSize.Height);
                    if (keepY > max) keepY = max;
                    Root.AutoScrollPosition = new Point(0, keepY);
                }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// 窗口尺寸变化后的重排。这里必须防抖：最大化 / 还原时每帧宽度都在变，
        /// 同步 Rebuild 会让 CPU 瞬间拉满，而且重建中途控件树是空的，
        /// 窗口会露出一块空白甚至透出桌面壁纸。
        /// 所以先暂停布局，等尺寸稳定 160ms 再整页重建一次。
        /// </summary>
        public void EnsureLayout()
        {
            if (!_built)
            {
                Build();
                return;
            }
            if (Math.Abs(_builtWidth - Root.Width) <= 2) return;

            if (_relayoutTimer == null)
            {
                _relayoutTimer = new System.Windows.Forms.Timer { Interval = 160 };
                _relayoutTimer.Tick += (s, e) =>
                {
                    _relayoutTimer.Stop();
                    if (Root == null || Root.IsDisposed || !Root.IsHandleCreated) return;
                    Root.SuspendLayout();
                    try { Rebuild(); }
                    finally { Root.ResumeLayout(true); }
                    Root.Invalidate(true);
                };
            }
            _relayoutTimer.Stop();
            _relayoutTimer.Start();
        }

        protected void AddHeader(string title, string subtitle)
        {
            var titleLabel = Widgets.Label(title, Theme.Ink, Theme.Title, ContentAlignment.MiddleLeft);
            Stack.Add(titleLabel, Theme.Px(26));
            if (!string.IsNullOrEmpty(subtitle))
            {
                var note = Widgets.Note(subtitle, Stack.Width, Theme.Dim);
                Stack.Add(note, note.Height);
            }
            Stack.Space(2);
        }

        /// <summary>给已经不在侧边栏里的子页面用：顶部加一个回「内核管理」的按钮。</summary>
        protected void AddBackToCores()
        {
            var card = new SlateCard(null, null);
            var layout = new CardLayout(card);
            layout.StartButtons();
            var back = layout.Button("← 返回内核管理", ButtonKind.Ghost, null, 150, 30);
            layout.EndButtons(4);
            Stack.AddCard(card, layout.Y);
            back.Click += (s, e) => Win.ShowPage("cores");
        }
    }

    internal sealed class PlayPage : PageBase
    {

        public PlayPage(MainWindow win) : base(win)
        {
        }
        /// <summary>「游玩」页已经从侧边栏删掉：它只是把其它页的功能又罗列了一遍。
        /// 这个类留着只是因为 RunGame / RunTranslate 还被底栏和别的页调用，所以不再建任何界面。</summary>
        protected override void BuildContent()
        {
        }







        // ------------------------------------------------------------------ running

        public async void RunGame(bool warm)
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再启动游戏。");
                return;
            }

            GameDiag diag = GameDiag.Inspect(Win.Paths, Win.Settings.GameDir, Win.Prefs.GetBool("ignore_graphics_check"));
            if (!diag.CanLaunch)
            {
                string reason = diag.Exists && diag.HasTitleExe
                    ? "游戏目录校验没通过：\n" + diag.Headline + "\n\n" + diag.Detail +
                      "\n\n如果确定要试，可以在「使用引导」第 3 步里打开「忽略图形包校验」。"
                    : "请先在「使用引导」第 3 步里把游戏目录指向包含 " + AppPaths.TitleExeName + " 的文件夹。";
                SlateDialog.Info(this.Root, "先设置游戏目录", reason);
                return;
            }
            if (!diag.Ok && diag.Ignored)
            {
                Win.AppendLog("已忽略图形数据包校验启动：" + diag.Headline);
            }
            if (!File.Exists(Win.Paths.LarpExe))
            {
                SlateDialog.Info(this.Root, "缺少 LARP 运行时", "没有找到 " + Win.Paths.LarpExe + "，请到「画质与性能」页点「打开 LARP 更新页」导入或在线安装。");
                return;
            }
            if (Win.IsGameRunning())
            {
                if (SlateDialog.Confirm(this.Root, "游戏已在运行", "检测到 larp.exe 正在运行，仍然要再启动一次吗？", "继续", "取消") != DialogResult.Yes)
                    return;
            }

            LaunchPlan plan;
            try
            {
                plan = Planner.BuildPlay(Win.Paths, Win.Settings, Win.EffectiveChannel, Win.Settings.GameDir, warm);
                PlanTweaks.Apply(plan, Win.Paths, Win.Settings, Win.Prefs);
                PlanTweaks.ApplyArgs(plan, Win.Paths, Win.Prefs);
                try { MfgUnlocker.MenuKeyClashes = ControlsPage.MfgKeyClashes(Win, new CoreManager(Win.Paths).ActiveId); }
                catch (Exception) { MfgUnlocker.MenuKeyClashes = false; }
                CoreTweaks.Apply(plan, Win.Paths, Win.Settings, Win.Prefs, warm);
            }
            catch (Exception ex)
            {
                Win.SetStatus("无法生成启动命令：" + ex.Message);
                return;
            }

            CancellationToken token = Win.BeginRun(warm ? "正在预热着色器缓存…" : "正在启动游戏…");
            try
            {
                RunResult result = await Win.RunPlanAsync(plan, token);
                if (result.Cancelled)
                {
                    Win.SetStatus("已取消。");
                }
                else if (result.ExitCode == 0)
                {
                    Win.SetStatus(warm ? "预热完成，着色器缓存已写入。" : "游戏已退出。");
                }
                else
                {
                    string module = CrashInfo.FindFaultingModule("larp.exe", true);
                    string text = "退出码 " + result.ExitCode + (module == null ? string.Empty : "，崩溃模块 " + module);
                    Win.SetStatus(warm ? "预热结束：" + text : "游戏异常退出：" + text);
                    Win.AppendLog("退出码 " + result.ExitCode + (module == null ? string.Empty : "，崩溃模块 " + module));
                }
            }
            finally
            {
                Win.EndRun();
                Refresh();
            }
        }

        internal async void RunTranslate(bool validate, bool pipelines, bool list)
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再执行离线翻译。");
                return;
            }
            if (string.IsNullOrEmpty(Win.Settings.GameDir))
            {
                SlateDialog.Info(this.Root, "先设置游戏目录", "离线翻译需要游戏目录。");
                return;
            }
            if (!File.Exists(Win.Paths.LarpExe))
            {
                SlateDialog.Info(this.Root, "缺少 LARP 运行时", "没有找到 " + Win.Paths.LarpExe + "。");
                return;
            }

            LaunchPlan plan;
            try
            {
                plan = Planner.BuildTranslate(Win.Paths, Win.Settings.GameDir, validate, pipelines, list, Environment.ProcessorCount);
                PlanTweaks.Apply(plan, Win.Paths, Win.Settings, Win.Prefs);
            }
            catch (Exception ex)
            {
                Win.SetStatus("无法生成命令：" + ex.Message);
                return;
            }

            // --validate needs a DXIL validator. LARP looks at LARP_DXIL first and then the newest
            // Windows SDK; a machine without the SDK would fail with "cannot load dxil.dll", so point
            // it at whatever copy exists (Edge WebView2 ships one, and it loads fine).
            if (validate && !plan.Env.ContainsKey("LARP_DXIL"))
            {
                string dxil = FindDxilValidator();
                if (dxil == null)
                {
                    SlateDialog.Info(this.Root, "缺少 DXIL 验证器",
                        "翻译体检需要 dxil.dll（一般来自 Windows SDK）。这台机器上没找到，" +
                        "所以这一项用不了。「列出管线」不需要它。");
                    return;
                }
                plan.Env["LARP_DXIL"] = dxil;
            }

            CancellationToken token = Win.BeginRun("正在执行离线翻译…");
            try
            {
                RunResult result = await Win.RunPlanAsync(plan, token);
                Win.SetStatus(result.Cancelled ? "已取消。" : "离线翻译结束，退出码 " + result.ExitCode + "。");
            }
            finally
            {
                Win.EndRun();
            }
        }

        /// <summary>Locates a usable dxil.dll: the Windows SDK first, then the copy Edge WebView2 bundles.</summary>
        private static string FindDxilValidator()
        {
            try
            {
                string kits = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    "Windows Kits", "10", "bin");
                if (Directory.Exists(kits))
                {
                    string[] versions = Directory.GetDirectories(kits);
                    Array.Sort(versions, StringComparer.OrdinalIgnoreCase);
                    for (int i = versions.Length - 1; i >= 0; i--)
                    {
                        string candidate = Path.Combine(versions[i], "x64", "dxil.dll");
                        if (File.Exists(candidate)) return candidate;
                    }
                }
            }
            catch (Exception)
            {
                // fall through to the WebView2 copy
            }

            try
            {
                string webview = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                    "Microsoft-Edge-WebView", "dxil.dll");
                if (File.Exists(webview)) return webview;
            }
            catch (Exception)
            {
                // no validator at all
            }

            return null;
        }
    }

    /// <summary>Small additions the planner leaves out but the official launch scripts always set.</summary>
    internal static class PlanTweaks
    {
        public static void Apply(LaunchPlan plan, AppPaths paths, LauncherSettings settings = null, LauncherPrefs prefs = null)
        {
            if (plan == null) return;
            UpscalePins.ApplyEnv(plan, paths, prefs, settings);
            if (plan.Env.ContainsKey("LARP_DLSS_PATH")) return;
            try
            {
                string dlss = Path.Combine(paths.BinDir, "dlss");
                string fsr = Path.Combine(paths.BinDir, "fsr");
                if (Directory.Exists(dlss)) plan.Env["LARP_DLSS_PATH"] = dlss;
                if (Directory.Exists(fsr)) plan.Env["LARP_FSR_PATH"] = fsr;
            }
            catch (Exception)
            {
                // purely additive; ignore
            }
        }

        /// <summary>Argument tweaks that need the installed runtime, so they run after the environment part.</summary>
        public static void ApplyArgs(LaunchPlan plan, AppPaths paths, LauncherPrefs prefs)
        {
            if (plan == null || prefs == null) return;
            try
            {
                InsertOptions(plan, SplitArguments(prefs.Get("extra_args")));
            }
            catch (Exception)
            {
                // purely additive; ignore
            }
            UpscalePins.ApplyForkArgs(plan, paths, prefs);
        }

        /// <summary>
        /// Adds larp's own options to the plan. The planner ends the command with "--" followed by the
        /// title's arguments, and everything after that separator belongs to the game, so the options
        /// have to go in front of it.
        /// </summary>
        internal static void InsertOptions(LaunchPlan plan, IList<string> tokens)
        {
            if (plan == null || tokens == null || tokens.Count == 0) return;
            int separator = plan.Args.IndexOf("--");
            if (separator < 0)
            {
                foreach (string token in tokens) plan.Args.Add(token);
                return;
            }
            plan.Args.InsertRange(separator, tokens);
        }

        /// <summary>Splits a command-line string on whitespace, keeping "quoted groups" together.</summary>
        internal static List<string> SplitArguments(string text)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrEmpty(text)) return result;
            string current = null;
            bool inQuotes = false;
            foreach (char c in text)
            {
                if (c == '"')
                {
                    inQuotes = !inQuotes;
                    if (current == null) current = string.Empty;
                    continue;
                }
                if (!inQuotes && (c == ' ' || c == '\t' || c == '\r' || c == '\n'))
                {
                    if (!string.IsNullOrEmpty(current)) result.Add(current);
                    current = null;
                    continue;
                }
                current = current == null ? c.ToString() : current + c;
            }
            if (!string.IsNullOrEmpty(current)) result.Add(current);
            return result;
        }
    }
}
