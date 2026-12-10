using System;
using System.Diagnostics;
using System.IO;

namespace DoujieHub
{
    /// <summary>
    /// 模组目录同步。
    ///
    /// 规矩：
    ///   mods\              唯一的数据源，摊平的：顶层直接就是各模组的载荷（dll / asi / 附属目录）。
    ///   core\&lt;内核&gt;\mods  不是真目录，是一个指向 mods\ 的目录联接（junction）。
    ///
    /// 这样各内核目录里一个模组文件都没有，但所有内核读到的都是同一份；
    /// 在模组管理里加 / 换 / 删 / 停用，十个内核立刻全部生效。
    /// 「哪个条目属于哪个模组」由 cfg\mods.txt 记录，见 <see cref="ModLib"/>。
    /// </summary>
    internal static class ModSync
    {
        /// <summary>
        /// 把每个内核的 mods 目录换成指向 mods\ 的目录联接。
        /// 联接不需要管理员权限（mklink /J），也不占空间。
        /// </summary>
        public static int LinkCores(string libraryRoot, string coresRoot)
        {
            if (string.IsNullOrEmpty(libraryRoot) || !Directory.Exists(libraryRoot)) return 0;
            if (string.IsNullOrEmpty(coresRoot) || !Directory.Exists(coresRoot)) return 0;

            int linked = 0;
            foreach (string coreDir in Directory.GetDirectories(coresRoot))
            {
                string modsDir = Path.Combine(coreDir, "mods");
                try
                {
                    if (IsJunctionTo(modsDir, libraryRoot)) continue;

                    // 旧的真目录直接删掉——内容已经全部在 mods\ 里了。
                    if (Directory.Exists(modsDir)) Directory.Delete(modsDir, true);
                    if (File.Exists(modsDir)) File.Delete(modsDir);

                    if (CreateJunction(modsDir, libraryRoot)) linked++;
                }
                catch (Exception) { /* 单个内核失败不拖垮启动 */ }
            }
            return linked;
        }

        private static bool IsJunctionTo(string path, string target)
        {
            try
            {
                if (!Directory.Exists(path)) return false;
                var info = new DirectoryInfo(path);
                if ((info.Attributes & FileAttributes.ReparsePoint) == 0) return false;
                string full = Path.GetFullPath(target).TrimEnd('\\');
                string actual = Path.GetFullPath(info.FullName).TrimEnd('\\');
                return string.Equals(full, actual, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        private static bool CreateJunction(string link, string target)
        {
            try
            {
                var psi = new ProcessStartInfo("cmd.exe",
                    "/c mklink /J \"" + link + "\" \"" + target + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit(15000);
                    return p.ExitCode == 0 && Directory.Exists(link);
                }
            }
            catch (Exception) { return false; }
        }
    }
}
