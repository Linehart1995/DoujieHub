using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// Replaces the installed Menyoo with the latest upstream release.
    ///
    /// v3.2.4 起上游官方自带 6 国语言（含简体中文），语言包随包发在 menyooStuff\languages，
    /// 游戏内 Settings → Menu Language 切换、写进 menyooConfig.ini 的 [ui] language。
    /// 所以菜单项的汉化直接用官方语言包；官方包缺的页脚提示词和开关 / 结果消息，
    /// 由 ApplyLangExt 调用 MenyooLangExt 把启动器自带的外挂汉化表合并进去（只补官方没有的键）。
    /// </summary>
    internal static class MenyooUpdate
    {
        public static readonly GithubSource Source =
            GithubSource.FromRepo("joeplenty", "menyoo-dx12", "Menyoo DX12（上游）");

        public const string UpstreamPage = "https://github.com/joeplenty/menyoo-dx12/releases";

        /// <summary>git.gtahub.st 上的镜像项目页。注意这份镜像只同步了发布说明，没有带下载附件。</summary>
        public const string MirrorPage = "https://git.gtahub.st/github/joeplenty--menyoo-dx12/releases";

        /// <summary>官方随包发的语言（menyooStuff\languages\*.json）。</summary>
        public static readonly string[] OfficialLanguages = { "zh-CN", "en-US", "es-ES", "fr-FR", "it-IT", "pt-BR", "tr-TR" };

        private const string DisabledSuffix = ".disabled";

        /// <summary>
        /// 自己管 Menyoo 代理的内核：它们的 bin\dxgi.dll 是内核包自带的（带哈希校验），
        /// 由各自的启动翻译器停放 / 放回，这里不能碰。
        /// </summary>
        private static readonly HashSet<string> SelfManagedCores = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "larp-amd-mousse", "nerr"
        };

        public sealed class Result
        {
            public bool Ok;
            public string Message = string.Empty;
            public string Tag = string.Empty;
            public string BackupDir = string.Empty;
            public string LangCode = string.Empty;
            public string LangNote = string.Empty;
            public int ConfigKeysAdded;
            public string PadNote = string.Empty;
            public bool PadPatched;
            /// <summary>更新时保留下来的、你自己放进 menyooStuff 的文件数。</summary>
            public int ExtrasKept;
            /// <summary>这次顺手停放掉的老版 Menyoo 代理（内核 bin 里遗留的）。</summary>
            public readonly List<string> Parked = new List<string>();
        }

        public static string BackupRoot(AppPaths paths)
        {
            return Path.Combine(paths.BackupsRoot, "menyoo");
        }

        private static string BinDir(AppPaths paths)
        {
            return Path.GetDirectoryName(paths.LarpExe) ?? string.Empty;
        }

        public static string InstalledDll(AppPaths paths)
        {
            return paths.MenyooPayload;
        }

        public static string InstalledStuff(AppPaths paths)
        {
            return paths.MenyooStuff;
        }

        /// <summary>
        /// 模组库里那份 menyooStuff（启用或停用状态都算）—— 安装 / 回滚真正会替换掉的就是这一份，
        /// 备份和「保留你自己放进去的文件」都得按它算。
        /// </summary>
        private static string ModLibraryStuff(AppPaths paths)
        {
            string live = InstalledStuff(paths);
            if (Directory.Exists(live)) return live;
            string off = live + DisabledSuffix;
            return Directory.Exists(off) ? off : live;
        }

        /// <summary>
        /// 当前实际生效的那份 menyooStuff：停用状态下是带 .disabled 的那份。
        /// 界面上「打开配置 / 设语言」在停用时也要指到真正存在的那个文件。
        ///
        /// 3.4.4 起 Menyoo 把配置和语言包放在**主程序旁边**的 bin\menyooStuff（不是 DLL 旁边的
        /// mods\menyooStuff），游戏实际读写的是前者。启动器原来一直指后者，所以「设语言 / 改配置」
        /// 写进去游戏根本看不到；启用状态下这里优先指到内核 bin 里的那份。
        /// </summary>
        private static string StuffRoot(AppPaths paths)
        {
            string core = CoreBinStuff(paths);
            if (core != null) return core;
            string live = InstalledStuff(paths);
            if (Directory.Exists(live)) return live;
            string off = live + DisabledSuffix;
            return Directory.Exists(off) ? off : live;
        }

        /// <summary>
        /// 当前内核 bin\menyooStuff（游戏真正读的那份）的完整路径；没启用、没这份、或读不出来时返回 null。
        /// </summary>
        private static string CoreBinStuff(AppPaths paths)
        {
            string bin = CoreBin(paths);
            if (bin == null) return null;
            string stuff = Path.Combine(bin, "menyooStuff");
            return Directory.Exists(stuff) ? stuff : null;
        }

        /// <summary>当前启用内核的主程序所在目录；停用状态或读不出来时返回 null。</summary>
        private static string CoreBin(AppPaths paths)
        {
            try
            {
                if (paths == null || !File.Exists(InstalledDll(paths))) return null;

                // 1) 按当前启用的内核找它主程序旁边那份。List() 对内置 larp 不一定带 Def，
                //    所以用 Find()（MfgUnlocker 也是这么拿的），拿不到再退回 List()。
                try
                {
                    var manager = new CoreManager(paths);
                    string id = manager.ActiveId;
                    InstalledCore core = null;
                    try { core = manager.Find(id); } catch (Exception) { }
                    if (core == null)
                    {
                        core = manager.List().FirstOrDefault(c =>
                            c != null && c.Def != null &&
                            string.Equals(c.Def.Id, id, StringComparison.OrdinalIgnoreCase));
                    }
                    if (core != null && !string.IsNullOrEmpty(core.ProgramPath))
                    {
                        string bin = Path.GetDirectoryName(core.ProgramPath);
                        if (!string.IsNullOrEmpty(bin) && Directory.Exists(Path.Combine(bin, "menyooStuff"))) return bin;
                    }
                }
                catch (Exception) { }

                // 2) CoreManager 认不出当前内核时，退回内置 larp 的 bin（AppPaths.BinDir = core\larp-amd\bin）。
                if (!string.IsNullOrEmpty(paths.BinDir) &&
                    Directory.Exists(Path.Combine(paths.BinDir, "menyooStuff")))
                    return paths.BinDir;
            }
            catch (Exception)
            {
                return null;
            }
            return null;
        }

        /// <summary>这个内核的主程序所在目录（先按登记路径，找不到再按指纹）。</summary>
        private static string ProgramDirOf(AppPaths paths, InstalledCore core)
        {
            if (core == null || core.Def == null) return null;
            string program = string.Equals(core.Def.Id, "larp", StringComparison.OrdinalIgnoreCase)
                ? paths.LarpExe
                : core.ProgramPath;
            if (!string.IsNullOrEmpty(program) && File.Exists(program))
                return Path.GetDirectoryName(program);
            if (core.Def.Fingerprints == null) return null;
            foreach (string fp in core.Def.Fingerprints)
            {
                if (string.IsNullOrEmpty(fp)) continue;
                string p = Path.Combine(core.Root, fp.Replace('/', '\\'));
                if (File.Exists(p)) return Path.GetDirectoryName(p);
            }
            return null;
        }

        /// <summary>
        /// 这个内核按不按「mods 文件夹模式」装修改器：它的 mods 目录在（指向模组库），
        /// 并且它不自己管 Menyoo 代理（Mousse / Nerr 自带一份，往它 bin 里放会挂两份）。
        /// 不支持的就不往它 bin 里放东西。
        /// </summary>
        private static bool SupportsMods(AppPaths paths, InstalledCore core)
        {
            if (core == null || string.IsNullOrEmpty(core.Root) || !Directory.Exists(core.Root)) return false;
            string id = core.Def != null ? core.Def.Id : string.Empty;
            if (SelfManagedCores.Contains(id) || SelfManagedCores.Contains(Path.GetFileName(core.Root))) return false;
            return Directory.Exists(Path.Combine(core.Root, "mods"));
        }

        /// <summary>所有支持 mod 的内核的主程序目录（去重）。</summary>
        private static List<string> ModCapableBins(AppPaths paths)
        {
            var bins = new List<string>();
            try
            {
                foreach (InstalledCore core in new CoreManager(paths).List())
                {
                    if (!SupportsMods(paths, core)) continue;
                    string dir = ProgramDirOf(paths, core);
                    if (string.IsNullOrEmpty(dir)) continue;
                    if (bins.Any(b => string.Equals(b, dir, StringComparison.OrdinalIgnoreCase))) continue;
                    bins.Add(dir);
                }
            }
            catch (Exception) { }
            return bins;
        }

        /// <summary>把一份 menyooStuff 整个拷进某个内核主程序旁边的 menyooStuff，返回拷了几个文件。</summary>
        private static int SyncStuffInto(string fromStuff, string bin)
        {
            string stuff = Path.Combine(bin, "menyooStuff");
            Directory.CreateDirectory(stuff);
            int copied = 0;
            foreach (string src in Directory.GetFiles(fromStuff, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(src);
                if (name.Equals("menyooConfig.ini", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) continue;
                string dst = Path.Combine(stuff, Relative(fromStuff, src));
                Fs.EnsureParent(dst);
                File.Copy(src, dst, true);
                copied++;
            }
            return copied;
        }

        /// <summary>
        /// 把模组库里这份 menyooStuff 同步到**所有支持 mod 的内核**的 bin\menyooStuff。
        ///
        /// 3.4.4 起游戏只认主程序旁边的 bin\menyooStuff，模组库那份它根本不读；不同步的话
        /// names.json（动画 / 载具 / 皮肤名录）、语言包、Cards / Previews / scripts / plugins 全都缺，
        /// 游戏里动画播放器会显示 0 个、诊断里报「缺少 names」。
        /// 装修改器时所有内核都得放一份 —— 换内核不用再补一次。
        /// menyooConfig.ini 和 *.log 归游戏自己管，不覆盖（那是你在游戏里改的设置和它的运行日志）。
        /// 返回同步了几个内核。
        /// </summary>
        public static int SyncToAllCores(AppPaths paths, string fromStuff, Action<string> log)
        {
            if (paths == null || string.IsNullOrEmpty(fromStuff) || !Directory.Exists(fromStuff)) return 0;
            int cores = 0, files = 0;
            foreach (string bin in ModCapableBins(paths))
            {
                try { files += SyncStuffInto(fromStuff, bin); cores++; }
                catch (Exception ex) { if (log != null) log("同步到 " + bin + " 失败：" + ex.Message); }
            }
            if (log != null)
                log("已把模组库的 menyooStuff（" + files + " 个文件）同步到 " + cores + " 个支持 mod 的内核的 bin\\menyooStuff。");
            return cores;
        }

        /// <summary>
        /// 装完 / 更新完一个内核后调用：把模组库里的 menyooStuff 放进这个内核的 bin\menyooStuff。
        /// 这个内核不支持 mod（自己带 Menyoo 的 Mousse / Nerr、或者没有 mods 目录）就什么都不做。
        /// 返回放进去的文件数。
        /// </summary>
        public static int SyncToCore(AppPaths paths, string coreId, Action<string> log)
        {
            try
            {
                if (paths == null || string.IsNullOrEmpty(coreId)) return 0;
                string from = ModLibraryStuff(paths);
                if (!Directory.Exists(from)) return 0;
                InstalledCore core = new CoreManager(paths).Find(coreId);
                if (core == null || !SupportsMods(paths, core)) return 0;
                string bin = ProgramDirOf(paths, core);
                if (string.IsNullOrEmpty(bin)) return 0;
                int n = SyncStuffInto(from, bin);
                if (log != null)
                    log("已把模组库的 menyooStuff（" + n + " 个文件）放进「" + coreId + "」的 " +
                        Path.Combine(bin, "menyooStuff") + "。");
                return n;
            }
            catch (Exception ex)
            {
                if (log != null) log("同步到内核 " + coreId + " 失败：" + ex.Message);
                return 0;
            }
        }

        public static string ConfigPath(AppPaths paths)
        {
            return Path.Combine(StuffRoot(paths), "menyooConfig.ini");
        }

        public static string LanguageDir(AppPaths paths)
        {
            return Path.Combine(StuffRoot(paths), "languages");
        }

        public static string LanguageFile(AppPaths paths, string code)
        {
            return Path.Combine(LanguageDir(paths), (code ?? "zh-CN") + ".json");
        }

        private static string InstalledTagPath(AppPaths paths)
        {
            return Path.Combine(paths.StateRoot, "menyoo-installed.txt");
        }

        /// <summary>启动器记录的上次安装的上游版本号（上游 dxgi.dll 没有版本资源，只能自己记）。</summary>
        public static string InstalledTag(AppPaths paths)
        {
            try
            {
                string p = InstalledTagPath(paths);
                if (File.Exists(p))
                {
                    string t = File.ReadAllText(p, Encoding.UTF8).Trim();
                    if (t.Length > 0) return t;
                }
            }
            catch (Exception)
            {
                // 版本号只是显示用
            }
            return null;
        }

        private static void WriteInstalledTag(AppPaths paths, string tag)
        {
            try
            {
                Fs.EnsureParent(InstalledTagPath(paths));
                File.WriteAllText(InstalledTagPath(paths), tag ?? string.Empty, new UTF8Encoding(false));
                // cfg\menyoo.txt 是同一个版本号的旧标记，一起写，免得两处对不上。
                if (!string.IsNullOrEmpty(paths.MenyooStateFile))
                {
                    Fs.EnsureParent(paths.MenyooStateFile);
                    File.WriteAllText(paths.MenyooStateFile, tag ?? string.Empty, new UTF8Encoding(false));
                }
            }
            catch (Exception)
            {
                // 记不下来不影响功能
            }
        }

        /// <summary>Copies the current payload and menyooStuff into a timestamped backup folder.</summary>
        public static string Backup(AppPaths paths)
        {
            string dir = Path.Combine(BackupRoot(paths), DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Fs.EnsureDir(dir);
            string dll = File.Exists(InstalledDll(paths)) ? InstalledDll(paths)
                       : (File.Exists(InstalledDll(paths) + DisabledSuffix) ? InstalledDll(paths) + DisabledSuffix : null);
            if (dll != null) File.Copy(dll, Path.Combine(dir, "dxgi.dll"), true);
            string stuff = ModLibraryStuff(paths);
            if (Directory.Exists(stuff)) Fs.CopyDirectory(stuff, Path.Combine(dir, "menyooStuff"), true);
            return dir;
        }

        /// <summary>Newest backup folder, or null when nothing was ever backed up.</summary>
        public static string LatestBackup(AppPaths paths)
        {
            string root = BackupRoot(paths);
            if (!Directory.Exists(root)) return null;
            return new DirectoryInfo(root).GetDirectories()
                .OrderByDescending(d => d.Name)
                .Select(d => d.FullName)
                .FirstOrDefault();
        }

        /// <summary>
        /// Installs an extracted upstream build into the mod library and keeps the user's menyooConfig.ini.
        /// 装法按上游文档的「mods\ 文件夹模式」：dxgi.dll 改名成 MenyooDX12.dll，和 menyooStuff\ 一起放在 mods\ 顶层，
        /// 各内核的 mods\ 是指向它的联接，所以装一次全部内核生效。
        /// 新版本默认配置里新增、而你的配置里没有的键会补进去（已有的键一律不动）。
        /// </summary>
        public static Result Install(AppPaths paths, string zipPath, string tag, LauncherPrefs prefs, Action<string> log)
        {
            var result = new Result { Tag = tag ?? string.Empty };
            try
            {
                if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath))
                {
                    result.Message = "下载的压缩包不存在。";
                    return result;
                }

                result.BackupDir = Backup(paths);
                if (log != null) log("已备份当前 Menyoo 到 " + result.BackupDir);

                string work = Path.Combine(paths.ExeDir, "downloads", "menyoo-extract");
                Fs.TryDeleteDirectory(work);
                Fs.EnsureDir(work);
                ZipFile.ExtractToDirectory(zipPath, work);

                string newStuff = Directory.GetDirectories(work, "menyooStuff", SearchOption.AllDirectories).FirstOrDefault();

                // v3.5.0 起包里带三个构建：bins\trainer（纯修改器）、bins\online（只联机）、bins\both（两者都要，
                // 还得配 relay\menyoo-relay.exe）。启动器按 mods\ 文件夹模式装的是修改器，取 trainer 那份，
                // 保持原来的单人修改器行为；老包只有根目录一个 dxgi.dll，往下兜底。
                // 注意压缩包外面还套了一层版本目录，路径要按 menyooStuff 所在的那层算。
                string pkgRoot = newStuff != null ? (Path.GetDirectoryName(newStuff) ?? work) : work;
                string newDll = Path.Combine(pkgRoot, "bins", "trainer", "dxgi.dll");
                if (!File.Exists(newDll)) newDll = Path.Combine(pkgRoot, "dxgi.dll");
                if (!File.Exists(newDll)) newDll = Directory.GetFiles(work, "dxgi.dll", SearchOption.AllDirectories).FirstOrDefault();
                if (newDll == null || newStuff == null)
                {
                    result.Message = "压缩包里没有找到 dxgi.dll 或 menyooStuff。";
                    return result;
                }

                // 停用状态下更新：装完还得是停用的，不能因为更新就悄悄把它启用。
                bool wasDisabled = !Directory.Exists(InstalledStuff(paths)) &&
                                   Directory.Exists(InstalledStuff(paths) + DisabledSuffix);
                string targetDll = InstalledDll(paths) + (wasDisabled ? DisabledSuffix : string.Empty);
                string targetStuff = InstalledStuff(paths) + (wasDisabled ? DisabledSuffix : string.Empty);

                // keep the user's own config (key bindings, colours, menu position, language)
                // 游戏真正读写的是内核 bin\menyooStuff 那份，所以优先留它；模组库那份只在 bin 还没有时兜底。
                string oldStuff = ModLibraryStuff(paths);
                string oldConfig = Path.Combine(StuffRoot(paths), "menyooConfig.ini");
                if (!File.Exists(oldConfig)) oldConfig = Path.Combine(oldStuff, "menyooConfig.ini");
                string configPath = Path.Combine(targetStuff, "menyooConfig.ini");
                string keepConfig = null;
                if (File.Exists(oldConfig))
                {
                    keepConfig = Path.Combine(work, "keep-menyooConfig.ini");
                    File.Copy(oldConfig, keepConfig, true);
                }

                // 你自己放进 menyooStuff 的东西（场景、车辆、脚本、插件、截图、rvas.json 覆盖）新包里没有，更新不能删掉。
                List<string> extras = CollectExtras(oldStuff, newStuff);

                // 启用 / 停用两套名字都清掉，避免装完出现两份。
                // DLL 被占用（游戏在跑）时这里直接失败，不动 menyooStuff，交给上层报错。
                if (File.Exists(InstalledDll(paths))) File.Delete(InstalledDll(paths));
                if (File.Exists(InstalledDll(paths) + DisabledSuffix)) File.Delete(InstalledDll(paths) + DisabledSuffix);
                Fs.TryDeleteDirectory(InstalledStuff(paths));
                Fs.TryDeleteDirectory(InstalledStuff(paths) + DisabledSuffix);

                File.Copy(newDll, targetDll, true);
                Fs.CopyDirectory(newStuff, targetStuff, true);

                if (keepConfig != null && File.Exists(keepConfig))
                {
                    File.Copy(keepConfig, configPath, true);
                    if (log != null) log("已保留你原来的 menyooConfig.ini。");
                }

                // 新版本默认配置里新增的键补进你的配置（已有的键一律不动）
                try
                {
                    string upstreamConfig = Path.Combine(newStuff, "menyooConfig.ini");
                    int added = MergeConfigKeys(configPath, upstreamConfig);
                    result.ConfigKeysAdded = added;
                    if (added > 0 && log != null) log("已补齐新版本新增的配置键 " + added + " 个。");
                }
                catch (Exception ex)
                {
                    if (log != null) log("补齐配置键失败：" + ex.Message);
                }

                result.ExtrasKept = RestoreExtras(extras, oldStuff, targetStuff, log);

                // 官方语言包：没写过 [ui] language 就默认简体中文（上游默认是英文）
                try
                {
                    string cur = ReadUiLanguageAt(configPath);
                    if (string.IsNullOrEmpty(cur))
                    {
                        SetUiLanguageAt(configPath, "zh-CN", paths, log);
                        cur = "zh-CN";
                    }
                    result.LangCode = cur;
                    result.LangNote = DescribeLanguage(paths, cur);
                }
                catch (Exception ex)
                {
                    if (log != null) log("设置界面语言失败：" + ex.Message);
                }

                // 游戏读的是内核 bin\menyooStuff，不是模组库这份：把整个目录同步到所有支持 mod 的内核。
                // 同步会用官方新包的语言包冲掉各内核原来那份，所以先记住你原来有没有在用外挂汉化，
                // 有的话先补回模组库这份，再同步 —— 一次补全，所有内核拿到的都是补过的版本。
                bool hadLangExt = false;
                try { hadLangExt = MenyooLangExt.CountApplied(LanguageDir(paths)) > 0; }
                catch (Exception) { }

                if (hadLangExt)
                {
                    try
                    {
                        int added = MenyooLangExt.Apply(Path.Combine(targetStuff, "languages"), log);
                        if (log != null) log("外挂汉化已补回新语言包（新增 " + added + " 条）。");
                    }
                    catch (Exception ex)
                    {
                        if (log != null) log("补回外挂汉化失败：" + ex.Message);
                    }
                }

                SyncToAllCores(paths, targetStuff, log);

                Fs.TryDeleteDirectory(work);
                WriteInstalledTag(paths, result.Tag);

                // 模组库里的这份装好了：内核 bin 里如果还留着老布局带过来的 Menyoo 代理（dxgi.dll + menyooStuff），
                // 同一个内核会同时挂两份 Menyoo，顺手停放掉。模组库里的这份不动。
                foreach (string note in ParkLegacyProxies(paths, log)) result.Parked.Add(note);

                result.Ok = true;
                result.Message = "已换成上游 " + result.Tag + "（官方自带简体中文）。" +
                                 (wasDisabled ? "　·　仍保持停用状态。" : string.Empty);
                return result;
            }
            catch (Exception ex)
            {
                result.Message = "更新失败：" + ex.Message;
                return result;
            }
        }

        /// <summary>Restores the newest backup (payload + menyooStuff), keeping the current enabled / disabled state.</summary>
        public static Result Rollback(AppPaths paths, Action<string> log)
        {
            var result = new Result();
            try
            {
                string backup = LatestBackup(paths);
                if (backup == null)
                {
                    result.Message = "没有可回滚的备份。";
                    return result;
                }

                bool wasDisabled = !Directory.Exists(InstalledStuff(paths)) &&
                                   Directory.Exists(InstalledStuff(paths) + DisabledSuffix);
                string targetDll = InstalledDll(paths) + (wasDisabled ? DisabledSuffix : string.Empty);
                string targetStuff = InstalledStuff(paths) + (wasDisabled ? DisabledSuffix : string.Empty);

                string dll = Path.Combine(backup, "dxgi.dll");
                string stuff = Path.Combine(backup, "menyooStuff");
                if (File.Exists(dll))
                {
                    if (File.Exists(InstalledDll(paths))) File.Delete(InstalledDll(paths));
                    if (File.Exists(InstalledDll(paths) + DisabledSuffix)) File.Delete(InstalledDll(paths) + DisabledSuffix);
                    File.Copy(dll, targetDll, true);
                }
                if (Directory.Exists(stuff))
                {
                    Fs.TryDeleteDirectory(InstalledStuff(paths));
                    Fs.TryDeleteDirectory(InstalledStuff(paths) + DisabledSuffix);
                    Fs.CopyDirectory(stuff, targetStuff, true);
                    SyncToAllCores(paths, targetStuff, log);
                }

                result.Ok = true;
                result.BackupDir = backup;
                result.Message = "已回滚到 " + Path.GetFileName(backup) + " 的版本。";
                if (log != null) log("Menyoo 已回滚：" + backup);
                return result;
            }
            catch (Exception ex)
            {
                result.Message = "回滚失败：" + ex.Message;
                return result;
            }
        }

        /// <summary>Which upstream asset is the Windows x64 zip (the only build we can install).</summary>
        public static GithubAsset PickAsset(GithubRelease release)
        {
            if (release == null) return null;
            return release.Assets.FirstOrDefault(a =>
                       a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                       a.Name.IndexOf("Windows", StringComparison.OrdinalIgnoreCase) >= 0)
                   ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
        }

        // ---------------------------------------------------------------- 官方语言

        public static string DescribeLanguage(AppPaths paths, string code)
        {
            string file = LanguageFile(paths, code);
            bool exists = File.Exists(file);
            return "界面语言 " + (string.IsNullOrEmpty(code) ? "（未设置）" : code) +
                   (exists ? "（官方语言包已就位，" + new FileInfo(file).Length.ToString() + " 字节）"
                           : "（menyooStuff\\languages 里没有这个语言包）");
        }

        /// <summary>读 menyooConfig.ini 的 [ui] language，没有返回 null。</summary>
        public static string ReadUiLanguage(AppPaths paths)
        {
            return ReadUiLanguageAt(ConfigPath(paths));
        }

        private static string ReadUiLanguageAt(string p)
        {
            if (string.IsNullOrEmpty(p) || !File.Exists(p)) return null;
            string section = string.Empty;
            foreach (string raw in File.ReadAllLines(p))
            {
                string sec = SectionName(raw);
                if (sec != null) { section = sec; continue; }
                string key, value;
                if (!TryKey(raw, out key, out value)) continue;
                if (string.Equals(section, "ui", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(key, "language", StringComparison.OrdinalIgnoreCase))
                    return value.Trim();
            }
            return null;
        }

        /// <summary>把 [ui] language 写成指定语言（游戏内 Settings → Menu Language 改的是同一个键）。</summary>
        public static Result SetUiLanguage(AppPaths paths, string code, Action<string> log)
        {
            return SetUiLanguageAt(ConfigPath(paths), code, paths, log);
        }

        private static Result SetUiLanguageAt(string p, string code, AppPaths paths, Action<string> log)
        {
            var r = new Result();
            try
            {
                if (string.IsNullOrEmpty(code)) code = "zh-CN";
                if (string.IsNullOrEmpty(p) || !File.Exists(p))
                {
                    r.Message = "没找到 menyooConfig.ini（先装一次 Menyoo）。";
                    return r;
                }

                var lines = new List<string>(File.ReadAllLines(p));
                int uiStart = -1, uiEnd = lines.Count;
                for (int i = 0; i < lines.Count; i++)
                {
                    string sec = SectionName(lines[i]);
                    if (sec == null) continue;
                    if (uiStart >= 0) { uiEnd = i; break; }
                    if (string.Equals(sec, "ui", StringComparison.OrdinalIgnoreCase)) uiStart = i;
                }

                if (uiStart < 0)
                {
                    if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length != 0) lines.Add(string.Empty);
                    lines.Add("[ui]");
                    lines.Add("language = " + code);
                }
                else
                {
                    bool replaced = false;
                    for (int i = uiStart + 1; i < uiEnd; i++)
                    {
                        string key, value;
                        if (!TryKey(lines[i], out key, out value)) continue;
                        if (!string.Equals(key, "language", StringComparison.OrdinalIgnoreCase)) continue;
                        lines[i] = "language = " + code;
                        replaced = true;
                        break;
                    }
                    if (!replaced) lines.Insert(uiStart + 1, "language = " + code);
                }

                File.WriteAllLines(p, lines, new UTF8Encoding(false));
                r.Ok = true;
                r.LangCode = code;
                r.LangNote = DescribeLanguage(paths, code);
                r.Message = "界面语言已设为 " + code + "（进游戏后菜单就是该语言；游戏内 Settings → Menu Language 也能改）。";
                if (log != null) log("界面语言已写进 menyooConfig.ini：[ui] language = " + code);
                return r;
            }
            catch (Exception ex)
            {
                r.Message = "设置界面语言失败：" + ex.Message;
                return r;
            }
        }

        // ---------------------------------------------------------------- 手柄呼出组合键

        /// <summary>
        /// Menyoo 手柄按键位（menyooConfig.ini 的 [controls] pad_open_combo_mask）。
        /// 取值就是 Windows.Gaming.Input.GamepadButtons 枚举，已用上游默认组合 RB + 十字键下（0x0880）
        /// 和 LB + RB（0x0C00）核对过：DPadUp=0x40 / DPadDown=0x80 / LB=0x400 / RB=0x800 全部吻合。
        /// </summary>
        public static readonly int[] PadBits = {
            0x0001, 0x0002, 0x0004, 0x0008, 0x0010, 0x0020,
            0x0040, 0x0080, 0x0100, 0x0200, 0x0400, 0x0800, 0x1000, 0x2000
        };
        public static readonly string[] PadBitNames = {
            "Start", "Back", "A", "B", "X", "Y",
            "十字键上", "十字键下", "十字键左", "十字键右", "LB", "RB", "L3", "R3"
        };

        /// <summary>
        /// 游戏内 Settings → Controller Open Preset 的 8 个预设，顺序和取值都取自 mods\MenyooDX12.dll
        /// （偏移 0x4FAEFC 的 8 项掩码表）。第一个是上游默认 RB + 十字键下。
        /// </summary>
        public static readonly int[] PadPresetMasks = { 0x0880, 0x0900, 0x0A00, 0x0840, 0x0480, 0x0C00, 0x3000, 0x0082 };

        /// <summary>把掩码写成中文按键名；认不出来的位原样写成十六进制。</summary>
        public static string DescribePadMask(int mask)
        {
            if (mask <= 0) return "（没有设置）";
            var parts = new List<string>();
            for (int i = 0; i < PadBits.Length; i++)
                if ((mask & PadBits[i]) != 0) parts.Add(PadBitNames[i]);
            int known = 0;
            for (int i = 0; i < PadBits.Length; i++) known |= PadBits[i];
            int rest = mask & ~known;
            string text = string.Join(" + ", parts.ToArray());
            if (rest != 0) text += (text.Length > 0 ? " + " : string.Empty) + "0x" + rest.ToString("X4");
            return text.Length > 0 ? text : "0x" + mask.ToString("X4");
        }

        public static string[] PadPresetLabels()
        {
            var labels = new string[PadPresetMasks.Length];
            for (int i = 0; i < PadPresetMasks.Length; i++) labels[i] = DescribePadMask(PadPresetMasks[i]);
            return labels;
        }

        private static string ReadControlsKey(string path, string key)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            string section = string.Empty;
            foreach (string raw in File.ReadAllLines(path))
            {
                string sec = SectionName(raw);
                if (sec != null) { section = sec; continue; }
                string k, v;
                if (!TryKey(raw, out k, out v)) continue;
                if (string.Equals(section, "controls", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
                    return v.Trim();
            }
            return null;
        }

        /// <summary>手柄呼出组合键是不是开着（关掉就只能用键盘 F7 呼出）。</summary>
        public static bool ReadPadComboEnabled(AppPaths paths)
        {
            string raw = ReadControlsKey(ConfigPath(paths), "pad_open_combo_enabled");
            if (string.IsNullOrEmpty(raw)) return true;
            return !(raw.Equals("false", StringComparison.OrdinalIgnoreCase) || raw == "0");
        }

        /// <summary>当前的手柄呼出组合掩码；没写过就按上游默认 RB + 十字键下。</summary>
        public static int ReadPadComboMask(AppPaths paths)
        {
            string raw = ReadControlsKey(ConfigPath(paths), "pad_open_combo_mask");
            if (string.IsNullOrEmpty(raw)) return PadPresetMasks[0];
            int v;
            string s = raw.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return v;
            }
            else if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return v;
            return PadPresetMasks[0];
        }

        /// <summary>把 [controls] 里的一个键改成指定值（保留文件里其它内容）。</summary>
        private static bool WriteControlsKey(string path, string key, string value)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            var lines = new List<string>(File.ReadAllLines(path));
            int start = -1, end = lines.Count;
            for (int i = 0; i < lines.Count; i++)
            {
                string sec = SectionName(lines[i]);
                if (sec == null) continue;
                if (start >= 0) { end = i; break; }
                if (string.Equals(sec, "controls", StringComparison.OrdinalIgnoreCase)) start = i;
            }
            if (start < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length != 0) lines.Add(string.Empty);
                lines.Add("[controls]");
                lines.Add(key + " = " + value);
            }
            else
            {
                bool replaced = false;
                for (int i = start + 1; i < end; i++)
                {
                    string k, v;
                    if (!TryKey(lines[i], out k, out v)) continue;
                    if (!string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) continue;
                    lines[i] = key + " = " + value;
                    replaced = true;
                    break;
                }
                if (!replaced) lines.Insert(start + 1, key + " = " + value);
            }
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
            return true;
        }

        /// <summary>改手柄呼出组合键（和游戏里 Settings → Controller Open Combo / Preset 改的是同一份配置）。</summary>
        public static Result SetPadCombo(AppPaths paths, bool enabled, int mask, Action<string> log)
        {
            var r = new Result();
            try
            {
                string path = ConfigPath(paths);
                if (!File.Exists(path))
                {
                    r.Message = "没找到 menyooConfig.ini（先装一次 Menyoo）。";
                    return r;
                }
                WriteControlsKey(path, "pad_open_combo_enabled", enabled ? "true" : "false");
                WriteControlsKey(path, "pad_open_combo_mask", "0x" + mask.ToString("X4", CultureInfo.InvariantCulture));
                r.Ok = true;
                r.Message = enabled
                    ? "手柄呼出组合已改成 " + DescribePadMask(mask) + "（进游戏后生效）。"
                    : "手柄呼出已关掉，只能用键盘 F7 呼出。";
                if (log != null) log("menyooConfig.ini：[controls] pad_open_combo_enabled = " + (enabled ? "true" : "false") +
                                     "，pad_open_combo_mask = 0x" + mask.ToString("X4", CultureInfo.InvariantCulture));
                return r;
            }
            catch (Exception ex)
            {
                r.Message = "改手柄呼出组合失败：" + ex.Message;
                return r;
            }
        }

        // ---------------------------------------------------------------- 外挂汉化补全

        /// <summary>
        /// 外挂汉化：把 MenyooLangExt 那张表合并进游戏实际读的那份 languages\zh-CN.json。
        /// 官方包声称全覆盖，实测页脚提示词（Change / Search / Close …）和一大批开关、结果消息它都没有；
        /// 这里只补官方缺的键，官方已有的翻译不动。关掉就还原官方包。返回这次补了多少条。
        /// </summary>
        public static int ApplyLangExt(AppPaths paths, Action<string> log)
        {
            return MenyooLangExt.Apply(LanguageDir(paths), log);
        }

        /// <summary>还原官方语言包（去掉外挂汉化补进去的词条）。返回是否成功。</summary>
        public static bool RevertLangExt(AppPaths paths, Action<string> log)
        {
            return MenyooLangExt.Revert(LanguageDir(paths), log);
        }

        /// <summary>当前语言包里已经有多少条来自外挂表。</summary>
        public static int LangExtApplied(AppPaths paths)
        {
            return MenyooLangExt.CountApplied(LanguageDir(paths));
        }


        /// <summary>
        /// 把上游默认配置里新增、你配置里没有的键补进去；已有的键一律不动。
        /// 返回补了多少个键。
        /// </summary>
        public static int MergeConfigKeys(string userPath, string upstreamPath)
        {
            if (string.IsNullOrEmpty(userPath) || string.IsNullOrEmpty(upstreamPath)) return 0;
            if (!File.Exists(userPath) || !File.Exists(upstreamPath)) return 0;

            var lines = new List<string>(File.ReadAllLines(userPath));
            var userKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sectionStart = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var sectionEnd = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            string cur = string.Empty;
            for (int i = 0; i < lines.Count; i++)
            {
                string sec = SectionName(lines[i]);
                if (sec != null)
                {
                    if (sectionStart.ContainsKey(cur)) sectionEnd[cur] = i;
                    cur = sec;
                    if (!sectionStart.ContainsKey(cur)) sectionStart[cur] = i;
                    continue;
                }
                string key, value;
                if (TryKey(lines[i], out key, out value)) userKeys.Add(cur + "|" + key);
            }
            if (sectionStart.ContainsKey(cur)) sectionEnd[cur] = lines.Count;

            List<KeyValuePair<string, List<KeyValuePair<string, string>>>> upstream = ParseIni(File.ReadAllLines(upstreamPath));
            var inserts = new List<KeyValuePair<int, string>>();
            var appended = new List<string>();
            int added = 0;

            foreach (var section in upstream)
            {
                var missing = new List<string>();
                foreach (var kv in section.Value)
                {
                    if (userKeys.Contains(section.Key + "|" + kv.Key)) continue;
                    missing.Add(kv.Key + " = " + kv.Value);
                }
                if (missing.Count == 0) continue;
                added += missing.Count;

                if (sectionStart.ContainsKey(section.Key))
                {
                    int at = sectionEnd[section.Key];
                    foreach (string m in missing) inserts.Add(new KeyValuePair<int, string>(at, m));
                }
                else
                {
                    if (appended.Count > 0) appended.Add(string.Empty);
                    appended.Add("[" + section.Key + "]");
                    appended.AddRange(missing);
                }
            }

            if (added == 0) return 0;

            foreach (var group in inserts.GroupBy(p => p.Key).OrderByDescending(g => g.Key))
                lines.InsertRange(group.Key, group.Select(p => p.Value).ToList());
            if (appended.Count > 0) lines.AddRange(appended);

            File.WriteAllLines(userPath, lines, new UTF8Encoding(false));
            return added;
        }

        private static List<KeyValuePair<string, List<KeyValuePair<string, string>>>> ParseIni(string[] lines)
        {
            var result = new List<KeyValuePair<string, List<KeyValuePair<string, string>>>>();
            var index = new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.OrdinalIgnoreCase);
            string cur = string.Empty;
            foreach (string raw in lines)
            {
                string sec = SectionName(raw);
                if (sec != null)
                {
                    cur = sec;
                    if (!index.ContainsKey(cur))
                    {
                        var list = new List<KeyValuePair<string, string>>();
                        index[cur] = list;
                        result.Add(new KeyValuePair<string, List<KeyValuePair<string, string>>>(cur, list));
                    }
                    continue;
                }
                string key, value;
                if (!TryKey(raw, out key, out value)) continue;
                if (!index.ContainsKey(cur))
                {
                    var list = new List<KeyValuePair<string, string>>();
                    index[cur] = list;
                    result.Add(new KeyValuePair<string, List<KeyValuePair<string, string>>>(cur, list));
                }
                index[cur].Add(new KeyValuePair<string, string>(key, value));
            }
            return result;
        }

        /// <summary>这一行是不是 [section] 头，是就返回节名（去掉首尾空白），否则 null。</summary>
        private static string SectionName(string line)
        {
            if (line == null) return null;
            string t = line.Trim();
            if (t.Length < 2 || t[0] != '[' || t[t.Length - 1] != ']') return null;
            string name = t.Substring(1, t.Length - 2).Trim();
            return name.Length == 0 ? null : name;
        }

        private static bool TryKey(string line, out string key, out string value)
        {
            key = null; value = null;
            if (string.IsNullOrEmpty(line)) return false;
            string t = line.Trim();
            if (t.Length == 0 || t[0] == ';' || t[0] == '#') return false;
            int eq = t.IndexOf('=');
            if (eq <= 0) return false;
            key = t.Substring(0, eq).Trim();
            value = t.Substring(eq + 1).Trim();
            return key.Length > 0;
        }

        // ---------------------------------------------------------------- 保留你自己的东西 / 停放老版代理

        /// <summary>老 menyooStuff 里有、新包 menyooStuff 里没有的文件（你自己加的场景、车辆、脚本、插件、截图、rvas.json）。</summary>
        private static List<string> CollectExtras(string oldStuff, string newStuff)
        {
            var extras = new List<string>();
            try
            {
                if (string.IsNullOrEmpty(oldStuff) || !Directory.Exists(oldStuff)) return extras;
                if (string.IsNullOrEmpty(newStuff) || !Directory.Exists(newStuff)) return extras;

                var shipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string f in Directory.GetFiles(newStuff, "*", SearchOption.AllDirectories))
                    shipped.Add(Relative(newStuff, f));

                foreach (string f in Directory.GetFiles(oldStuff, "*", SearchOption.AllDirectories))
                    if (!shipped.Contains(Relative(oldStuff, f))) extras.Add(f);
            }
            catch (Exception)
            {
                // 收不齐就当没有，不能因为这个把更新拦下来
            }
            return extras;
        }

        private static int RestoreExtras(List<string> extras, string oldStuff, string targetStuff, Action<string> log)
        {
            if (extras == null || extras.Count == 0) return 0;
            int done = 0;
            foreach (string src in extras)
            {
                try
                {
                    if (!File.Exists(src)) continue;
                    string dst = Path.Combine(targetStuff, Relative(oldStuff, src));
                    Fs.EnsureParent(dst);
                    File.Copy(src, dst, true);
                    done++;
                }
                catch (Exception)
                {
                    // 单个文件放不回去不影响更新
                }
            }
            if (done > 0 && log != null) log("已保留你自己放进 menyooStuff 的文件 " + done + " 个。");
            return done;
        }

        private static string Relative(string root, string full)
        {
            return full.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        /// <summary>
        /// 内核 bin 里如果还留着老布局带过来的 Menyoo 代理（dxgi.dll + menyooStuff），停放到 &lt;内核&gt;\menyoo-parked\。
        /// 模组库里的那份（mods\MenyooDX12.dll + mods\menyooStuff）不动；自己管代理的内核（Mousse / Nerr）也不碰。
        /// </summary>
        public static List<string> ParkLegacyProxies(AppPaths paths, Action<string> log)
        {
            var notes = new List<string>();
            try
            {
                if (paths == null || !Directory.Exists(paths.CoresRoot)) return notes;
                foreach (string coreDir in Directory.GetDirectories(paths.CoresRoot))
                {
                    string id = Path.GetFileName(coreDir);
                    if (SelfManagedCores.Contains(id)) continue;

                    string bin = Path.Combine(coreDir, "bin");
                    string dll = Path.Combine(bin, "dxgi.dll");
                    if (!File.Exists(dll) || !IsMenyooProxy(dll)) continue;

                    string stuff = Path.Combine(bin, "menyooStuff");
                    string parked = Path.Combine(coreDir, "menyoo-parked");
                    string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    try
                    {
                        Fs.EnsureDir(parked);
                        string dllTo = Path.Combine(parked, "dxgi.dll");
                        if (File.Exists(dllTo)) dllTo = Path.Combine(parked, "dxgi-" + stamp + ".dll");
                        File.Move(dll, dllTo);

                        if (Directory.Exists(stuff))
                        {
                            string stuffTo = Path.Combine(parked, "menyooStuff");
                            if (Directory.Exists(stuffTo)) stuffTo = Path.Combine(parked, "menyooStuff-" + stamp);
                            Directory.Move(stuff, stuffTo);
                        }

                        string note = "「" + id + "」bin 里还留着老版 Menyoo 代理（会和模组库里的那份同时挂上），已停放到 " + parked;
                        notes.Add(note);
                        if (log != null) log(note);
                    }
                    catch (Exception ex)
                    {
                        string note = "「" + id + "」的老版 Menyoo 代理没能停放（游戏可能在运行）：" + ex.Message;
                        notes.Add(note);
                        if (log != null) log(note);
                    }
                }
            }
            catch (Exception ex)
            {
                notes.Add("检查老版 Menyoo 代理失败：" + ex.Message);
            }
            return notes;
        }

        /// <summary>这个 dxgi.dll 是不是 Menyoo 的代理（看它里面有没有 Menyoo 自己的标记）。</summary>
        private static bool IsMenyooProxy(string dll)
        {
            try
            {
                string ascii = Encoding.ASCII.GetString(File.ReadAllBytes(dll));
                return ascii.IndexOf("menyooStuff", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       ascii.IndexOf("Menyoo DX12", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
