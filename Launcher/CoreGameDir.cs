using System;
using System.Collections.Generic;
using System.IO;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 游戏目录同步。
    ///
    /// 启动器自己只记一份（cfg\game-dir.txt + 官方 A 卡内核的 game-dir.txt），
    /// 但 LARP 系四个内核和 nerr 各自还带一个 game-dir.txt —— 用户绕开启动器、
    /// 直接双击内核自带脚本时，内核读的是它自己那一份。
    /// 以前换了游戏目录只有官方 A 卡那份会被改写，别的内核会继续读旧目录，
    /// 表现就是「启动器能起，双击内核自己的脚本起不来」。
    ///
    /// 所以在选目录、装完内核、更新完内核、解析完内核这四个时机，
    /// 都把当前游戏目录同步进每个已装内核自己那份 game-dir.txt。
    /// </summary>
    internal static class CoreGameDir
    {
        /// <summary>内核目录里可能放 game-dir.txt 的位置（相对内核根，'/' 分隔）。</summary>
        private static readonly string[] Slots =
        {
            "game-dir.txt",              // 官方 A 卡内核、LARP 1.3.0 Mousse（它放在内核根）
            "bin/game-dir.txt",
            "Larp/game-dir.txt",
            "runtime/game-dir.txt"       // Nerr v5：整个包在 runtime\ 里，游戏目录也记在那儿
        };

        /// <summary>
        /// 把游戏目录写进每个已装内核自己那份 game-dir.txt。
        /// 只改已经存在的文件：没有这个文件的内核不认它，凭空建一个只会污染内核目录。
        /// 返回被改过的内核标题。
        /// </summary>
        public static List<string> Sync(AppPaths paths, IEnumerable<InstalledCore> cores, string gameDir,
                                        Action<string> log)
        {
            var touched = new List<string>();
            if (paths == null || cores == null) return touched;
            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir)) return touched;

            foreach (InstalledCore core in cores)
            {
                if (core == null || string.IsNullOrEmpty(core.Root) || !Directory.Exists(core.Root)) continue;
                string title = core.Def != null && !string.IsNullOrEmpty(core.Def.Title) ? core.Def.Title : core.Root;

                foreach (string slot in Slots)
                {
                    string file = Path.Combine(core.Root, slot.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(file)) continue;

                    string now = ReadFirstLine(file);
                    if (string.Equals(now, gameDir, StringComparison.OrdinalIgnoreCase)) continue;

                    try
                    {
                        // 原地写，不走「临时文件再改名」：这个文件可能被收编成硬链接，
                        // 改名会把链接换掉，共用目录里那份就跟着丢了。
                        File.WriteAllText(file, gameDir + "\n");
                        if (!touched.Contains(title)) touched.Add(title);
                        if (log != null) log("[游戏目录] " + title + " 的 " + slot + " → " + gameDir);
                    }
                    catch (Exception ex)
                    {
                        if (log != null) log("[游戏目录] 写 " + file + " 失败：" + ex.Message);
                    }
                }
            }
            return touched;
        }

        /// <summary>某个内核现在读到的游戏目录，以及它是从哪个文件读来的。没有就返回 null。</summary>
        public static string Read(InstalledCore core, out string from)
        {
            from = null;
            if (core == null || string.IsNullOrEmpty(core.Root)) return null;
            foreach (string slot in Slots)
            {
                string file = Path.Combine(core.Root, slot.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(file)) continue;
                string text = ReadFirstLine(file);
                if (string.IsNullOrEmpty(text)) continue;
                from = slot;
                return text;
            }
            return null;
        }

        private static string ReadFirstLine(string file)
        {
            try
            {
                foreach (string line in File.ReadAllLines(file))
                {
                    string t = line.Trim();
                    if (t.Length > 0) return t;
                }
            }
            catch (Exception) { }
            return string.Empty;
        }
    }
}
