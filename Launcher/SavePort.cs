using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace DoujieHub
{
    /// <summary>
    /// 游戏存档的导入 / 导出。
    ///
    /// 启动器自己的结构是：&lt;档位&gt;\saves\&lt;16 位十六进制档号&gt;\&lt;GUID&gt;\... 和 &lt;档位&gt;\storage\...
    /// 别的内核、别的启动器、玩家自己拷出来的目录里，同一份存档可能套在任意一层壳下面
    /// （data\、7952987A\、Larp\data\、zip 解出来的临时目录 …），外壳的名字和层数都不一定。
    /// 所以导入时不认外壳，按内容找「saves\ 下面有 16 位十六进制档号」的那一层，再搬进我们的结构。
    /// 导出反过来：写成一个内核自己认的 data\ 布局（7952987A\saves\ + 7952987A\storage\）。
    /// </summary>
    internal static class SavePort
    {
        private const int MaxDepth = 8;
        private const string TitleDirName = "7952987A";

        /// <summary>在 root 下面找存档根：saves\ 里至少有一个 16 位十六进制的档号目录。</summary>
        internal static string FindSavesRoot(string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return null;
            return Search(root, 0);
        }

        private static string Search(string dir, int depth)
        {
            if (depth > MaxDepth) return null;
            string saves = Path.Combine(dir, "saves");
            if (Directory.Exists(saves) && HasSlot(saves)) return saves;

            string[] subs;
            try { subs = Directory.GetDirectories(dir); }
            catch (Exception) { return null; }
            foreach (string sub in subs)
            {
                string hit = Search(sub, depth + 1);
                if (hit != null) return hit;
            }
            return null;
        }

        private static bool HasSlot(string savesDir)
        {
            try
            {
                foreach (string d in Directory.GetDirectories(savesDir))
                    if (IsSlotName(Path.GetFileName(d))) return true;
            }
            catch (Exception) { }
            return false;
        }

        private static bool IsSlotName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length != 16) return false;
            foreach (char c in name)
            {
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        /// <summary>
        /// 把 source（目录或 zip）里的存档导入到 slotDir，套成启动器自己的结构。
        /// 已有的同名文件会被覆盖；slotDir 里没被覆盖到的其它内容不动。
        /// </summary>
        internal static string Import(string source, string slotDir, out bool ok)
        {
            ok = false;
            if (string.IsNullOrEmpty(source)) return "没有选来源。";
            if (string.IsNullOrEmpty(slotDir)) return "没有选目标档位。";

            string temp = null;
            try
            {
                string root = source;
                if (File.Exists(source) && source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    temp = Path.Combine(Path.GetTempPath(), "supergta-saveimport-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(temp);
                    ZipFile.ExtractToDirectory(source, temp);
                    root = temp;
                }
                if (!Directory.Exists(root)) return "读不到来源：" + source;

                string saves = FindSavesRoot(root);
                if (saves == null)
                    return "在这个来源里没找到存档：需要 saves\\ 下面有 16 位十六进制的档号目录。";

                string parent = Path.GetDirectoryName(saves) ?? root;
                Directory.CreateDirectory(slotDir);

                int files = CopyTree(saves, Path.Combine(slotDir, "saves"), true);
                var parts = new List<string> { "存档 " + files + " 个文件" };

                string storage = Path.Combine(parent, "storage");
                if (Directory.Exists(storage))
                {
                    int n = CopyTree(storage, Path.Combine(slotDir, "storage"), true);
                    if (n > 0) parts.Add("storage " + n + " 个文件");
                }

                ok = true;
                return "已导入到「" + Path.GetFileName(slotDir) + "」：" + string.Join("，", parts.ToArray()) +
                       "（来源 " + saves + "）。";
            }
            catch (Exception ex)
            {
                return "导入失败：" + ex.Message;
            }
            finally
            {
                if (temp != null)
                {
                    try { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
                    catch (Exception) { }
                }
            }
        }

        /// <summary>
        /// 把 slotDir 里的存档导出成内核自己认的 data\ 布局：targetDir\7952987A\saves\ + \storage\。
        /// 不动 slotDir。
        /// </summary>
        internal static string Export(string slotDir, string targetDir, out bool ok)
        {
            ok = false;
            if (string.IsNullOrEmpty(slotDir) || !Directory.Exists(slotDir)) return "这个档位是空的。";
            if (string.IsNullOrEmpty(targetDir)) return "没有选目标目录。";

            string saves = Path.Combine(slotDir, "saves");
            if (!Directory.Exists(saves) || !HasSlot(saves)) return "这个档位里没有存档。";

            try
            {
                string title = Path.Combine(targetDir, TitleDirName);
                Directory.CreateDirectory(title);

                int files = CopyTree(saves, Path.Combine(title, "saves"), true);
                var parts = new List<string> { "存档 " + files + " 个文件" };

                string storage = Path.Combine(slotDir, "storage");
                if (Directory.Exists(storage))
                {
                    int n = CopyTree(storage, Path.Combine(title, "storage"), true);
                    if (n > 0) parts.Add("storage " + n + " 个文件");
                }

                ok = true;
                return "已导出到 " + title + "：" + string.Join("，", parts.ToArray()) +
                       "。把它整个当成某个内核的 data\\ 用即可。";
            }
            catch (Exception ex)
            {
                return "导出失败：" + ex.Message;
            }
        }

        /// <summary>把 src 整棵复制到 dst，返回复制的文件数。overwrite = 已有的同名文件覆盖。</summary>
        private static int CopyTree(string src, string dst, bool overwrite)
        {
            if (string.IsNullOrEmpty(src) || !Directory.Exists(src)) return 0;
            Directory.CreateDirectory(dst);
            int count = 0;
            foreach (string f in Directory.GetFiles(src))
            {
                string to = Path.Combine(dst, Path.GetFileName(f));
                if (!overwrite && File.Exists(to)) continue;
                File.Copy(f, to, true);
                count++;
            }
            foreach (string d in Directory.GetDirectories(src))
                count += CopyTree(d, Path.Combine(dst, Path.GetFileName(d)), overwrite);
            return count;
        }
    }
}
