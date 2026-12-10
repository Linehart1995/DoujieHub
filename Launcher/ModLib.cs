using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>一个模组：名字、它在 mods\ 里拥有的顶层条目、是否启用。</summary>
    internal sealed class ModItem
    {
        public string Name;
        public List<string> Entries = new List<string>();
        public bool Enabled = true;
    }

    /// <summary>
    /// 模组库的唯一数据源就是 mods\ 本身：内核的 mods 目录是指向它的目录联接，
    /// 所以这里放的每个顶层条目都会被所有内核直接读到，不再有「每模组一个文件夹」那一层。
    ///
    /// 因为摊平后一个模组对应多个条目（Menyoo = menyooStuff\ + MenyooDX12.dll），
    /// 「哪个文件属于哪个模组」靠一份归属清单记录，否则停用/卸载时没法判断该动哪些文件。
    /// 清单是可读文本，放在 cfg\mods.txt，不进 mods\（进了会被内核当成模组文件看到）。
    /// </summary>
    internal static class ModLib
    {
        public const string DisabledSuffix = ".disabled";

        public static string ManifestPath(DoujieHub.Core.AppPaths paths)
        {
            return Path.Combine(paths.StateRoot, "mods.txt");
        }

        // ------------------------------------------------------------------ 清单读写

        public static List<ModItem> Load(DoujieHub.Core.AppPaths paths)
        {
            var list = new List<ModItem>();
            string path = ManifestPath(paths);
            if (!File.Exists(path)) return list;

            ModItem current = null;
            try
            {
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;

                    if (line.StartsWith("[") && line.EndsWith("]"))
                    {
                        current = new ModItem { Name = line.Substring(1, line.Length - 2).Trim() };
                        if (current.Name.Length > 0) list.Add(current);
                        else current = null;
                        continue;
                    }

                    if (current == null) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();

                    if (string.Equals(key, "enabled", StringComparison.OrdinalIgnoreCase))
                        current.Enabled = val == "1" || string.Equals(val, "true", StringComparison.OrdinalIgnoreCase);
                    else if (string.Equals(key, "entry", StringComparison.OrdinalIgnoreCase) && val.Length > 0)
                        current.Entries.Add(val);
                }
            }
            catch (Exception) { }

            return list;
        }

        public static void Save(DoujieHub.Core.AppPaths paths, IEnumerable<ModItem> items)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# 模组归属清单：mods\\ 里的顶层条目按模组归类，停用/卸载时按这个动文件。");
            sb.AppendLine("# 改完重启启动器生效；也可以直接在界面里操作。");
            sb.AppendLine();
            foreach (ModItem m in items)
            {
                sb.AppendLine("[" + m.Name + "]");
                sb.AppendLine("enabled=" + (m.Enabled ? "1" : "0"));
                foreach (string e in m.Entries) sb.AppendLine("entry=" + e);
                sb.AppendLine();
            }
            string path = ManifestPath(paths);
            Fs.EnsureParent(path);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        // ------------------------------------------------------------------ 条目路径

        /// <summary>启用状态下的条目名（去掉 .disabled 后缀）。</summary>
        public static string LiveName(string entry)
        {
            return entry.EndsWith(DisabledSuffix, StringComparison.OrdinalIgnoreCase)
                ? entry.Substring(0, entry.Length - DisabledSuffix.Length)
                : entry;
        }

        public static string PathOf(string root, string entry, bool enabled)
        {
            return Path.Combine(root, enabled ? LiveName(entry) : LiveName(entry) + DisabledSuffix);
        }

        public static bool Exists(string root, string entry)
        {
            string live = Path.Combine(root, LiveName(entry));
            string off = live + DisabledSuffix;
            return Directory.Exists(live) || File.Exists(live) || Directory.Exists(off) || File.Exists(off);
        }

        /// <summary>这个条目当前是不是处于停用（.disabled）状态。</summary>
        public static bool IsDisabled(string root, string entry)
        {
            string off = Path.Combine(root, LiveName(entry) + DisabledSuffix);
            return Directory.Exists(off) || File.Exists(off);
        }

        public static long SizeOf(string root, ModItem m)
        {
            long sum = 0;
            foreach (string e in m.Entries)
            {
                string live = Path.Combine(root, LiveName(e));
                string off = live + DisabledSuffix;
                if (Directory.Exists(live)) sum += Fs.DirectorySize(live);
                else if (File.Exists(live)) sum += new FileInfo(live).Length;
                else if (Directory.Exists(off)) sum += Fs.DirectorySize(off);
                else if (File.Exists(off)) sum += new FileInfo(off).Length;
            }
            return sum;
        }

        /// <summary>mods\ 里没被任何模组认领的顶层条目。</summary>
        public static List<string> Unclaimed(string root, IEnumerable<ModItem> items)
        {
            var owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ModItem m in items)
                foreach (string e in m.Entries) owned.Add(LiveName(e));

            var rest = new List<string>();
            try
            {
                if (!Directory.Exists(root)) return rest;
                foreach (string p in Directory.GetFileSystemEntries(root))
                {
                    string n = Path.GetFileName(p);
                    if (owned.Contains(LiveName(n))) continue;
                    rest.Add(n);
                }
            }
            catch (Exception) { }
            rest.Sort(StringComparer.OrdinalIgnoreCase);
            return rest;
        }

        // ------------------------------------------------------------------ 操作

        /// <summary>启用/停用：把该模组的条目统一改名加/去 .disabled 后缀。</summary>
        public static bool SetEnabled(string root, ModItem m, bool on, Action<string> log)
        {
            bool ok = true;
            foreach (string e in m.Entries)
            {
                string live = Path.Combine(root, LiveName(e));
                string off = live + DisabledSuffix;
                string from = on ? off : live;
                string to = on ? live : off;
                try
                {
                    if (Directory.Exists(from)) Directory.Move(from, to);
                    else if (File.Exists(from)) File.Move(from, to);
                    else continue;
                    if (log != null) log("「" + m.Name + "」：" + Path.GetFileName(from) + " → " + Path.GetFileName(to));
                }
                catch (Exception ex)
                {
                    ok = false;
                    if (log != null) log("「" + m.Name + "」改名失败：" + ex.Message);
                }
            }
            m.Enabled = on;
            return ok;
        }

        /// <summary>把模组的全部条目拷进备份目录，返回备份路径。</summary>
        public static string Backup(string root, string backupsRoot, ModItem m, Action<string> log)
        {
            string dir = Path.Combine(backupsRoot, "mods", DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            dir = Path.Combine(dir, m.Name);
            try
            {
                Directory.CreateDirectory(dir);
            }
            catch (Exception ex)
            {
                if (log != null) log("建备份目录失败：" + ex.Message);
                return null;
            }

            foreach (string e in m.Entries)
            {
                string live = Path.Combine(root, LiveName(e));
                string off = live + DisabledSuffix;
                string from = Directory.Exists(live) || File.Exists(live) ? live : off;
                if (!Directory.Exists(from) && !File.Exists(from)) continue;
                try
                {
                    string to = Path.Combine(dir, Path.GetFileName(from));
                    if (Directory.Exists(from)) CopyTree(from, to);
                    else File.Copy(from, to, true);
                }
                catch (Exception ex)
                {
                    if (log != null) log("备份「" + Path.GetFileName(from) + "」失败：" + ex.Message);
                }
            }
            return dir;
        }

        /// <summary>先备份再删干净。返回备份目录，失败返回 null。</summary>
        public static string Remove(string root, string backupsRoot, ModItem m, Action<string> log)
        {
            string backup = Backup(root, backupsRoot, m, log);
            if (backup == null) return null;

            foreach (string e in m.Entries)
            {
                string live = Path.Combine(root, LiveName(e));
                string off = live + DisabledSuffix;
                foreach (string p in new[] { live, off })
                {
                    try
                    {
                        if (Directory.Exists(p)) Directory.Delete(p, true);
                        else if (File.Exists(p)) File.Delete(p);
                    }
                    catch (Exception ex)
                    {
                        if (log != null) log("删除「" + Path.GetFileName(p) + "」失败：" + ex.Message);
                    }
                }
            }
            return backup;
        }

        private static void CopyTree(string source, string target)
        {
            if (!Directory.Exists(target)) Directory.CreateDirectory(target);
            foreach (string f in Directory.GetFiles(source))
                File.Copy(f, Path.Combine(target, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(source))
                CopyTree(d, Path.Combine(target, Path.GetFileName(d)));
        }
    }
}
