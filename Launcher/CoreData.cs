using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 启动器自己的数据布局。
    ///
    /// 结论（实测五个内核的主程序 + 各自的官方启动脚本）：
    /// 每个内核都用 &lt;前缀&gt;_DATA_DIR 指向「游戏存档 + 游戏设置」那一个目录 ——
    /// LARP 的 launch.ps1 注释写得很直白：「The shader cache, the game's saves and settings, and the log
    /// stay there too: cache\, data\」；bogdy 的 PLAY_AMD.ps1 也把 data 叫「The saves and the F1 menu's
    /// settings file」。所以这两样跟内核无关，**可以全内核共用一个目录**。
    ///
    /// 布局（都在启动器根目录下）：
    ///   gamedata\                 真实目录，存档 + 游戏设置共用，不分内核
    ///   coresettings\&lt;内核名&gt;\        该内核自己的全部设置文件（副本），分内核
    ///   缓存\&lt;内核名&gt;\            着色器缓存，分内核（各内核的管线缓存格式不同，混用会出事）
    ///   日志\&lt;内核名&gt;\
    ///
    /// 内核目录里的 data\ 一律换成指向 gamedata\ 的目录联接：这样不管是用启动器起游戏、
    /// 还是用户自己双击内核自带的脚本，读到的都是同一份存档和游戏设置。
    /// </summary>
    internal static class CoreData
    {
        public const string GameDataDirName = "gamedata";
        public const string CoreSettingsDirName = "coresettings";

        // ================================================================ 路径

        public static string GameDataRoot(AppPaths paths)
        {
            return Path.Combine(paths.ExeDir, GameDataDirName);
        }

        public static string TitleDir(AppPaths paths)
        {
            return Path.Combine(GameDataRoot(paths), AppPaths.TitleId);
        }

        public static string SavesDir(AppPaths paths)
        {
            return Path.Combine(TitleDir(paths), "saves");
        }

        /// <summary>游戏自己的图形设置（22 KB 那个）。</summary>
        public static string GameSettingsIni(AppPaths paths)
        {
            return Path.Combine(TitleDir(paths), "settings.ini");
        }

        /// <summary>游戏自己的 settings.xml（storage 下面那个）。</summary>
        public static string GameSettingsXml(AppPaths paths)
        {
            return Path.Combine(TitleDir(paths), "storage", "settings", "settings.xml");
        }

        public static string CoreSettingsRoot(AppPaths paths)
        {
            return Path.Combine(paths.ExeDir, CoreSettingsDirName);
        }

        public static string CoreSettingsDir(AppPaths paths, string coreId)
        {
            return Path.Combine(CoreSettingsRoot(paths), Fs.SafeName(coreId ?? "larp"));
        }

        public static bool IsJunction(string path)
        {
            try
            {
                if (!Directory.Exists(path)) return false;
                return (new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 路径本身是不是一个重解析点，不管它指向的目标还在不在。
        /// 共用目录被改名之后，各内核的 data\ 联接就断了：Directory.Exists 会返回 false，
        /// 但那个重解析点还在，不先摘掉的话后面建联接一定失败。
        /// </summary>
        public static bool IsReparsePoint(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return false;
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 删一个目录，但**绝不跟着联接进去删**。
        /// 内核目录里的 data\ 和 mods\ 都是联接：普通的 Directory.Delete(path, true) 在
        /// .NET Framework 下会把联接那头的共用游戏数据 / 整个模组库一起删掉，
        /// 这里先摘掉联接（只删联接本身，不动目标），再删剩下的真目录。
        /// </summary>
        public static bool SafeDeleteDirectory(string path)
        {
            if (string.IsNullOrEmpty(path)) return true;
            try
            {
                if (!Directory.Exists(path)) return true;
                UnlinkJunctions(path);
                Directory.Delete(path, true);
                return true;
            }
            catch (Exception)
            {
                // 有进程占用之类：能删多少删多少
                try { UnlinkJunctions(path); } catch (Exception) { }
                try { Directory.Delete(path, true); } catch (Exception) { return false; }
                return true;
            }
        }

        private static void UnlinkJunctions(string dir)
        {
            try
            {
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    if (IsJunction(sub))
                    {
                        // 只删联接本身：recursive 必须为 false，否则会钻进去删目标
                        try { Directory.Delete(sub, false); } catch (Exception) { }
                    }
                    else UnlinkJunctions(sub);
                }
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 联接是不是指向共用游戏数据目录。
        /// .NET Framework 没有 DirectoryInfo.LinkTarget，所以用标记文件判断：
        /// 共用目录里有一个 .shared-game-data 标记，联接过去之后这个文件就跟着出现了。
        /// </summary>
        public static bool PointsAtShared(string linkPath, string sharedRoot)
        {
            try
            {
                if (!IsJunction(linkPath)) return false;
                if (!File.Exists(Path.Combine(sharedRoot, MarkerFile))) return false;
                return File.Exists(Path.Combine(linkPath, MarkerFile));
            }
            catch (Exception) { return false; }
        }

        private const string MarkerFile = ".shared-game-data";

        // ================================================================ 共用游戏数据

        public sealed class LinkResult
        {
            public bool Ok;
            public string Message = string.Empty;
            public readonly List<string> Steps = new List<string>();
        }

        /// <summary>
        /// 把一个内核的 data\ 接到共用的 gamedata\ 上。
        /// 内核自带的 data\ 里有东西时先并进共用目录（只补缺的，不覆盖共用目录里已有的），
        /// 确认无误之后再把内核的 data\ 换成联接。
        /// </summary>
        public static LinkResult LinkGameData(AppPaths paths, string coreDir, string dataRel)
        {
            var res = new LinkResult();
            if (string.IsNullOrEmpty(coreDir) || !Directory.Exists(coreDir))
            {
                res.Message = "内核目录不存在：" + (coreDir ?? "（空）");
                return res;
            }

            string shared = GameDataRoot(paths);
            try
            {
                if (!Directory.Exists(shared)) Directory.CreateDirectory(shared);
                string marker = Path.Combine(shared, MarkerFile);
                if (!File.Exists(marker))
                    File.WriteAllText(marker, "这个目录是「豆姐SuperGTA启动器」所有内核共用的游戏数据（存档 + 游戏设置）。\r\n" +
                                            "各内核目录下的 data\\ 都是指向这里的联接，请不要单独删除。\r\n");
            }
            catch (Exception ex)
            {
                res.Message = "建不了共用游戏数据目录：" + ex.Message;
                return res;
            }

            // 一个内核可能有不止一个「data」位置：
            //   · 内核根下的 data\（实测 larp-amd 的真实存档就在这儿，也是 AppPaths 认的那个）
            //   · CoreDef.DataRel（官方包解压出来可能多一层 Larp\data\）
            // 两个都接上，哪边有东西就用哪边做合并来源。
            var targets = new List<string>();
            string rootData = Path.Combine(coreDir, "data");
            string relData = string.IsNullOrEmpty(dataRel)
                ? rootData
                : Path.Combine(coreDir, dataRel.Replace('/', '\\'));
            if (!SamePathSimple(rootData, relData)) { targets.Add(rootData); targets.Add(relData); }
            else targets.Add(rootData);

            int okCount = 0;
            var notes = new List<string>();
            foreach (string dataDir in targets)
            {
                // 断掉的联接（共用目录改名 / 挪走之后）：Directory.Exists 是 false，但重解析点还在。
                if (!Directory.Exists(dataDir) && IsReparsePoint(dataDir))
                {
                    try
                    {
                        Directory.Delete(dataDir, false);
                        res.Steps.Add(Path.GetFileName(dataDir) + "\\ 原来的联接已失效，已摘掉。");
                    }
                    catch (Exception ex)
                    {
                        res.Steps.Add(Path.GetFileName(dataDir) + "\\ 的失效联接摘不掉：" + ex.Message);
                    }
                }
                if (!Directory.Exists(dataDir)) continue;
                LinkResult one = LinkOne(paths, dataDir, shared, coreDir);
                notes.Add(one.Message);
                foreach (string s in one.Steps) res.Steps.Add(s);
                if (one.Ok) okCount++;
            }

            if (okCount == 0)
            {
                // 一个 data 都没有：给根下建一个联接，内核自己要用的时候直接就能落到共用目录
                if (CoreInstaller.CreateJunction(rootData, shared))
                {
                    res.Ok = true;
                    res.Message = "data\\ 已接到共用游戏数据目录。";
                    res.Steps.Add("data\\ → " + shared);
                }
                else
                {
                    res.Message = "建不了目录联接（" + rootData + " → " + shared + "）。";
                }
                return res;
            }

            res.Ok = true;
            res.Message = string.Join("；", notes.ToArray());
            return res;
        }

        private static bool SamePathSimple(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return false; }
        }

        private static LinkResult LinkOne(AppPaths paths, string dataDir, string shared, string coreDir)
        {
            var res = new LinkResult();
            string rel = dataDir.StartsWith(coreDir, StringComparison.OrdinalIgnoreCase)
                ? dataDir.Substring(coreDir.Length).TrimStart('\\', '/')
                : Path.GetFileName(dataDir);

            // 已经是联接了：只要它指对了地方就行
            if (IsJunction(dataDir))
            {
                if (PointsAtShared(dataDir, shared))
                {
                    res.Ok = true;
                    res.Message = rel + "\\ 已经是共用的游戏数据目录了。";
                    return res;
                }
                try { Directory.Delete(dataDir, false); } catch (Exception) { }
            }

            // ---- 内核自带的 data\ 里有东西：并进共用目录
            if (Directory.Exists(dataDir))
            {
                int merged = 0, skipped = 0;
                try { MergeInto(dataDir, shared, ref merged, ref skipped); }
                catch (Exception ex)
                {
                    res.Message = "合并内核自带的 " + rel + "\\ 时出错：" + ex.Message;
                    return res;
                }
                if (merged > 0) res.Steps.Add(rel + "\\ 里有 " + merged + " 项并进了共用游戏数据目录" +
                                                (skipped > 0 ? "（" + skipped + " 项共用目录里已有，没覆盖）" : ""));
                try { CoreData.SafeDeleteDirectory(dataDir); }
                catch (Exception ex)
                {
                    res.Message = "内核自带的 " + rel + "\\ 删不掉（可能有进程占用）：" + ex.Message;
                    return res;
                }
            }

            if (!CoreInstaller.CreateJunction(dataDir, shared))
            {
                // 联接建不了（权限 / 跨卷 / 被占用）：退回给这个内核单独建一个空 data\，
                // 至少不会让内核因为目录没了而起不来。
                try { Directory.CreateDirectory(dataDir); } catch (Exception) { }
                res.Message = rel + "\\ 建不了联接，已退回这个内核各用各的。";
                return res;
            }

            res.Ok = true;
            res.Message = rel + "\\ 已接到共用游戏数据目录。";
            res.Steps.Add(rel + "\\ → " + shared);
            return res;
        }

        /// <summary>把 src 里「dst 还没有」的东西补过去，不覆盖 dst 已有的。</summary>
        private static void MergeInto(string src, string dst, ref int merged, ref int skipped)
        {
            Directory.CreateDirectory(dst);
            foreach (string entry in Directory.GetFileSystemEntries(src))
            {
                string name = Path.GetFileName(entry);
                string target = Path.Combine(dst, name);

                if (Directory.Exists(entry))
                {
                    if (IsJunction(entry)) { skipped++; continue; }
                    if (Directory.Exists(target) || File.Exists(target)) { skipped++; continue; }
                    Directory.CreateDirectory(target);
                    MergeInto(entry, target, ref merged, ref skipped);
                    merged++;
                }
                else
                {
                    if (File.Exists(target)) { skipped++; continue; }
                    File.Copy(entry, target, false);
                    merged++;
                }
            }
        }

        /// <summary>
        /// 一次性迁移：把现在还散在各内核目录里的 data\ 收拢到共用目录，并给每个内核接上联接。
        /// 幂等，随时可以重复跑。
        /// </summary>
        public static LinkResult MigrateAll(AppPaths paths, IEnumerable<InstalledCore> cores)
        {
            var res = new LinkResult();
            string shared = GameDataRoot(paths);

            // 先备份一份再说：这一步动的是真实存档
            try
            {
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                string zip = Path.Combine(paths.BackupsRoot, "gamedata", "gamedata-" + stamp + ".zip");
                if (BackupGameData(paths, zip))
                    res.Steps.Add("迁移前先备份了一份游戏数据：" + zip);
            }
            catch (Exception) { }

            foreach (InstalledCore c in cores)
            {
                if (string.IsNullOrEmpty(c.Root) || !Directory.Exists(c.Root)) continue;
                string rel = string.IsNullOrEmpty(c.Def.DataRel) ? "data" : c.Def.DataRel;
                LinkResult one = LinkGameData(paths, c.Root, rel);
                if (one.Ok) res.Steps.Add(c.Def.Title + "：" + one.Message);
                else res.Steps.Add(c.Def.Title + "：没接上 —— " + one.Message);
            }

            res.Ok = true;
            res.Message = "游戏数据已收拢到 " + shared;
            return res;
        }

        // ================================================================ 内核设置（分内核）

        /// <summary>
        /// 这个内核「自己的全部设置」都有哪些（相对内核目录）。
        /// 先按内置经验列，再扫根目录下所有 ini / toml / cfg / json 兜底。
        /// </summary>
        public static List<string> CoreSettingsFiles(InstalledCore core)
        {
            var list = new List<string>();
            if (core == null || string.IsNullOrEmpty(core.Root)) return list;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string> add = rel =>
            {
                if (string.IsNullOrEmpty(rel)) return;
                string r = rel.Replace('/', '\\');
                if (seen.Add(r)) list.Add(r);
            };

            foreach (string n in core.Def.ConfigFiles) add(n);

            CoreFamily fam = CoreKnowledge.FindByBuiltIn(core.Def.Id);
            if (fam != null) foreach (string n in fam.ConfigNames) add(n);

            // 内核根目录下的配置文件一律算（options.ini / jaxe.ini / victory.toml / doomsday.toml …）
            try
            {
                foreach (string f in Directory.GetFiles(core.Root))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".ini" || ext == ".toml" || ext == ".cfg" || ext == ".json")
                        add(Path.GetFileName(f));
                }
            }
            catch (Exception) { }

            // 只留真的存在的
            // 共用游戏数据（data\ 已经接到 gamedata\）里的文件不算「这个内核自己的设置」：
            // 收编一份再「下发」回去，会把大家共用的游戏设置 / 存档覆盖成旧快照。
            string dataRel = string.IsNullOrEmpty(core.Def.DataRel) ? "data" : core.Def.DataRel.Replace('/', '\\').TrimEnd('\\');
            var real = new List<string>();
            foreach (string r in list)
            {
                if (!File.Exists(Path.Combine(core.Root, r))) continue;
                string rr = r.Replace('/', '\\');
                bool underData = rr.Equals(dataRel, StringComparison.OrdinalIgnoreCase) ||
                                 rr.StartsWith(dataRel + "\\", StringComparison.OrdinalIgnoreCase) ||
                                 rr.Equals("data", StringComparison.OrdinalIgnoreCase) ||
                                 rr.StartsWith("data\\", StringComparison.OrdinalIgnoreCase);
                if (underData) continue;
                real.Add(r);
            }
            return real;
        }

        public sealed class SettingsResult
        {
            public bool Ok;
            public string Message = string.Empty;
            public readonly List<string> Steps = new List<string>();
        }

        /// <summary>把这个内核现在的设置文件复制进 coresettings\&lt;内核名&gt;\。</summary>
        public static SettingsResult AdoptCoreSettings(AppPaths paths, InstalledCore core)
        {
            var res = new SettingsResult();
            if (core == null || string.IsNullOrEmpty(core.Root) || !Directory.Exists(core.Root))
            {
                res.Message = "这个内核还没安装，没有设置可以收编。";
                return res;
            }

            string dst = CoreSettingsDir(paths, core.Def.Id);
            List<string> files = CoreSettingsFiles(core);
            if (files.Count == 0)
            {
                res.Message = "没找到这个内核的设置文件。";
                return res;
            }

            try
            {
                Directory.CreateDirectory(dst);
                foreach (string rel in files)
                {
                    string src = Path.Combine(core.Root, rel);
                    string outPath = Path.Combine(dst, rel);
                    Fs.EnsureParent(outPath);
                    File.Copy(src, outPath, true);
                    res.Steps.Add(rel);
                }
                res.Ok = true;
                res.Message = "已收编 " + files.Count + " 个设置文件到 " + dst;
            }
            catch (Exception ex)
            {
                res.Message = "收编失败：" + ex.Message;
            }
            return res;
        }

        /// <summary>把 coresettings\&lt;内核名&gt;\ 里的文件写回内核目录。</summary>
        public static SettingsResult PushCoreSettings(AppPaths paths, InstalledCore core)
        {
            var res = new SettingsResult();
            if (core == null || string.IsNullOrEmpty(core.Root) || !Directory.Exists(core.Root))
            {
                res.Message = "这个内核还没安装，没地方下发。";
                return res;
            }

            string src = CoreSettingsDir(paths, core.Def.Id);
            if (!Directory.Exists(src))
            {
                res.Message = "库里还没有「" + core.Def.Title + "」的设置，先点一次收编。";
                return res;
            }

            try
            {
                foreach (string f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(src.Length).TrimStart('\\', '/');
                    string dst = Path.Combine(core.Root, rel);
                    Fs.EnsureParent(dst);
                    File.Copy(f, dst, true);
                    res.Steps.Add(rel);
                }
                res.Ok = true;
                res.Message = "已下发 " + res.Steps.Count + " 个设置文件到 " + core.Root;
            }
            catch (Exception ex)
            {
                res.Message = "下发失败：" + ex.Message;
            }
            return res;
        }

        /// <summary>
        /// 内核设置库里有哪些内核的档案 —— 包括「内核已经不在了，但配置档还留着」的。
        /// </summary>
        public static List<string> ListCoreSettingsIds(AppPaths paths)
        {
            var list = new List<string>();
            try
            {
                string root = CoreSettingsRoot(paths);
                if (!Directory.Exists(root)) return list;
                foreach (string d in Directory.GetDirectories(root))
                    list.Add(Path.GetFileName(d));
            }
            catch (Exception) { }
            return list;
        }

        // ================================================================ 备份 / 恢复

        /// <summary>
        /// 备份一个内核目录。**跳过所有目录联接** —— 内核的 data\ / mods\ 都指向共用目录，
        /// 跟着打包等于把整个模组库和全部存档塞进一个内核的备份里（实测能到 200 MB）。
        /// </summary>
        public static string BackupCoreDir(AppPaths paths, string coreId, string coreDir)
        {
            if (string.IsNullOrEmpty(coreDir) || !Directory.Exists(coreDir)) return null;
            string dir = Path.Combine(paths.BackupsRoot, "cores");
            Fs.EnsureDir(dir);
            string zip = Path.Combine(dir, Fs.SafeName(coreId) + "-" +
                                      DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip");

            using (var fs = new FileStream(zip, FileMode.Create, FileAccess.Write))
            using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                AddTree(za, coreDir, string.Empty);
            }
            return zip;
        }

        /// <summary>往一个 zip 里加一棵目录树，跳过所有联接。给「全部内核一起备份」用。</summary>
        public static void AddTreePublic(ZipArchive za, string dir, string prefix)
        {
            AddTree(za, dir, prefix);
        }

        private static void AddTree(ZipArchive za, string dir, string prefix)        {
            foreach (string f in Directory.GetFiles(dir))
            {
                string name = Path.GetFileName(f);
                string entry = string.IsNullOrEmpty(prefix) ? name : prefix + "/" + name;
                try { za.CreateEntryFromFile(f, entry); } catch (Exception) { }
            }
            foreach (string sub in Directory.GetDirectories(dir))
            {
                // 联接一律不跟：data\ / mods\ 都是共用的，跟着打包会重复且巨大
                if (IsJunction(sub)) continue;
                string name = Path.GetFileName(sub);
                AddTree(za, sub, string.IsNullOrEmpty(prefix) ? name : prefix + "/" + name);
            }
        }

        public static bool BackupGameData(AppPaths paths, string zipPath)
        {
            try
            {
                string shared = GameDataRoot(paths);
                if (!Directory.Exists(shared)) return false;
                Fs.EnsureParent(zipPath);
                using (var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write))
                using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    AddTree(za, shared, string.Empty);
                }
                return true;
            }
            catch (Exception) { return false; }
        }

        public static bool RestoreGameData(AppPaths paths, string zipPath)
        {
            try
            {
                string shared = GameDataRoot(paths);
                if (!File.Exists(zipPath)) return false;
                Directory.CreateDirectory(shared);
                ZipFile.ExtractToDirectory(zipPath, shared);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>备份某个内核的设置库。</summary>
        public static string BackupCoreSettings(AppPaths paths, string coreId)
        {
            string src = CoreSettingsDir(paths, coreId);
            if (!Directory.Exists(src)) return null;
            string dir = Path.Combine(paths.BackupsRoot, "core-settings");
            Fs.EnsureDir(dir);
            string zip = Path.Combine(dir, Fs.SafeName(coreId) + "-" +
                                      DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip");
            using (var fs = new FileStream(zip, FileMode.Create, FileAccess.Write))
            using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                AddTree(za, src, string.Empty);
            }
            return zip;
        }

        public static bool RestoreCoreSettings(AppPaths paths, string coreId, string zipPath)
        {
            try
            {
                string dst = CoreSettingsDir(paths, coreId);
                if (!File.Exists(zipPath)) return false;
                if (Directory.Exists(dst)) Directory.Delete(dst, true);
                Directory.CreateDirectory(dst);
                ZipFile.ExtractToDirectory(zipPath, dst);
                return true;
            }
            catch (Exception) { return false; }
        }

        public static List<string> ListBackups(AppPaths paths, string sub, string prefix)
        {
            var list = new List<string>();
            try
            {
                string dir = Path.Combine(paths.BackupsRoot, sub);
                if (!Directory.Exists(dir)) return list;
                foreach (string f in Directory.GetFiles(dir, "*.zip"))
                {
                    if (string.IsNullOrEmpty(prefix) ||
                        Path.GetFileName(f).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        list.Add(f);
                }
                list.Sort(StringComparer.OrdinalIgnoreCase);
                list.Reverse();
            }
            catch (Exception) { }
            return list;
        }

        // ================================================================ 说明文字

        public static string Describe(AppPaths paths)
        {
            var t = new StringBuilder();
            string shared = GameDataRoot(paths);
            t.AppendLine("游戏存档 + 游戏设置（所有内核共用一个目录，换内核不用搬档）：");
            t.AppendLine("  " + shared);
            t.AppendLine("    ├ " + AppPaths.TitleId + "\\saves\\            游戏存档");
            t.AppendLine("    ├ " + AppPaths.TitleId + "\\settings.ini       游戏自己的图形设置");
            t.AppendLine("    └ " + AppPaths.TitleId + "\\storage\\settings\\  游戏自己的 settings.xml");
            t.AppendLine();
            t.AppendLine("内核设置（每个内核一份，互不干扰）：");
            t.AppendLine("  " + CoreSettingsRoot(paths) + "\\<内核名>\\");
            t.AppendLine();
            t.AppendLine("缓存 / 日志（每个内核一份）：");
            t.AppendLine("  " + paths.CacheRoot + "\\<内核名>\\");
            return t.ToString().TrimEnd();
        }
    }
}
