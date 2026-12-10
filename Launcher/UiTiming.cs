using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 界面耗时埋点。LARP_LAUNCHER_AUTOTEST=timing 时打开，把启动、逐页构建、逐页刷新的耗时
    /// 写到 LARP_LAUNCHER_AUTOTEST_OUT，用来定位「切标签卡一下」到底卡在哪一步。
    /// 平时完全关闭，开销只有一次布尔判断。
    /// </summary>
    internal static class UiTiming
    {
        private static readonly List<string> Lines = new List<string>();
        private static readonly Stopwatch Startup = Stopwatch.StartNew();
        private static readonly bool Enabled = IsEnabled();

        private static bool IsEnabled()
        {
            string autotest = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST");
            return !string.IsNullOrEmpty(autotest) &&
                   autotest.IndexOf("timing", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool On => Enabled;

        /// <summary>从进程进入 MainWindow 构造函数开始算的累计毫秒数。</summary>
        public static double SinceStart => Startup.Elapsed.TotalMilliseconds;

        public static void Add(string what, double ms)
        {
            if (!Enabled) return;
            Lines.Add(what.PadRight(46) + ms.ToString("0.0").PadLeft(9) + " ms");
        }

        public static void Mark(string what)
        {
            if (!Enabled) return;
            Lines.Add(what.PadRight(46) + SinceStart.ToString("0.0").PadLeft(9) + " ms  (累计)");
        }

        public static void Time(string what, Action body)
        {
            if (!Enabled)
            {
                body();
                return;
            }
            var sw = Stopwatch.StartNew();
            try
            {
                body();
            }
            finally
            {
                Add(what, sw.Elapsed.TotalMilliseconds);
            }
        }

        public static void Dump(string fallbackPath)
        {
            if (!Enabled) return;

            var sb = new StringBuilder();
            sb.AppendLine("== 界面耗时自检 " + DateTime.Now.ToString("HH:mm:ss") + " ==");
            sb.AppendLine();
            foreach (string line in Lines) sb.AppendLine(line);

            double slowest = 0;
            string slowestWhat = string.Empty;
            foreach (string line in Lines)
            {
                int cut = line.LastIndexOf(" ms", StringComparison.Ordinal);
                if (cut < 0 || line.IndexOf("(累计)", StringComparison.Ordinal) >= 0) continue;
                double ms;
                if (!double.TryParse(line.Substring(cut).Replace(" ms", string.Empty).Trim(), out ms)) continue;
                if (ms > slowest)
                {
                    slowest = ms;
                    slowestWhat = line.Substring(0, cut).Trim();
                }
            }
            sb.AppendLine();
            sb.AppendLine("最慢一步: " + slowestWhat + "  " + slowest.ToString("0.0") + " ms");

            string outFile = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
            if (string.IsNullOrEmpty(outFile)) outFile = fallbackPath;
            try
            {
                Fs.WriteAllTextAtomic(outFile, sb.ToString());
            }
            catch (Exception)
            {
                // 埋点失败不能影响正常启动
            }
        }
    }
}
