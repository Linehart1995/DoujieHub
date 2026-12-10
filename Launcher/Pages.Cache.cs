using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>Shared cache numbers so other pages can show them without rescanning 90k files.</summary>
    internal static class CacheStats
    {
        public static string Summary;

        public static string Describe(string dir, long files, long bytes)
        {
            return dir + "　·　" + files.ToString("N0") + " 个文件　·　" + Fs.HumanBytes(bytes);
        }
    }

    /// <summary>
    /// 着色器与缓存：只做缓存管理 —— 看统计、清缓存、查驱动缓存、跑只读的离线体检。
    /// 这里故意没有「编译」按钮：着色器缓存只能由游戏进程自己写，
    /// 启动器这边要么得启动游戏，要么什么都做不了。
    /// 缓存目录按内核分开（各内核后端不同，混用会出问题），所以顶上要选内核。
    /// </summary>
    internal sealed class CachePage : CoreScopedPage
    {
        private Label _dirValue;
        private Label _totalValue;
        private Label _importantStatus;
        private Label _allStatus;
        private Label _lastRunValue;
        private Label _driverValue;
        private bool _scanning;

        public CachePage(MainWindow win) : base(win)
        {
        }

        protected override string PageTitle { get { return "着色器与缓存"; } }

        protected override string PageAbout
        {
            get
            {
                return "看缓存统计、清缓存、查显卡驱动缓存、跑只读的离线体检。\r\n" +
                       "着色器缓存只能在游戏首次启动时由游戏自己编译，启动器做不到不启动游戏就编译。";
            }
        }

        /// <summary>这个页面只有动作、没有可保存的设置，所以不显示保存条。</summary>
        protected override bool HasSettings { get { return false; } }

        // ---- 缓存目录跟着选中的内核走（原来写死成 larp-amd，换内核就全看错了）
        private string CacheRoot { get { return Win.Paths.CacheDirFor(CoreId); } }
        private string CacheDir { get { return Path.Combine(CacheRoot, "cache"); } }
        private string PipelinesDir { get { return Path.Combine(CacheDir, "pipelines"); } }
        private string ShadersDir { get { return Path.Combine(CacheDir, "shaders"); } }
        private string LogsDir { get { return Win.Paths.LogsDirFor(CoreId); } }
        private string WarmLog { get { return Path.Combine(LogsDir, "warm.log"); } }
        private string PlayLog { get { return Path.Combine(LogsDir, "play.log"); } }

        protected override void BuildCoreContent()
        {
            Watch(CacheRoot);
            Watch(LogsDir);

            bool larp = IsLarpFamily;

            // ---------------- overview
            var overview = new SlateCard("缓存概况", "memory");
            var layout = new CardLayout(overview);
            _dirValue = layout.Value("", Theme.Ink, Theme.Small, 22);
            _totalValue = layout.Value("", Theme.Subtext, Theme.Small, 22);
            layout.StartButtons();
            var refresh = layout.Button("刷新统计", ButtonKind.Secondary, "refresh", 118, 32);
            var openCache = layout.Button("打开缓存目录", ButtonKind.Ghost, "folder", 132, 32);
            var openLogs = layout.Button("打开日志目录", ButtonKind.Ghost, "terminal", 132, 32);
            layout.EndButtons();
            layout.Note("统计要遍历整个缓存目录（几万个小文件），所以点「刷新统计」后可能要等一两秒。", Theme.Faint);

            refresh.Click += (s, e) => ScanAsync();
            openCache.Click += (s, e) => Win.OpenFolder(CacheDir);
            openLogs.Click += (s, e) => Win.OpenFolder(LogsDir);
            Stack.AddCard(overview, layout.Y);

            // ---------------- 着色器怎么编译
            var explain = new SlateCard("着色器怎么编译", "info");
            layout = new CardLayout(explain);
            layout.Note("着色器缓存只能由游戏进程自己写入，没有离线编译的办法。" +
                        "要更新缓存：正常启动一次游戏，在落地画面等进度条走完（30-60 分钟），别中途关掉。", Theme.Subtext);
            layout.StartButtons();
            var openGuide = layout.Button("去使用引导启动游戏", ButtonKind.Secondary, "play", 186, 34);
            layout.EndButtons();
            openGuide.Click += (s, e) => Win.ShowPage("guide");
            Stack.AddCard(explain, layout.Y);

            // ---------------- 重要部分
            var important = new SlateCard("重要部分（游戏实际用到的管线）", "flame");
            layout = new CardLayout(important);
            _importantStatus = layout.Value("", Theme.Ink, Theme.Small, 22);
            layout.Note("这部分由游戏在运行中自动补齐：没编译完也能进游戏，游戏会在后台继续编译。", Theme.Faint);
            layout.StartButtons();
            var clearImportant = layout.Button("清除这部分缓存", ButtonKind.Ghost, "trash", 146, 34);
            var openImportant = layout.Button("打开文件夹", ButtonKind.Ghost, "folder", 118, 34);
            layout.EndButtons();

            clearImportant.Click += (s, e) => ClearCache(PipelinesDir, "重要部分（管线）缓存");
            openImportant.Click += (s, e) => Win.OpenFolder(PipelinesDir);
            Stack.AddCard(important, layout.Y);

            // ---------------- 全部
            var all = new SlateCard("全部（游戏里所有管线 + 着色器）", "layers");
            layout = new CardLayout(all);
            _allStatus = layout.Value("", Theme.Ink, Theme.Small, 22);
            layout.Note("整份缓存目录。删掉后下次启动游戏会从头重建（官方说 30-60 分钟），别在游戏运行中清。", Theme.Faint);
            layout.StartButtons();
            var clearAll = layout.Button("清除全部缓存", ButtonKind.Ghost, "trash", 138, 34);
            var openAll = layout.Button("打开文件夹", ButtonKind.Ghost, "folder", 118, 34);
            layout.EndButtons();

            clearAll.Click += (s, e) => ClearCache(CacheDir, "全部缓存");
            openAll.Click += (s, e) => Win.OpenFolder(CacheDir);
            Stack.AddCard(all, layout.Y);

            // ---------------- 上次运行（LARP 才有 warm.log / play.log 这套格式）
            var last = new SlateCard("上次运行的编译记录", "clock");
            layout = new CardLayout(last);
            _lastRunValue = layout.Value("", Theme.Subtext, Theme.Small, 22);
            if (larp)
                layout.Note("数字来自这个内核日志目录里的 warm.log / play.log：listed 是游戏里的管线总数，" +
                            "queued 是启动时排队要编译的，made 是最后做完的。queued 为 0 就说明缓存已经是热的。", Theme.Faint);
            else
                layout.Note("只有 LARP 系内核会写 warm.log / play.log 这种编译记录；其它内核请直接看上面的文件数和体积。", Theme.Faint);
            Stack.AddCard(last, layout.Y);

            // ---------------- 离线体检（LARP 专属工具，其它内核没有）
            if (larp)
            {
                var tools = new SlateCard("离线体检", "check");
                layout = new CardLayout(tools);
                layout.Note("这两个只读不写，用来确认缓存是否完整，不会改动游戏使用的缓存。", Theme.Faint);
                layout.StartButtons();
                var validate = layout.Button("翻译体检", ButtonKind.Ghost, "check", 110, 32);
                var list = layout.Button("列出管线", ButtonKind.Ghost, "list", 110, 32);
                layout.EndButtons();
                validate.Click += (s, e) => Win.Play.RunTranslate(true, false, false);
                list.Click += (s, e) => Win.Play.RunTranslate(false, false, true);
                Stack.AddCard(tools, layout.Y);
            }

            // ---------------- 显卡驱动缓存（跟内核无关）
            var driver = new SlateCard("显卡驱动缓存", "gpu");
            layout = new CardLayout(driver);
            _driverValue = layout.Value("", Theme.Subtext, Theme.Small, 22);
            layout.Note("驱动缓存和内核缓存是两回事：清掉驱动缓存后，游戏第一次启动会重新编译驱动层着色器。", Theme.Faint);
            layout.StartButtons();
            var openDx = layout.Button("打开 AMD DxCache", ButtonKind.Ghost, "folder", 168, 32);
            var openDxc = layout.Button("打开 AMD DxcCache", ButtonKind.Ghost, "folder", 176, 32);
            var openNv = layout.Button("打开 NVIDIA DXCache", ButtonKind.Ghost, "folder", 178, 32);
            layout.EndButtons();
            layout.StartButtons();
            var clearDx = layout.Button("清除 DxCache", ButtonKind.Danger, "trash", 138, 32);
            var clearDxc = layout.Button("清除 DxcCache", ButtonKind.Danger, "trash", 146, 32);
            layout.EndButtons();

            openDx.Click += (s, e) => Win.OpenFolder(Path.Combine(LocalAppData(), "AMD", "DxCache"));
            openDxc.Click += (s, e) => Win.OpenFolder(Path.Combine(LocalAppData(), "AMD", "DxcCache"));
            openNv.Click += (s, e) => Win.OpenFolder(Path.Combine(LocalAppData(), "NVIDIA", "DXCache"));
            clearDx.Click += (s, e) => ClearCache(Path.Combine(LocalAppData(), "AMD", "DxCache"), "AMD DxCache");
            clearDxc.Click += (s, e) => ClearCache(Path.Combine(LocalAppData(), "AMD", "DxcCache"), "AMD DxcCache");
            Stack.AddCard(driver, layout.Y);
        }

        private static string LocalAppData()
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }

        // ------------------------------------------------------------------ scanning

        public override void Refresh()
        {
            if (_dirValue == null) return;
            _dirValue.Text = "缓存目录：" + CacheDir;
            UpdateLogStatus();
            if (string.IsNullOrEmpty(CacheStats.Summary)) ScanAsync();
        }

        private async void ScanAsync()
        {
            if (_scanning) return;
            _scanning = true;
            if (_totalValue != null) _totalValue.Text = "正在统计…";
            try
            {
                string dir = CacheDir;
                string pipes = PipelinesDir;
                string shaders = ShadersDir;
                long files = 0, bytes = 0, pipelineFiles = 0, pipelineBytes = 0, shaderFiles = 0, shaderBytes = 0;

                await Task.Run(() =>
                {
                    files = Fs.CountFiles(dir);
                    bytes = Fs.DirectorySize(dir);
                    pipelineFiles = Fs.CountFiles(pipes);
                    pipelineBytes = Fs.DirectorySize(pipes);
                    shaderFiles = Fs.CountFiles(shaders);
                    shaderBytes = Fs.DirectorySize(shaders);
                });

                CacheStats.Summary = "缓存 " + files.ToString("N0") + " 个文件 / " + Fs.HumanBytes(bytes) +
                                     "　·　管线 " + pipelineFiles.ToString("N0") + " / " + Fs.HumanBytes(pipelineBytes) +
                                     "　·　着色器 " + shaderFiles.ToString("N0") + " / " + Fs.HumanBytes(shaderBytes);

                if (_totalValue != null) _totalValue.Text = CacheStats.Summary;
                if (_importantStatus != null)
                    _importantStatus.Text = "管线缓存：" + pipelineFiles.ToString("N0") + " 个文件，" + Fs.HumanBytes(pipelineBytes) +
                                            "　·　已绘制管线记录：" + CountLines(Path.Combine(pipes, "drawn-pipelines.txt")) + " 条";
                if (_allStatus != null)
                    _allStatus.Text = "全部缓存：" + files.ToString("N0") + " 个文件，" + Fs.HumanBytes(bytes);
                if (_driverValue != null) _driverValue.Text = DescribeDriverCaches();
            }
            catch (Exception ex)
            {
                if (_totalValue != null) _totalValue.Text = "统计失败：" + ex.Message;
            }
            finally
            {
                _scanning = false;
            }
        }

        private static string DescribeDriverCaches()
        {
            var parts = new List<string>();
            foreach (string name in new[] { "AMD\\DxCache", "AMD\\DxcCache", "NVIDIA\\DXCache" })
            {
                string dir = Path.Combine(LocalAppData(), name);
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    parts.Add(name.Replace("\\", " ") + "：" + Fs.CountFiles(dir).ToString("N0") + " 个 / " +
                              Fs.HumanBytes(Fs.DirectorySize(dir)));
                }
                catch (Exception)
                {
                    parts.Add(name.Replace("\\", " ") + "：无法读取");
                }
            }
            return parts.Count == 0 ? "没有找到驱动缓存目录。" : string.Join("　·　", parts);
        }

        private static long CountLines(string path)
        {
            try
            {
                if (!File.Exists(path)) return 0;
                long count = 0;
                using (var reader = new StreamReader(path))
                {
                    while (reader.ReadLine() != null) count++;
                }
                return count;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        // ------------------------------------------------------------------ log parsing

        private sealed class RunNumbers
        {
            public long Listed;
            public long Queued;
            public long Made;
            public string File;
            public DateTime Time;

            public bool Complete => Queued > 0 && Made >= Queued;
        }

        private static RunNumbers ReadNumbers(string path)
        {
            var numbers = new RunNumbers { File = path };
            try
            {
                if (!File.Exists(path)) return null;
                numbers.Time = File.GetLastWriteTime(path);
                foreach (string line in File.ReadAllLines(path))
                {
                    if (line.IndexOf("pipelines:", StringComparison.Ordinal) < 0) continue;
                    long value;
                    if (TryTake(line, "listed=", out value)) numbers.Listed = value;
                    if (TryTake(line, "queued=", out value)) numbers.Queued = value;
                    if (TryTake(line, "made=", out value)) numbers.Made = value;
                }
            }
            catch (Exception)
            {
                return null;
            }
            return numbers;
        }

        private static bool TryTake(string line, string key, out long value)
        {
            value = 0;
            int index = line.IndexOf(key, StringComparison.Ordinal);
            if (index < 0) return false;
            index += key.Length;
            int end = index;
            while (end < line.Length && (char.IsDigit(line[end]) || line[end] == '-')) end++;
            return long.TryParse(line.Substring(index, end - index), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private void UpdateLogStatus()
        {
            if (_lastRunValue == null) return;

            RunNumbers warm = ReadNumbers(WarmLog);
            RunNumbers play = ReadNumbers(PlayLog);
            RunNumbers latest = warm;
            if (play != null && (latest == null || play.Time > latest.Time)) latest = play;

            if (latest == null)
            {
                _lastRunValue.Text = IsLarpFamily
                    ? "还没有运行记录。启动一次游戏后这里会显示编译进度。"
                    : "这个内核不写编译记录。";
                _lastRunValue.ForeColor = Theme.Dim;
                return;
            }

            string name = Path.GetFileName(latest.File);
            string state;
            if (latest.Queued == 0)
            {
                state = "已编译完（启动时没有需要排队编译的管线）";
                _lastRunValue.ForeColor = Theme.Good;
            }
            else if (latest.Made >= latest.Queued)
            {
                state = "已编译完（排队 " + latest.Queued.ToString("N0") + " 条，全部完成）";
                _lastRunValue.ForeColor = Theme.Good;
            }
            else
            {
                state = "还差 " + (latest.Queued - latest.Made).ToString("N0") + " 条没编译完";
                _lastRunValue.ForeColor = Theme.Accent;
            }

            _lastRunValue.Text = name + "（" + latest.Time.ToString("MM-dd HH:mm") + "）　游戏管线 " +
                                 latest.Listed.ToString("N0") + " 条　启动时排队 " + latest.Queued.ToString("N0") +
                                 " 条　最后完成 " + latest.Made.ToString("N0") + " 条　→　" + state;
        }

        private void ClearCache(string dir, string title)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                Win.SetStatus(title + "目录不存在。");
                return;
            }

            string size = Fs.HumanBytes(Fs.DirectorySize(dir));
            if (SlateDialog.Confirm(this.Root, "清除" + title,
                    "将删除 " + dir + "\n\n当前 " + size + "。删除后相关内容要重新编译，确定吗？",
                    "删除", "取消", true) != DialogResult.Yes) return;

            try
            {
                Fs.DeleteDirectory(dir);
                Fs.EnsureDir(dir);
                Win.SetStatus("已清除" + title + "（" + size + "）。");
                Win.AppendLog("已清除" + title + "：" + dir);
            }
            catch (Exception ex)
            {
                Win.SetStatus("清除失败：" + ex.Message);
            }

            ScanAsync();
            UpdateLogStatus();
        }
    }
}
