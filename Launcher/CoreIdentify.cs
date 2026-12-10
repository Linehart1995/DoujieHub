using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>识别结果：启动器认为这个东西是什么内核、怎么起它、文件该放哪。</summary>
    internal sealed class CoreIdentity
    {
        public string SourcePath = string.Empty;

        /// <summary>解包 / 解压之后的根目录（文件夹直接就是它自己）。</summary>
        public string Root = string.Empty;

        /// <summary>为了得到 Root 是否做了解包（zip / 内嵌 zip）。</summary>
        public bool Extracted;

        /// <summary>匹配到的家族 ID；null = 经验库里没有，靠启发式推断。</summary>
        public string FamilyId;

        /// <summary>对应的内置内核 ID；null = 不是内置内核。</summary>
        public string BuiltInId;

        public string Title = string.Empty;
        public string Vendor = string.Empty;
        public string About = string.Empty;
        public string License = string.Empty;
        public string HomeUrl = string.Empty;

        public string Version = string.Empty;

        /// <summary>0-100。经验库直接命中 ~90+；纯启发式 40-70。</summary>
        public int Confidence;

        public string ProgramRel = string.Empty;
        public string EnvPrefix = "LARP_";
        public string RunVerb = "run";
        public string[] MidArgs = new string[0];
        public string[] Tail = { "--", "-skipToIIS" };
        public string[] ConfigFiles = new string[0];
        public string DataRel = "data";
        public string CacheRel = "cache";
        public string LogsRel = "logs";
        public bool CanDirectLaunch = true;
        public string[] Needs = new string[0];

        /// <summary>是否还需要更深的解析（反编译 / 联网）才能完全确定。</summary>
        public bool NeedsDeeper;

        public readonly List<string> Evidence = new List<string>();
        public readonly List<string> Warnings = new List<string>();

        public bool Known { get { return !string.IsNullOrEmpty(FamilyId); } }

        public string ToText()
        {
            var t = new StringBuilder();
            t.AppendLine("来源：" + SourcePath);
            if (Extracted) t.AppendLine("已解包到：" + Root);
            t.AppendLine("判断：" + (Known ? ("这是「" + Title + "」") : "经验库里没有，是按特征推断出来的"));
            t.AppendLine("把握：" + Confidence + "%");
            if (!string.IsNullOrEmpty(Version)) t.AppendLine("版本：" + Version);
            if (!string.IsNullOrEmpty(Vendor)) t.AppendLine("作者：" + Vendor);
            if (!string.IsNullOrEmpty(ProgramRel)) t.AppendLine("主程序：" + ProgramRel);
            t.AppendLine("环境变量前缀：" + EnvPrefix);
            t.AppendLine("启动命令：" + RunVerb + " <游戏exe> --execute" +
                         (MidArgs.Length > 0 ? " " + string.Join(" ", MidArgs) : "") +
                         (Tail.Length > 0 ? " " + string.Join(" ", Tail) : ""));
            if (ConfigFiles.Length > 0) t.AppendLine("配置文件：" + string.Join("、", ConfigFiles));
            if (Needs.Length > 0)
            {
                t.AppendLine();
                t.AppendLine("跑它需要：");
                foreach (string n in Needs) t.AppendLine("  · " + n);
            }
            if (Evidence.Count > 0)
            {
                t.AppendLine();
                t.AppendLine("依据：");
                foreach (string e in Evidence) t.AppendLine("  · " + e);
            }
            if (Warnings.Count > 0)
            {
                t.AppendLine();
                t.AppendLine("注意：");
                foreach (string w in Warnings) t.AppendLine("  · " + w);
            }
            return t.ToString().TrimEnd();
        }
    }

    /// <summary>
    /// 识别引擎：给一个文件夹 / 压缩包 / 单文件 exe，告诉启动器「这是什么内核」。
    ///
    /// 三层，从便宜到贵：
    ///   ① 内置经验（CoreKnowledge）—— 按文件名、目录结构、主程序里的特征字符串打分；
    ///   ② 离线启发式 —— 解析 PE 抽字符串，反推环境变量前缀、命令行动词、收尾参数、配置文件名；
    ///   ③ 联网补充 —— 由调用方另外触发（CoreAnalyzer.Online），这里只负责把结论摆好。
    ///
    /// 全程不需要任何外部工具：zip 用 .NET 自带的解，内嵌 zip 直接在内存里找本地文件头。
    /// </summary>
    internal static class CoreIdentify
    {
        private const int KnownThreshold = 45;

        /// <summary>识别一个已装 / 待装的内核目录。</summary>
        public static CoreIdentity IdentifyDirectory(string dir, Action<string> log = null)
        {
            var id = new CoreIdentity { SourcePath = dir, Root = dir };
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                id.Warnings.Add("目录不存在：" + dir);
                return id;
            }
            Analyze(id, log);
            return id;
        }

        /// <summary>
        /// 识别任意东西：文件夹、zip、单文件 exe / dll / asi 都行。
        /// 需要解包时会解到 workDir 下面。
        /// </summary>
        public static CoreIdentity Identify(string path, string workDir, Action<string> log = null)
        {
            var id = new CoreIdentity { SourcePath = path };
            if (string.IsNullOrEmpty(path)) return id;

            if (Directory.Exists(path))
            {
                id.Root = LocateRoot(path);
                Analyze(id, log);
                return id;
            }
            if (!File.Exists(path))
            {
                id.Warnings.Add("路径不存在：" + path);
                return id;
            }

            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".zip")
            {
                string target = Path.Combine(workDir, "zip-" + Path.GetFileNameWithoutExtension(path));
                try
                {
                    Directory.CreateDirectory(target);
                    ZipFile.ExtractToDirectory(path, target);
                    id.Extracted = true;
                    id.Root = LocateRoot(target);
                    id.Evidence.Add("这是一个 zip 压缩包，已解包");
                    Analyze(id, log);
                }
                catch (Exception ex)
                {
                    id.Warnings.Add("zip 解包失败：" + ex.Message);
                    id.Root = target;
                }
                return id;
            }

            if (ext == ".7z" || ext == ".rar" || ext == ".tar" || ext == ".gz")
            {
                id.Warnings.Add("启动器内置只支持 zip 解包，" + ext + " 需要先自己解成文件夹再载入。");
                id.Root = Path.GetDirectoryName(path) ?? string.Empty;
                // 还是按文件名给点经验判断
                GuessFromName(id, Path.GetFileName(path));
                return id;
            }

            // ---- 单文件：先看有没有内嵌 zip（单文件整合包 / SFX）
            byte[] data;
            try { data = File.ReadAllBytes(path); }
            catch (Exception ex) { id.Warnings.Add("读不了文件：" + ex.Message); return id; }

            int zipAt = FindZip(data);
            if (zipAt >= 0)
            {
                string target = Path.Combine(workDir, "sfx-" + Path.GetFileNameWithoutExtension(path));
                try
                {
                    Directory.CreateDirectory(target);
                    using (var ms = new MemoryStream(data, zipAt, data.Length - zipAt))
                    using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
                    {
                        foreach (ZipArchiveEntry e in zip.Entries)
                        {
                            if (string.IsNullOrEmpty(e.Name)) continue;
                            string full = Path.GetFullPath(Path.Combine(target, e.FullName.Replace('/', '\\')));
                            if (!full.StartsWith(Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(full));
                            e.ExtractToFile(full, true);
                        }
                    }
                    id.Extracted = true;
                    id.Root = LocateRoot(target);
                    id.Evidence.Add("在偏移 0x" + zipAt.ToString("X") + " 找到内嵌的 zip（单文件整合包），已解包");
                    Analyze(id, log);
                    return id;
                }
                catch (Exception ex)
                {
                    id.Warnings.Add("内嵌 zip 解包失败：" + ex.Message);
                }
            }

            // ---- 没有内嵌包：它本身可能就是内核主程序（ReVIctory 那种单文件运行时）
            string parent = Path.GetDirectoryName(path) ?? string.Empty;
            id.Root = parent;
            string name = Path.GetFileName(path);
            id.Evidence.Add("这是一个单文件（没有内嵌压缩包），按主程序分析");
            ScoreFamilies(id, parent, new[] { name });
            if (!id.Known)
            {
                Heuristic(id, parent, new[] { name }, data);
                id.NeedsDeeper = true;
                id.Warnings.Add("经验库里没有完全对应的家族。要更确定，可以点「联网解析」或「.NET 反射」。");
            }
            return id;
        }

        /// <summary>包里常常多一层目录：找到真正含主程序的那一层。</summary>
        private static string LocateRoot(string dir)
        {
            try
            {
                if (LooksLikeCoreRoot(dir)) return dir;
                string[] subs = Directory.GetDirectories(dir);
                if (subs.Length == 1 && LooksLikeCoreRoot(subs[0])) return subs[0];
                foreach (string sub in subs)
                    if (LooksLikeCoreRoot(sub)) return sub;
            }
            catch (Exception) { }
            return dir;
        }

        private static bool LooksLikeCoreRoot(string dir)
        {
            foreach (CoreFamily f in CoreKnowledge.All)
                foreach (string rel in f.ProgramRels)
                {
                    try { if (File.Exists(Path.Combine(dir, rel.Replace('/', '\\')))) return true; }
                    catch (Exception) { }
                }
            foreach (string name in new[] { "build-info.json", "BUILD.txt", "VERSION", "version.txt", ".jaxe-root", ".victory-root" })
            {
                try { if (File.Exists(Path.Combine(dir, name))) return true; }
                catch (Exception) { }
            }
            try
            {
                // 有 bin\ 目录也基本可以确定
                if (Directory.Exists(Path.Combine(dir, "bin"))) return true;
            }
            catch (Exception) { }
            return false;
        }

        // ================================================================ 主分析

        private static void Analyze(CoreIdentity id, Action<string> log)
        {
            string root = id.Root;
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                id.Warnings.Add("没有可分析的目录。");
                return;
            }

            // 收集顶层 exe 名字（限制数量，避免大目录卡住）
            var exes = new List<string>();
            try
            {
                foreach (string f in Directory.GetFiles(root, "*.exe", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(root.Length).TrimStart('\\', '/');
                    exes.Add(rel);
                    if (exes.Count >= 400) break;
                }
            }
            catch (Exception) { }

            ScoreFamilies(id, root, exes.ToArray());

            // 读主程序做字符串分析
            string program = ResolveProgram(root, id.ProgramRel);
            byte[] data = null;
            if (!string.IsNullOrEmpty(program) && File.Exists(program))
            {
                try { data = File.ReadAllBytes(program); }
                catch (Exception) { }
            }

            if (!id.Known)
            {
                Heuristic(id, root, exes.ToArray(), data);
                id.NeedsDeeper = id.Confidence < 70;
            }
            else if (data != null)
            {
                // 已知家族也补一遍字符串，验证前缀和收尾参数
                VerifyKnown(id, data);
            }

            ReadVersion(id, root, program);
            if (string.IsNullOrEmpty(id.Version)) id.Version = "未知版本";
            if (string.IsNullOrEmpty(id.Title)) id.Title = Path.GetFileName(root);

            if (log != null) log("识别：" + (id.Known ? id.Title : "未知内核") + "（" + id.Confidence + "%）");
        }

        // ================================================================ ① 经验库打分

        private static void ScoreFamilies(CoreIdentity id, string root, string[] exes)
        {
            CoreFamily best = null;
            int bestScore = 0;
            var bestEvidence = new List<string>();

            // 哪些标记是「只有一个家族认」的：这种标记命中了，基本就锁死家族了
            // （否则 Nerr 这种和 LARP 共用 bin\larp.exe 的变体会被 LARP 的大票数淹掉）
            var markerOwners = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (CoreFamily fam in CoreKnowledge.All)
                foreach (string rel in fam.Markers)
                {
                    string k = rel.Replace('/', '\\');
                    int n;
                    markerOwners.TryGetValue(k, out n);
                    markerOwners[k] = n + 1;
                }

            foreach (CoreFamily f in CoreKnowledge.All)
            {
                int score = 0;
                int exclHits = 0;
                var ev = new List<string>();

                foreach (string rel in f.Markers)
                {
                    try
                    {
                        string k = rel.Replace('/', '\\');
                        string p = Path.Combine(root, k);
                        if (File.Exists(p))
                        {
                            score += 14;
                            ev.Add("有文件 " + rel);
                            int owners;
                            markerOwners.TryGetValue(k, out owners);
                            if (owners == 1)
                            {
                                score += 30;
                                exclHits++;
                                ev.Add("这是「" + f.Title + "」独有的标记");
                            }
                        }
                        else if (Directory.Exists(p)) { score += 10; ev.Add("有目录 " + rel); }
                    }
                    catch (Exception) { }
                }

                foreach (string rel in f.ProgramRels)
                {
                    try
                    {
                        if (File.Exists(Path.Combine(root, rel.Replace('/', '\\'))))
                        {
                            score += 22;
                            ev.Add("主程序 " + rel + " 在");
                            break;
                        }
                    }
                    catch (Exception) { }
                }

                foreach (string e in exes)
                {
                    string file = Path.GetFileName(e);
                    foreach (string rel in f.ProgramRels)
                    {
                        if (string.Equals(file, Path.GetFileName(rel), StringComparison.OrdinalIgnoreCase))
                        {
                            score += 12;
                            ev.Add("扫到可执行文件 " + e);
                            break;
                        }
                    }
                }

                // 变体优先：目录里出现了只属于这个变体的「身份证」文件，那它就是变体，不是母家族。
                // （Nerr 和 LARP 共用 bin\larp.exe / configure.cmd，光靠票数会被 LARP 淹掉；
                //   但官方 LARP 包里也带 bin\mfg\MFGUnlocker.dll，所以身份证必须挑真正独有的文件）
                if (!string.IsNullOrEmpty(f.BaseFamilyId))
                {
                    int idHits = 0;
                    foreach (string rel in f.IdMarkers)
                    {
                        try
                        {
                            if (File.Exists(Path.Combine(root, rel.Replace('/', '\\')))) idHits++;
                        }
                        catch (Exception) { }
                    }
                    if (idHits > 0)
                    {
                        score += 200 + idHits * 40;
                        ev.Add("命中 " + idHits + " 个只属于这个变体的文件，按变体判定");
                    }
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = f;
                    bestEvidence = ev;
                }
            }

            if (best != null && bestScore >= KnownThreshold)
            {
                id.FamilyId = best.Id;
                id.BuiltInId = best.BuiltInId;
                id.Title = best.Title;
                id.Vendor = best.Vendor;
                id.About = best.About;
                id.License = best.License;
                id.HomeUrl = best.HomeUrls.Length > 0 ? best.HomeUrls[0] : string.Empty;
                id.ProgramRel = best.ProgramRels.Length > 0 ? best.ProgramRels[0] : string.Empty;
                id.EnvPrefix = best.EnvPrefixes.Length > 0 ? best.EnvPrefixes[0] : "LARP_";
                id.RunVerb = best.RunVerb;
                id.MidArgs = (string[])best.MidArgs.Clone();
                id.Tail = (string[])best.Tail.Clone();
                id.ConfigFiles = (string[])best.ConfigNames.Clone();
                id.DataRel = best.DataRel;
                // 有的整合包把 data\ 放在 runtime\ 下面（Nerr v5 就是）：声明的位置不存在、runtime\data\ 存在时按实际的来，
                // 不然装完会在内核根下多建一个没人用的 data\ 联接，真正的存档目录反而没接到共用目录。
                try
                {
                    if (!Directory.Exists(Path.Combine(root, id.DataRel.Replace('/', '\\'))) &&
                        Directory.Exists(Path.Combine(root, "runtime", "data")))
                        id.DataRel = "runtime/data";
                }
                catch (Exception) { }
                id.CacheRel = best.CacheRel;
                id.LogsRel = best.LogsRel;
                id.CanDirectLaunch = best.CanDirectLaunch;
                id.Needs = (string[])best.Needs.Clone();
                id.Confidence = Math.Min(96, 50 + bestScore / 2);
                id.Evidence.Add("内置经验命中「" + best.Title + "」，得分 " + bestScore);
                foreach (string e in bestEvidence) id.Evidence.Add(e);
            }
            else if (best != null && bestScore > 0)
            {
                id.Evidence.Add("最像「" + best.Title + "」，但只有 " + bestScore + " 分，不足以认定");
                id.Confidence = Math.Max(id.Confidence, Math.Min(40, bestScore));
            }
        }

        private static void GuessFromName(CoreIdentity id, string fileName)
        {
            string low = fileName.ToLowerInvariant();
            foreach (CoreFamily f in CoreKnowledge.All)
            {
                foreach (string rel in f.ProgramRels)
                {
                    string n = Path.GetFileNameWithoutExtension(rel).ToLowerInvariant();
                    if (n.Length > 2 && low.Contains(n))
                    {
                        id.FamilyId = f.Id;
                        id.BuiltInId = f.BuiltInId;
                        id.Title = f.Title;
                        id.Confidence = 45;
                        id.EnvPrefix = f.EnvPrefixes.Length > 0 ? f.EnvPrefixes[0] : "LARP_";
                        id.Evidence.Add("文件名里带「" + n + "」，像 " + f.Title);
                        return;
                    }
                }
            }
        }

        // ================================================================ ② 离线启发式

        private static void Heuristic(CoreIdentity id, string root, string[] exes, byte[] programData)
        {
            // ---- 主程序：优先根目录 / bin 下的最大 exe
            if (string.IsNullOrEmpty(id.ProgramRel))
            {
                string pick = PickProgram(root, exes);
                if (!string.IsNullOrEmpty(pick))
                {
                    id.ProgramRel = pick;
                    id.Evidence.Add("按体积和位置挑出主程序：" + pick);
                }
            }

            // ---- 目录结构
            try
            {
                if (Directory.Exists(Path.Combine(root, "data"))) id.Evidence.Add("有 data\\ 目录（存档 / 设置）");
                if (Directory.Exists(Path.Combine(root, "cache"))) id.Evidence.Add("有 cache\\ 目录（着色器缓存）");
                if (Directory.Exists(Path.Combine(root, "mods"))) id.Evidence.Add("有 mods\\ 目录");
            }
            catch (Exception) { }

            // ---- 配置文件
            var cfg = new List<string>();
            try
            {
                foreach (string f in Directory.GetFiles(root, "*.*", SearchOption.TopDirectoryOnly))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".ini" && ext != ".toml" && ext != ".cfg" && ext != ".json") continue;
                    string n = Path.GetFileName(f);
                    if (n.EndsWith(".example.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    if (n.EndsWith(".example.toml", StringComparison.OrdinalIgnoreCase)) continue;
                    cfg.Add(n);
                }
            }
            catch (Exception) { }
            if (cfg.Count > 0)
            {
                id.ConfigFiles = cfg.ToArray();
                id.Evidence.Add("根目录有配置文件：" + string.Join("、", cfg.ToArray()));
            }

            // ---- 主程序字符串
            if (programData == null)
            {
                id.Confidence = Math.Max(id.Confidence, 35);
                id.Warnings.Add("没有主程序可读，只能靠目录结构判断。");
                return;
            }

            List<string> ascii = ExtractStrings(programData, 120000);

            // 环境变量前缀
            string prefix = InferPrefix(ascii);
            if (!string.IsNullOrEmpty(prefix))
            {
                id.EnvPrefix = prefix;
                id.Evidence.Add("主程序里扫到 " + prefix + "* 系列环境变量");
                id.Confidence = Math.Max(id.Confidence, 60);
            }

            // 命令行动词
            foreach (string verb in CoreKnowledge.RunVerbs)
            {
                if (ContainsWord(ascii, verb))
                {
                    id.RunVerb = verb;
                    id.Evidence.Add("主程序里有子命令「" + verb + "」");
                    break;
                }
            }

            // 收尾参数
            var tail = new List<string>();
            foreach (string hint in CoreKnowledge.TailHints)
                if (ContainsWord(ascii, hint)) tail.Add(hint);
            if (tail.Count > 0)
            {
                var full = new List<string> { "--" };
                full.AddRange(tail);
                id.Tail = full.ToArray();
                id.Evidence.Add("主程序里有收尾参数：" + string.Join(" ", tail.ToArray()));
            }
            else if (!ContainsWord(ascii, "--execute"))
            {
                id.Tail = new string[0];
                id.Evidence.Add("主程序里没扫到 -skipToIIS 之类的收尾参数，按不加处理");
            }

            // 是否支持 --execute
            if (ContainsWord(ascii, "--execute")) id.Evidence.Add("主程序支持 --execute（可以直接由启动器代起）");
            else
            {
                id.CanDirectLaunch = false;
                id.Warnings.Add("主程序里没扫到 --execute，启动器可能不能代起它，只能用它自带的启动器。");
            }

            // 游戏内菜单键
            foreach (string key in new[] { "F1", "F2", "F5", "F6", "F9", "F10", "Insert" })
                if (ContainsWord(ascii, key)) { id.Evidence.Add("主程序里提到 " + key + "（可能是游戏内菜单键）"); break; }

            if (id.Confidence < 40) id.Confidence = 40;
        }

        /// <summary>已知家族也用字符串复核一遍，避免经验过期。</summary>
        private static void VerifyKnown(CoreIdentity id, byte[] data)
        {
            try
            {
                List<string> ascii = ExtractStrings(data, 80000);
                string prefix = InferPrefix(ascii);
                if (!string.IsNullOrEmpty(prefix) &&
                    !string.Equals(prefix, id.EnvPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    id.Evidence.Add("主程序里实际的前缀是 " + prefix + "（经验库里写的是 " + id.EnvPrefix + "），以实际为准");
                    id.EnvPrefix = prefix;
                }
                foreach (string hint in CoreKnowledge.TailHints)
                    if (ContainsWord(ascii, hint))
                    {
                        var full = new List<string> { "--" };
                        foreach (string h in CoreKnowledge.TailHints)
                            if (ContainsWord(ascii, h)) full.Add(h);
                        if (!SameArray(full.ToArray(), id.Tail))
                        {
                            id.Evidence.Add("主程序里实际扫到的收尾参数：" + string.Join(" ", full.ToArray()));
                            id.Tail = full.ToArray();
                        }
                        break;
                    }
            }
            catch (Exception) { }
        }

        private static bool SameArray(string[] a, string[] b)
        {
            if (a == null || b == null) return a == b;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        private static string PickProgram(string root, string[] exes)
        {
            string best = null;
            long bestSize = -1;
            foreach (string rel in exes)
            {
                try
                {
                    string low = rel.ToLowerInvariant();
                    if (low.Contains("launcher") || low.Contains("uninstall") || low.Contains("setup") ||
                        low.Contains("preview") || low.Contains("updater") || low.Contains("crash"))
                        continue;
                    string full = Path.Combine(root, rel.Replace('/', '\\'));
                    long size = new FileInfo(full).Length;
                    // 根目录和 bin 下的优先
                    int depth = rel.Split('\\', '/').Length;
                    long score = size - (depth - 1) * 40L * 1024 * 1024;
                    if (score > bestSize) { bestSize = score; best = rel; }
                }
                catch (Exception) { }
            }
            return best;
        }

        private static string ResolveProgram(string root, string programRel)
        {
            if (!string.IsNullOrEmpty(programRel))
            {
                string p = Path.Combine(root, programRel.Replace('/', '\\'));
                if (File.Exists(p)) return p;
            }
            foreach (CoreFamily f in CoreKnowledge.All)
                foreach (string rel in f.ProgramRels)
                {
                    string p = Path.Combine(root, rel.Replace('/', '\\'));
                    if (File.Exists(p)) return p;
                }
            return null;
        }

        // ================================================================ 版本

        private static void ReadVersion(CoreIdentity id, string root, string program)
        {
            foreach (string name in CoreKnowledge.VersionFiles)
            {
                try
                {
                    string p = Path.Combine(root, name.Replace('/', '\\'));
                    if (!File.Exists(p)) continue;
                    string text = File.ReadAllText(p);

                    if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    {
                        Match m = Regex.Match(text, "\"(?:version|Version|tag|release)\"\\s*:\\s*\"([^\"]+)\"");
                        if (m.Success) { id.Version = m.Groups[1].Value; id.Evidence.Add("从 " + name + " 读到版本"); return; }
                        // 没有版本号但有构建时间（bogdy 的 build-info.json）：用构建日期当版本，比「未知」有用
                        Match b = Regex.Match(text, "\"built\"\\s*:\\s*\"([^\"]+)\"");
                        if (b.Success)
                        {
                            string v = b.Groups[1].Value;
                            int t = v.IndexOf('T');
                            id.Version = (t > 0 ? v.Substring(0, t) : v) + " 构建";
                            id.Evidence.Add("从 " + name + " 读到构建时间");
                            // 不 return：后面可能还有真版本号，或者启动器安装时记下的版本号
                            continue;
                        }
                        Match c = Regex.Match(text, "\"(?:build|commit)\"\\s*:\\s*\"([^\"]+)\"");
                        if (c.Success) { id.Version = c.Groups[1].Value; id.Evidence.Add("从 " + name + " 读到版本"); return; }
                        continue;
                    }

                    // BUILD.txt / RELEASE.txt 是说明文，第一行不是版本号：先在整份文本里找 tag / v1.2.3
                    bool prose = name.IndexOf("BUILD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 name.IndexOf("RELEASE", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (prose)
                    {
                        Match tg = Regex.Match(text, @"\btag\s+([A-Za-z0-9][\w\.\-]{1,30})");
                        if (tg.Success) { id.Version = tg.Groups[1].Value; id.Evidence.Add("从 " + name + " 读到 tag"); return; }
                        Match vv = Regex.Match(text, @"\bv(\d+\.\d+(?:\.\d+)?(?:-[A-Za-z0-9\.\-]+)?)");
                        if (vv.Success) { id.Version = "v" + vv.Groups[1].Value; id.Evidence.Add("从 " + name + " 读到版本"); return; }
                    }

                    foreach (string line in text.Split('\n'))
                    {
                        string t = line.Trim();
                        if (t.Length == 0) continue;
                        id.Version = t.Length > 80 ? t.Substring(0, 80) : t;
                        id.Evidence.Add("从 " + name + " 读到版本");
                        return;
                    }
                }
                catch (Exception) { }
            }

            if (!string.IsNullOrEmpty(program) && File.Exists(program))
            {
                try
                {
                    System.Diagnostics.FileVersionInfo fv = System.Diagnostics.FileVersionInfo.GetVersionInfo(program);
                    if (!string.IsNullOrEmpty(fv.ProductVersion)) { id.Version = "v" + fv.ProductVersion; return; }
                    if (!string.IsNullOrEmpty(fv.FileVersion)) { id.Version = "v" + fv.FileVersion; return; }
                }
                catch (Exception) { }

                // 版本资源也没有：直接在主程序里找「<内核名> v<版本号>」这种字符串
                if (string.IsNullOrEmpty(id.Version)) ReadVersionFromBinary(id, program);
            }

            // 退回用目录名里的版本号
            if (string.IsNullOrEmpty(id.Version))
            {
                try
                {
                    Match m = Regex.Match(Path.GetFileName(root), @"v?\d[\d\.\-]{2,}");
                    if (m.Success) id.Version = m.Value;
                }
                catch (Exception) { }
            }

            // 最后退回到启动器安装时记下的版本（.core-id.txt 里的 version = ...）。
            // 包里只有构建时间（bogdy 的 build-info.json）时，也优先用启动器记下的版本号。
            if (string.IsNullOrEmpty(id.Version) || id.Version == "未知版本" ||
                id.Version.EndsWith("构建", StringComparison.Ordinal))
            {
                try
                {
                    string marker = Path.Combine(root, CoreInstaller.MarkerName);
                    if (File.Exists(marker))
                    {
                        foreach (string line in File.ReadAllLines(marker))
                        {
                            string t = line.Trim();
                            if (!t.StartsWith("version", StringComparison.OrdinalIgnoreCase)) continue;
                            int eq = t.IndexOf('=');
                            if (eq <= 0) break;
                            string v = t.Substring(eq + 1).Trim();
                            if (v.Length > 0)
                            {
                                id.Version = v;
                                id.Evidence.Add("用启动器安装时记下的版本");
                            }
                            break;
                        }
                    }
                }
                catch (Exception) { }
            }
        }

        /// <summary>
        /// 主程序里没有版本资源也没有版本文件时，直接在二进制里找「&lt;内核名&gt; v&lt;版本号&gt;」。
        /// ReVIctory 这类单文件内核的版本号只存在于 exe 里，只能这么拿。
        /// </summary>
        private static void ReadVersionFromBinary(CoreIdentity id, string program)
        {
            try
            {
                var fi = new FileInfo(program);
                if (!fi.Exists || fi.Length > 400L * 1024 * 1024) return;
                string text = Encoding.ASCII.GetString(File.ReadAllBytes(program));

                var names = new List<string>();
                if (!string.IsNullOrEmpty(id.Title)) names.Add(id.Title);
                if (!string.IsNullOrEmpty(id.ProgramRel)) names.Add(Path.GetFileNameWithoutExtension(id.ProgramRel));

                foreach (string raw in names)
                {
                    string key = raw;
                    int cut = key.IndexOf('（'); if (cut > 0) key = key.Substring(0, cut);
                    cut = key.IndexOf('('); if (cut > 0) key = key.Substring(0, cut);
                    key = key.Trim();
                    if (key.Length < 3) continue;

                    Match m = Regex.Match(text,
                        Regex.Escape(key) + @"\s*v(\d+\.\d+(?:\.\d+)?(?:-[A-Za-z0-9\.\-]+)?)",
                        RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        id.Version = "v" + m.Groups[1].Value;
                        id.Evidence.Add("从主程序里读到版本");
                        return;
                    }
                }
            }
            catch (Exception) { }
        }

        // ================================================================ 字符串

        private static List<string> ExtractStrings(byte[] d, int cap)
        {
            var list = new List<string>();
            var sb = new StringBuilder();
            for (int i = 0; i < d.Length; i++)
            {
                byte b = d[i];
                if (b >= 0x20 && b < 0x7F) { sb.Append((char)b); continue; }
                if (sb.Length >= 5) list.Add(sb.ToString());
                sb.Length = 0;
                if (list.Count >= cap) break;
            }
            if (sb.Length >= 5) list.Add(sb.ToString());
            return list;
        }

        private static bool ContainsWord(List<string> strings, string word)
        {
            foreach (string s in strings)
                if (string.Equals(s, word, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>从字符串里反推环境变量前缀。</summary>
        private static string InferPrefix(List<string> strings)
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (string known in CoreKnowledge.KnownPrefixes)
            {
                foreach (string s in strings)
                    if (s.StartsWith(known, StringComparison.OrdinalIgnoreCase)) { counts[known] = Get(counts, known) + 1; break; }
            }

            var envRe = new Regex(@"^([A-Z][A-Z0-9]{2,14})_([A-Z][A-Z0-9_]{3,30})$");
            foreach (string s in strings)
            {
                Match m = envRe.Match(s);
                if (!m.Success) continue;
                string suffix = m.Groups[2].Value;
                bool hint = false;
                foreach (string h in CoreKnowledge.EnvSuffixHints)
                    if (string.Equals(suffix, h, StringComparison.OrdinalIgnoreCase)) { hint = true; break; }
                if (!hint) continue;
                string prefix = m.Groups[1].Value + "_";
                counts[prefix] = Get(counts, prefix) + 3;
            }

            string best = null;
            int bestCount = 0;
            foreach (KeyValuePair<string, int> kv in counts)
                if (kv.Value > bestCount) { bestCount = kv.Value; best = kv.Key; }
            return bestCount >= 2 ? best : null;
        }

        private static int Get(Dictionary<string, int> d, string k)
        {
            int v;
            return d.TryGetValue(k, out v) ? v : 0;
        }

        private static int FindZip(byte[] d)
        {
            for (int i = 0; i + 30 < d.Length; i++)
            {
                if (d[i] == 'P' && d[i + 1] == 'K' && d[i + 2] == 3 && d[i + 3] == 4)
                {
                    int nameLen = BitConverter.ToUInt16(d, i + 26);
                    if (nameLen <= 0 || nameLen > 512) continue;
                    return i;
                }
            }
            return -1;
        }
    }
}
