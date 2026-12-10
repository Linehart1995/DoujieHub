using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace DoujieHub
{
    /// <summary>
    /// 根目录结构整理。
    ///
    /// 启动器真正用到的路径是 DoujieHub.Core.dll 里的 AppPaths 算出来的，那个 DLL 是预编译的、没有源码，
    /// 改不了它算的路径。所以这里换了个办法：把物理目录改成新名字，再在旧名字上建一个
    /// 隐藏的目录联接（junction）指回新位置 —— AppPaths 继续按旧路径解析，一切照常工作，
    /// 而资源管理器里看到的只有新名字。
    ///
    /// 只在第一次启动、且旧目录存在、新目录还不存在时才动。中途任何一步失败都会整体回滚。
    /// </summary>
    internal static class RootLayout
    {
        // 旧名 -> 新名
        private static readonly string[,] Map =
        {
            { "Larp",     "运行库" },
            { "LARP数据", "启动器数据" },
            { "Menyoo",   "修改器" },
        };

        private const int MOVEFILE_REPLACE_EXISTING = 0x1;
        private const int MOVEFILE_WRITE_THROUGH = 0x8;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string existing, string newName, int flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateSymbolicLink(string link, string target, int flags);

        public static string Report { get; private set; } = string.Empty;

        /// <summary>在 AppPaths 构造之前调用。返回是否发生了迁移。</summary>
        public static bool Migrate(string exeDir)
        {
            var log = new List<string>();
            try
            {
                if (string.IsNullOrEmpty(exeDir) || !Directory.Exists(exeDir)) return false;

                // 已经整理过就直接跳过。
                if (File.Exists(Path.Combine(exeDir, ".layout-v2"))) return false;

                var pending = new List<string[]>();
                for (int i = 0; i < Map.GetLength(0); i++)
                {
                    string oldName = Map[i, 0];
                    string newName = Map[i, 1];
                    string oldPath = Path.Combine(exeDir, oldName);
                    string newPath = Path.Combine(exeDir, newName);

                    // 只处理真实目录；已经是联接的（重解析点）说明之前跑过，跳过。
                    if (!Directory.Exists(oldPath)) continue;
                    if (Directory.Exists(newPath)) continue;
                    if ((File.GetAttributes(oldPath) & FileAttributes.ReparsePoint) != 0) continue;

                    pending.Add(new[] { oldPath, newPath, oldName, newName });
                }

                if (pending.Count == 0)
                {
                    File.WriteAllText(Path.Combine(exeDir, ".layout-v2"), DateTime.Now.ToString("o"));
                    return false;
                }

                // 第一步：全部改名。这一步必须全部成功，否则回滚。
                var renamed = new List<string[]>();
                foreach (string[] p in pending)
                {
                    if (!MoveFileEx(p[0], p[1], MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH))
                    {
                        int err = Marshal.GetLastWin32Error();
                        throw new IOException("改名失败 " + p[2] + "（错误码 " + err + "）");
                    }
                    renamed.Add(p);
                    log.Add(p[2] + " → " + p[3]);
                }

                // 第二步：建联接。失败就整体回滚，把目录改回原名。
                foreach (string[] p in renamed)
                {
                    if (!CreateSymbolicLink(p[0], p[1], 1 /* SYMBOLIC_LINK_FLAG_DIRECTORY */))
                    {
                        int err = Marshal.GetLastWin32Error();
                        Rollback(renamed);
                        throw new IOException("建联接失败 " + p[2] + "（错误码 " + err + "）");
                    }

                    // 联接设成隐藏，资源管理器默认就不显示旧名字了。
                    try
                    {
                        var attr = File.GetAttributes(p[0]);
                        File.SetAttributes(p[0], attr | FileAttributes.Hidden);
                    }
                    catch (Exception) { }
                }

                File.WriteAllText(Path.Combine(exeDir, ".layout-v2"), DateTime.Now.ToString("o"));
                Report = string.Join("；", log);
                return true;
            }
            catch (Exception ex)
            {
                Report = "根目录整理失败：" + ex.Message;
                return false;
            }
        }

        private static void Rollback(List<string[]> renamed)
        {
            // 倒序：先拆联接，再把目录改回原名。
            for (int i = renamed.Count - 1; i >= 0; i--)
            {
                string[] p = renamed[i];
                try
                {
                    if (Directory.Exists(p[0]))
                    {
                        var attr = File.GetAttributes(p[0]);
                        if ((attr & FileAttributes.ReparsePoint) != 0)
                        {
                            File.SetAttributes(p[0], attr & ~FileAttributes.Hidden);
                            Directory.Delete(p[0], false);
                        }
                    }
                }
                catch (Exception) { }

                try
                {
                    if (Directory.Exists(p[1]) && !Directory.Exists(p[0]))
                        MoveFileEx(p[1], p[0], MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
                }
                catch (Exception) { }
            }
        }
    }
}
