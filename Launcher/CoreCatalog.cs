using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>一条用户自己加进来的内核（或者被「添加成新内核」的内置同族另一版本）。</summary>
    internal sealed class CustomCore
    {
        public string Id = string.Empty;
        public string Title = string.Empty;
        public string Vendor = string.Empty;
        public string About = string.Empty;
        public string License = string.Empty;
        public string HomeUrl = string.Empty;
        public List<string> UpdateUrls = new List<string>();

        /// <summary>它是从哪个家族认出来的（空 = 完全未知）。</summary>
        public string FamilyId = string.Empty;
        /// <summary>它对应哪个内置内核（空 = 不是内置内核）。</summary>
        public string BuiltInId = string.Empty;

        public string ProgramRel = string.Empty;
        public string EnvPrefix = "LARP_";
        public string RunVerb = "run";
        public List<string> MidArgs = new List<string>();
        public List<string> Tail = new List<string>();
        public List<string> ConfigFiles = new List<string>();
        public string DataRel = "data";
        public string CacheRel = "cache";
        public string LogsRel = "logs";
        public bool CanDirectLaunch = true;
        public string LaunchNote = string.Empty;
        public List<string> Needs = new List<string>();

        public string Version = string.Empty;

        /// <summary>安装目录（留空 = core\&lt;Id&gt;）。支持「移动安装目录」。</summary>
        public string InstallDir = string.Empty;

        /// <summary>0 = 还没分析；1 = 已经分析过（离线或联网）。</summary>
        public bool Analyzed;
        /// <summary>上次分析的结论（给列表显示用）。</summary>
        public string AnalysisNote = string.Empty;

        public string AddedAt = string.Empty;

        public CoreDef ToDef()
        {
            var d = new CoreDef
            {
                Id = Id,
                Title = Title,
                Vendor = Vendor,
                About = About,
                License = License,
                HomeUrl = HomeUrl,
                UpdateUrls = UpdateUrls.ToArray(),
                EnvPrefix = EnvPrefix,
                ProgramRel = ProgramRel,
                Fingerprints = new string[0],
                CanDirectLaunch = CanDirectLaunch,
                LaunchNote = LaunchNote,
                ConfigFiles = ConfigFiles.ToArray(),
                DataRel = DataRel,
                CacheRel = CacheRel,
                LogsRel = LogsRel,
                RunVerb = RunVerb,
                Tail = Tail.ToArray(),
                MenuOnly = Needs.ToArray()
            };
            // 主程序自己也当指纹
            var fp = new List<string>();
            if (!string.IsNullOrEmpty(ProgramRel)) fp.Add(ProgramRel);
            foreach (string c in ConfigFiles) fp.Add(c);
            d.Fingerprints = fp.ToArray();
            return d;
        }

        public static CustomCore FromIdentity(CoreIdentity id, string newId)
        {
            var c = new CustomCore
            {
                Id = newId,
                Title = string.IsNullOrEmpty(id.Title) ? newId : id.Title,
                Vendor = id.Vendor,
                About = id.About,
                License = id.License,
                HomeUrl = id.HomeUrl,
                FamilyId = id.FamilyId ?? string.Empty,
                BuiltInId = id.BuiltInId ?? string.Empty,
                ProgramRel = id.ProgramRel,
                EnvPrefix = id.EnvPrefix,
                RunVerb = id.RunVerb,
                MidArgs = new List<string>(id.MidArgs ?? new string[0]),
                Tail = new List<string>(id.Tail ?? new string[0]),
                ConfigFiles = new List<string>(id.ConfigFiles ?? new string[0]),
                DataRel = id.DataRel,
                CacheRel = id.CacheRel,
                LogsRel = id.LogsRel,
                CanDirectLaunch = id.CanDirectLaunch,
                Needs = new List<string>(id.Needs ?? new string[0]),
                Version = id.Version,
                AddedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            };
            if (id.Known)
            {
                CoreFamily f = CoreKnowledge.Find(id.FamilyId);
                if (f != null) c.UpdateUrls.AddRange(f.UpdateUrls);
            }
            return c;
        }
    }

    /// <summary>
    /// 自定义内核的登记表（cfg\cores-extra.txt）。
    ///
    /// 纯文本、每个内核一个 [core] 段，重复键用编号区分（update_url1 / update_url2 …），
    /// 这样不需要任何 JSON 库就能增删改，也不会把用户手改的注释弄丢。
    /// </summary>
    internal static class CoreCatalog
    {
        private const string Section = "core";

        public static string FilePath(AppPaths paths)
        {
            return Path.Combine(paths.StateRoot, "cores-extra.txt");
        }

        public static List<CustomCore> Load(AppPaths paths)
        {
            var list = new List<CustomCore>();
            string path = FilePath(paths);
            if (!File.Exists(path)) return list;

            CustomCore cur = null;
            string[] lines;
            try { lines = File.ReadAllLines(path, Encoding.UTF8); }
            catch (Exception) { return list; }

            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;

                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    string name = line.Substring(1, line.Length - 2).Trim();
                    if (string.Equals(name, Section, StringComparison.OrdinalIgnoreCase))
                    {
                        cur = new CustomCore();
                        list.Add(cur);
                    }
                    else cur = null;
                    continue;
                }
                if (cur == null) continue;

                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();

                switch (key)
                {
                    case "id": cur.Id = val; break;
                    case "title": cur.Title = val; break;
                    case "vendor": cur.Vendor = val; break;
                    case "about": cur.About = val; break;
                    case "license": cur.License = val; break;
                    case "home": cur.HomeUrl = val; break;
                    case "family": cur.FamilyId = val; break;
                    case "builtin": cur.BuiltInId = val; break;
                    case "program": cur.ProgramRel = val; break;
                    case "env_prefix": cur.EnvPrefix = val; break;
                    case "run_verb": cur.RunVerb = val; break;
                    case "mid_args": cur.MidArgs = SplitList(val); break;
                    case "tail": cur.Tail = SplitList(val); break;
                    case "config": cur.ConfigFiles = SplitList(val); break;
                    case "needs": cur.Needs = SplitList(val); break;
                    case "data": cur.DataRel = val; break;
                    case "cache": cur.CacheRel = val; break;
                    case "logs": cur.LogsRel = val; break;
                    case "can_direct": cur.CanDirectLaunch = val == "1"; break;
                    case "launch_note": cur.LaunchNote = val; break;
                    case "version": cur.Version = val; break;
                    case "install_dir": cur.InstallDir = val; break;
                    case "analyzed": cur.Analyzed = val == "1"; break;
                    case "analysis_note": cur.AnalysisNote = val; break;
                    case "added_at": cur.AddedAt = val; break;
                    default:
                        if (key.StartsWith("update_url", StringComparison.Ordinal)) cur.UpdateUrls.Add(val);
                        break;
                }
            }
            return list;
        }

        public static void Save(AppPaths paths, List<CustomCore> list)
        {
            var t = new StringBuilder();
            t.AppendLine("; 豆姐SuperGTA启动器 · 用户自己加进来的内核");
            t.AppendLine("; 每个内核一个 [core] 段。改这里等于改「内核管理」页里的自定义内核。");
            t.AppendLine();
            foreach (CustomCore c in list)
            {
                if (string.IsNullOrEmpty(c.Id)) continue;
                t.AppendLine("[core]");
                t.AppendLine("id = " + c.Id);
                t.AppendLine("title = " + c.Title);
                t.AppendLine("vendor = " + c.Vendor);
                t.AppendLine("about = " + c.About.Replace("\r\n", " ").Replace("\n", " "));
                t.AppendLine("license = " + c.License);
                t.AppendLine("home = " + c.HomeUrl);
                t.AppendLine("family = " + c.FamilyId);
                t.AppendLine("builtin = " + c.BuiltInId);
                t.AppendLine("program = " + c.ProgramRel);
                t.AppendLine("env_prefix = " + c.EnvPrefix);
                t.AppendLine("run_verb = " + c.RunVerb);
                t.AppendLine("mid_args = " + JoinList(c.MidArgs));
                t.AppendLine("tail = " + JoinList(c.Tail));
                t.AppendLine("config = " + JoinList(c.ConfigFiles));
                t.AppendLine("needs = " + JoinList(c.Needs));
                t.AppendLine("data = " + c.DataRel);
                t.AppendLine("cache = " + c.CacheRel);
                t.AppendLine("logs = " + c.LogsRel);
                t.AppendLine("can_direct = " + (c.CanDirectLaunch ? "1" : "0"));
                t.AppendLine("launch_note = " + c.LaunchNote.Replace("\r\n", " ").Replace("\n", " "));
                t.AppendLine("version = " + c.Version);
                t.AppendLine("install_dir = " + c.InstallDir);
                t.AppendLine("analyzed = " + (c.Analyzed ? "1" : "0"));
                t.AppendLine("analysis_note = " + c.AnalysisNote.Replace("\r\n", " ").Replace("\n", " "));
                t.AppendLine("added_at = " + c.AddedAt);
                for (int i = 0; i < c.UpdateUrls.Count; i++)
                    t.AppendLine("update_url" + (i + 1) + " = " + c.UpdateUrls[i]);
                t.AppendLine();
            }
            Fs.EnsureParent(FilePath(paths));
            Fs.WriteAllTextAtomic(FilePath(paths), t.ToString());
        }

        public static CustomCore Find(AppPaths paths, string id)
        {
            foreach (CustomCore c in Load(paths))
                if (string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        public static void Upsert(AppPaths paths, CustomCore core)
        {
            List<CustomCore> list = Load(paths);
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, core.Id, StringComparison.OrdinalIgnoreCase))
                {
                    list[i] = core;
                    Save(paths, list);
                    return;
                }
            }
            list.Add(core);
            Save(paths, list);
        }

        public static void Remove(AppPaths paths, string id)
        {
            List<CustomCore> list = Load(paths);
            list.RemoveAll(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase));
            Save(paths, list);
        }

        /// <summary>给一个新内核起一个不冲突的 ID（同名就加 -2、-3…）。</summary>
        public static string NewId(AppPaths paths, string wanted)
        {
            string baseId = Fs.SafeName(string.IsNullOrEmpty(wanted) ? "core" : wanted);
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CoreDef d in CoreRegistry.BuiltIn) taken.Add(d.Id);
            foreach (CustomCore c in Load(paths)) taken.Add(c.Id);
            if (!taken.Contains(baseId)) return baseId;
            for (int i = 2; i < 100; i++)
            {
                string cand = baseId + "-" + i;
                if (!taken.Contains(cand)) return cand;
            }
            return baseId + "-" + DateTime.Now.ToString("HHmmss", CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- 安装目录覆盖

        /// <summary>
        /// 「移动安装目录」之后的记录（cfg\core-dirs.txt）。
        /// 任何内核（内置的也一样）被搬走后都记在这里，CoreManager 找目录时先查它。
        /// </summary>
        public static string DirOverridePath(AppPaths paths)
        {
            return Path.Combine(paths.StateRoot, "core-dirs.txt");
        }

        public static string GetDirOverride(AppPaths paths, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            try
            {
                string p = DirOverridePath(paths);
                if (!File.Exists(p)) return null;
                foreach (string raw in File.ReadAllLines(p, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    if (string.Equals(line.Substring(0, eq).Trim(), id, StringComparison.OrdinalIgnoreCase))
                        return line.Substring(eq + 1).Trim();
                }
            }
            catch (Exception) { }
            return null;
        }

        public static void SetDirOverride(AppPaths paths, string id, string dir)
        {
            if (string.IsNullOrEmpty(id)) return;
            var map = new List<string[]>();
            try
            {
                string p = DirOverridePath(paths);
                if (File.Exists(p))
                    foreach (string raw in File.ReadAllLines(p, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        map.Add(new[] { line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim() });
                    }
            }
            catch (Exception) { }

            bool found = false;
            for (int i = 0; i < map.Count; i++)
            {
                if (!string.Equals(map[i][0], id, StringComparison.OrdinalIgnoreCase)) continue;
                found = true;
                map[i][1] = dir ?? string.Empty;
                break;
            }
            if (!found && !string.IsNullOrEmpty(dir)) map.Add(new[] { id, dir });

            var t = new StringBuilder();
            t.AppendLine("; 被「移动安装目录」搬走的内核：ID = 实际目录");
            foreach (string[] kv in map)
            {
                if (string.IsNullOrEmpty(kv[1])) continue;
                t.AppendLine(kv[0] + " = " + kv[1]);
            }
            Fs.EnsureParent(DirOverridePath(paths));
            Fs.WriteAllTextAtomic(DirOverridePath(paths), t.ToString());
        }

        private static List<string> SplitList(string v)        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(v)) return list;
            foreach (string p in v.Split('|'))
            {
                string t = p.Trim();
                if (t.Length > 0) list.Add(t);
            }
            return list;
        }

        private static string JoinList(List<string> v)
        {
            return v == null || v.Count == 0 ? string.Empty : string.Join("|", v.ToArray());
        }
    }
}
