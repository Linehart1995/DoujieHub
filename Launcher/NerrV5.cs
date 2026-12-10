using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// Nerr v5（Mousse 汉化版）专用知识。
    ///
    /// 这一版不是「把 LARP 换个名字」：它有自己的目录约定（runtime\ 包、runtime\bin\larp.exe、
    /// runtime\options.ini、runtime\data\7952987A\settings.ini、runtime\cache-v5），
    /// 启动命令要带 --console &lt;主机预设&gt;，工作目录是 runtime\，options.ini 的每一项
    /// 都要由启动器翻译成对应的 LARP_* 环境变量（它自带的 Mousse 界面就是干这个的）。
    ///
    /// 下面所有逻辑都照着反编译出来的 Mousse 界面（RuntimePackage.Plan / Options /
    /// ConfigureTrainer）一比一实现，保证从启动器起和从它自己界面起是同一套行为。
    /// </summary>
    internal static partial class NerrV5
    {
        public const string TitleName = "game_scarlett_master.exe";
        public const string TitleId = "7952987A";

        /// <summary>这一版引擎的 SHA-256（包自带，Mousse 启动前会校验）。</summary>
        public const string EngineSha256 = "2178A9D1A9FA5FF4B8F76DD413471910317ABE589ABC6E641BECBD8B47D76026";

        /// <summary>上一版引擎的哈希：只用来判断「首次完整预编译」要不要重建。</summary>
        private const string PreviousEngineSha256 = "F4D89FF4E258A9881F621C3603FEA0C7A21D595AE0D6D15A1476EB029FF95D26";

        private const string MenyooProxySha256 = "EBAA6523EA29EAD5903AF7D90271D18FBFAD73810957ADF15CB3A670628A584D";
        private const string MenyooTitleSha256 = "E95020B2FA4A721DB3DF59FDECF75621730AC559D8835252F6C3B658D5A08993";
        private const string HdrAddonSha256 = "50C576F68A1EA7F66CD7B9647A30A4A7C1AF32AAFB595AE3218CE9B3D8AB46A4";
        private const string ReShadeSha256 = "0CEE63F9C9F13F3AC909C5B4903F4DBB4B719A7AB3B4F13B0DEAF83C814B94F7";

        /// <summary>自定义缓存目录必须叫这个名字，否则 Mousse 会退回默认缓存。</summary>
        public const string CustomCacheName = "Nerr-v5-cache";

        private const string LogBase =
            "warn,larp::prompts=info,larp_hle::modules::gameinput=info,larp_gpu::dlss=info," +
            "larp_gpu::dlssfg=info,larp_gpu::streamline_fg=info,larp_gpu::host=info," +
            "larp_gpu::pipeline::blobs=info,larp_gpu::pipeline::make=info,larp_gpu::shader_replace=info";

        private const string LogPlayExtra =
            ",larp_gpu::hdr=info,larp_hle::modules::display=info,larp_hle::settings=info,larp_hle::modules::dsp=info";

        private const string LogRecordSide =
            ",larp_hle::modules::placement::recordside=info,larp_loader::console_insn=info," +
            "larp_hle::worker_wait=info,larp_gpu::gbuffer=info,larp_gpu::rrdecode=info";

        // ====================================================================== 路径

        public static string Package(string root) { return Path.Combine(root, "runtime"); }
        public static string Bin(string root) { return Path.Combine(Package(root), "bin"); }
        public static string Engine(string root) { return Path.Combine(Bin(root), "larp.exe"); }
        public static string OptionsPath(string root) { return Path.Combine(Package(root), "options.ini"); }
        public static string GameDirFile(string root) { return Path.Combine(Package(root), "game-dir.txt"); }
        public static string CacheConfig(string root) { return Path.Combine(Package(root), "cache-dir-v5.txt"); }
        public static string DataConfig(string root) { return Path.Combine(Package(root), "data-dir.txt"); }
        public static string StreamlineConfig(string root) { return Path.Combine(Package(root), "streamline-dir.txt"); }
        public static string MenyooVersionPath(string root) { return Path.Combine(Package(root), "menyoo-version.txt"); }
        public static string DefaultCache(string root) { return Path.Combine(Package(root), "cache-v5"); }
        public static string MaxVisualsData(string root) { return Path.Combine(Package(root), "data-max-visuals"); }
        public static string Logs(string root) { return Path.Combine(root, "logs"); }
        public static string ActiveProxy(string root) { return Path.Combine(Bin(root), "dxgi.dll"); }
        public static string StoredProxy(string root) { return Path.Combine(Package(root), "mods", "Menyoo", "dxgi.dll"); }
        public static string RecoveryProxy(string root) { return Path.Combine(Package(root), "mods", "Menyoo", "recovery", "dxgi.dll"); }
        public static string MenyooStuff(string root) { return Path.Combine(Bin(root), "menyooStuff"); }
        public static string MenyooConfig(string root) { return Path.Combine(MenyooStuff(root), "menyooConfig.ini"); }
        public static string NativeBindings(string root) { return Path.Combine(Bin(root), "native-truekeys", "truekeys.ini"); }
        public static string MfgUnlockerDll(string root) { return Path.Combine(Bin(root), "mfg", "mfgunlocker.dll"); }
        public static string HdrDir(string root) { return Path.Combine(Bin(root), "hdr-larp"); }

        /// <summary>默认数据目录（runtime\data）；启动器会把它换成指向共用 gamedata 的联接。</summary>
        public static string DefaultData(string root) { return Path.Combine(Package(root), "data"); }

        /// <summary>实际数据目录：runtime\data-dir.txt 里有就用它。</summary>
        public static string Data(string root)
        {
            string configured = ReadDirectorySetting(root, DataConfig(root));
            if (configured.Length > 0 && Directory.Exists(configured)) return Path.GetFullPath(configured);
            return DefaultData(root);
        }

        /// <summary>引擎设置文件（= 共用游戏设置文件，游戏里按 F10 也是改它）。</summary>
        public static string SettingsFile(string root) { return Path.Combine(Data(root), TitleId, "settings.ini"); }

        public static string StorySaves(string root) { return Path.Combine(Data(root), TitleId, "saves"); }

        /// <summary>传统键位文件：runtime\controls.ini → data\7952987A\controls.ini → bin\controls.ini。</summary>
        public static string BindingsFile(string root)
        {
            string first = Path.Combine(Package(root), "controls.ini");
            string[] candidates =
            {
                first,
                Path.Combine(Data(root), TitleId, "controls.ini"),
                Path.Combine(Bin(root), "controls.ini")
            };
            foreach (string c in candidates) if (File.Exists(c)) return c;
            return first;
        }

        /// <summary>按主机预设分开的编译缓存目录。</summary>
        public static string CacheFor(string cache, string consoleModel)
        {
            if (string.Equals(consoleModel, "series-s", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(cache, "profiles", "series-s");
            return cache;
        }

        public static string CompiledCache(string cache, string consoleModel)
        {
            return Path.Combine(CacheFor(cache, consoleModel), "nerr-v120");
        }

        // ====================================================================== 识别

        /// <summary>这个目录是不是 Nerr v5（runtime\ 布局 + 自己的 options.ini）。</summary>
        public static bool IsV5(string root)
        {
            if (string.IsNullOrEmpty(root)) return false;
            try
            {
                return File.Exists(Engine(root)) && File.Exists(OptionsPath(root));
            }
            catch (Exception) { return false; }
        }

        public static bool IsV5(InstalledCore core)
        {
            return core != null && IsV5(core.Root);
        }

        // ====================================================================== options.ini

        private static readonly Dictionary<string, string> Validation = BuildValidation();

        private static Dictionary<string, string> BuildValidation()
        {
            var v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "console_model", "^(series-x|series-s)$" },
                { "frame_rate", "^(menu|30|40|60)$" },
                { "stream_budget", "^(default|[1-9][0-9]{0,6})$" },
                { "recording_threads", "^(default|[5-8])$" },
                { "audio_gain", "^(default|[0-4](\\.[0-9]+)?)$" },
                { "audio_reverb", "^(on|off)$" },
                { "weather", "^(off|classic)$" },
                { "xma_carry", "^(on|off)$" },
                { "filled_texture_mips", "^(on|off)$" },
                { "submission_timing", "^(on|off)$" },
                { "heap_upload_worker", "^(on|off)$" },
                { "fast_heap_tables", "^(on|off)$" },
                { "descriptor_stripes", "^(on|off)$" },
                { "release_uploads", "^(on|off)$" },
                { "protect_culling", "^(on|off)$" },
                { "mouse_camera", "^(stick|direct)$" },
                { "native_truekeys", "^(on|off)$" },
                { "map_mouse", "^(on|off)$" },
                { "vignette", "^(on|off)$" },
                { "aim_vignette", "^(on|off)$" },
                { "screen_gradient", "^(on|off)$" },
                { "shader_wait", "^(full|bounded|skip)$" },
                { "pipeline_preload", "^(drawn|all|ram)$" },
                { "caps_driving", "^(on|off)$" },
                { "reserve_render_cores", "^(on|off)$" },
                { "console_instruction_patch", "^(on|off)$" },
                { "send_as_prepared", "^(off|report|on)$" },
                { "bind_fast", "^(on|off)$" },
                { "framegen_backend", "^(skodar|streamline|legacy)$" },
                { "mfg_unlocker", "^(on|off)$" },
                { "retain_drawn_pipelines", "^(on|off)$" },
                { "driver_cache_trim", "^(on|off)$" },
                { "keep_graphics", "^(on|off)$" },
                { "auto_pipeline_priority", "^(on|off)$" },
                { "selective_preload", "^(on|off)$" },
                { "first_full_preload", "^(on|off)$" },
                { "compact_startup", "^(on|off)$" },
                { "ordered_samplers", "^(on|off)$" },
                { "menyoo", "^(on|off)$" },
                { "hdr_larp", "^(on|off)$" },
                { "dlss_preset", "^(default|j|k|l|m)$" },
                { "ds_haptics", "^(auto|on|off)$" },
                { "haptics_gain", "^(default|0|4|8|12)$" },
                { "keep_launcher_open", "^(on|off)$" }
            };
            return v;
        }

        public static NerrLaunchOption OptionByKey(string key)
        {
            foreach (NerrLaunchOption o in LaunchOptions)
                if (string.Equals(o.Key, key, StringComparison.OrdinalIgnoreCase)) return o;
            return null;
        }

        /// <summary>
        /// 读 runtime\options.ini：先铺默认值，再让文件里的值覆盖，最后按 Mousse 的校验表逐项检查。
        /// 认不出的键、非法值都不会让启动失败 —— 记一条提示，退回默认值。
        /// </summary>
        public static Dictionary<string, string> ReadOptions(string root, List<string> notes)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (NerrLaunchOption o in LaunchOptions) values[o.Key] = o.Default;
            values["heap_upload_worker"] = "on";

            string path = OptionsPath(root);
            if (File.Exists(path))
            {
                string[] lines;
                try { lines = File.ReadAllLines(path, Encoding.UTF8); }
                catch (Exception) { lines = new string[0]; }

                foreach (string raw in lines)
                {
                    string line = raw.Split(';', '#')[0].Trim();
                    if (line.Length == 0) continue;
                    string[] parts = line.Split(new[] { '=' }, 2);
                    string key = parts[0].Trim();
                    if (parts.Length != 2 || !values.ContainsKey(key))
                    {
                        if (notes != null) notes.Add("Nerr：runtime\\options.ini 里有认不出的项目「" + line + "」，已忽略。");
                        continue;
                    }
                    values[key] = parts[1].Trim().ToLowerInvariant();
                }
            }

            foreach (KeyValuePair<string, string> rule in Validation)
            {
                string value;
                if (!values.TryGetValue(rule.Key, out value)) continue;
                if (Regex.IsMatch(value ?? string.Empty, rule.Value)) continue;

                NerrLaunchOption option = OptionByKey(rule.Key);
                string fallback = option != null ? option.Default : "on";
                if (notes != null)
                    notes.Add("Nerr：runtime\\options.ini 里的 " + rule.Key + " = " + value + " 不是合法取值，本次按 " + fallback + " 处理。");
                values[rule.Key] = fallback;
            }

            return values;
        }

        public static string Value(Dictionary<string, string> options, string key)
        {
            string v;
            return options.TryGetValue(key, out v) ? v : string.Empty;
        }

        public static bool IsOn(Dictionary<string, string> options, string key)
        {
            return string.Equals(Value(options, key), "on", StringComparison.OrdinalIgnoreCase);
        }

        // ====================================================================== 目录设置文件

        private static string ReadDirectorySetting(string root, string file)
        {
            try
            {
                if (!File.Exists(file)) return string.Empty;
                string text = File.ReadAllText(file, Encoding.UTF8).Trim();
                if (text.Length == 0) return string.Empty;
                if (!text.StartsWith(".\\", StringComparison.Ordinal)) return text;
                return Path.GetFullPath(Path.Combine(root, text));
            }
            catch (Exception) { return string.Empty; }
        }

        private static string StoreDirectorySetting(string root, string path)
        {
            if (!Within(path, root)) return path;
            return "." + path.Substring(root.Length);
        }

        private static void WriteDirectorySetting(string root, string file, string path)
        {
            try
            {
                string tmp = file + "." + Guid.NewGuid().ToString("N") + ".part";
                try
                {
                    File.WriteAllText(tmp, StoreDirectorySetting(root, path) + Environment.NewLine,
                        new UTF8Encoding(false));
                    if (File.Exists(file)) File.Replace(tmp, file, null);
                    else File.Move(tmp, file);
                }
                finally
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
            }
            catch (Exception) { }
        }

        private static bool Within(string path, string folder)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(folder)) return false;
            string p = path.TrimEnd('\\', '/');
            string f = folder.TrimEnd('\\', '/');
            if (string.Equals(p, f, StringComparison.OrdinalIgnoreCase)) return true;
            return p.StartsWith(f + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try
            {
                return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'),
                                      Path.GetFullPath(b).TrimEnd('\\', '/'),
                                      StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        public static bool HasCompleteStreamline(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            foreach (string file in new[]
            {
                "sl.interposer.dll", "sl.common.dll", "sl.dlss_g.dll", "sl.reflex.dll", "sl.pcl.dll", "nvngx_dlssg.dll"
            })
            {
                if (!File.Exists(Path.Combine(path, file))) return false;
            }
            return true;
        }

        /// <summary>
        /// Mousse 对缓存目录的校验：必须是本机磁盘上已存在的目录、路径上不能有链接、
        /// 不能和 bin / data / logs 互相包含、不能落在游戏目录里（除非在 runtime\ 里）、
        /// 也不能和默认缓存互相包含。返回 null 表示不合规。
        /// </summary>
        private static string ValidateCacheFolder(string root, string path, string gameDir, out string error)
        {
            error = null;
            if (!Regex.IsMatch(path ?? string.Empty, "^[A-Za-z]:[\\\\/][^\\r\\n]+$") ||
                (path.Length > 2 && path.Substring(2).Contains(":")))
            {
                error = "不是本机磁盘上的绝对路径";
                return null;
            }

            string full = Path.GetFullPath(path).TrimEnd('\\', '/');
            if (full.Length <= 3 || !Directory.Exists(full))
            {
                error = "目录不存在";
                return null;
            }

            try
            {
                for (DirectoryInfo dir = new DirectoryInfo(full); dir != null; dir = dir.Parent)
                    if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        error = "目录路径里有链接";
                        return null;
                    }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }

            string[] forbidden = { Bin(root), Data(root), MaxVisualsData(root), Logs(root) };
            foreach (string f in forbidden)
            {
                if (Within(full, f) || Within(f, full))
                {
                    error = "和程序 / 存档 / 日志目录混在一起";
                    return null;
                }
            }

            if (!string.IsNullOrEmpty(gameDir))
            {
                string title = Path.Combine(gameDir, TitleName);
                if ((Within(full, gameDir) || Within(title, full)) && !Within(full, Package(root)))
                {
                    error = "在游戏目录里";
                    return null;
                }
            }

            string defaultCache = DefaultCache(root);
            if (!SamePath(full, defaultCache) && (Within(full, defaultCache) || Within(defaultCache, full)))
            {
                error = "和本版默认缓存目录互相包含";
                return null;
            }

            return full;
        }

        /// <summary>
        /// 决定这次用哪个缓存目录：优先沿用 Nerr 自己写过的 cache-dir-v5.txt；
        /// 没写过就尝试统一到启动器的 cache\nerr\Nerr-v5-cache（必须通过 Nerr 的校验）；
        /// 都不行就用内核自带的 runtime\cache-v5。
        /// </summary>
        public static string ResolveCache(string root, AppPaths paths, string gameDir, List<string> notes)
        {
            string defaultCache = DefaultCache(root);
            string configured = ReadDirectorySetting(root, CacheConfig(root));

            if (configured.Length > 0)
            {
                if (!Directory.Exists(configured))
                {
                    if (notes != null) notes.Add("Nerr：原来设的缓存目录找不到了，本次用本版默认缓存。");
                    return defaultCache;
                }

                bool isDefault = SamePath(configured, defaultCache);
                string name = Path.GetFileName(configured.TrimEnd('\\', '/'));
                if (!isDefault && !string.Equals(name, CustomCacheName, StringComparison.OrdinalIgnoreCase))
                {
                    if (notes != null) notes.Add("Nerr：自定义缓存目录必须叫 " + CustomCacheName + "，本次用本版默认缓存。");
                    return defaultCache;
                }

                string error;
                string ok = ValidateCacheFolder(root, configured, gameDir, out error);
                if (ok != null) return ok;
                if (notes != null) notes.Add("Nerr：缓存目录 " + configured + " 不合规（" + error + "），本次用本版默认缓存。");
                return defaultCache;
            }

            if (paths != null)
            {
                string unified = Path.Combine(paths.CacheDirFor("nerr"), CustomCacheName);
                try
                {
                    Directory.CreateDirectory(unified);
                    string error;
                    string ok = ValidateCacheFolder(root, unified, gameDir, out error);
                    if (ok != null)
                    {
                        WriteDirectorySetting(root, CacheConfig(root), ok);
                        if (notes != null) notes.Add("Nerr：编译缓存已统一到 " + ok + "。");
                        return ok;
                    }
                    if (notes != null)
                        notes.Add("Nerr：启动器缓存目录不满足它的要求（" + error + "），本次用内核自带的 cache-v5。");
                }
                catch (Exception ex)
                {
                    if (notes != null) notes.Add("Nerr：没能建启动器缓存目录（" + ex.Message + "），本次用内核自带的 cache-v5。");
                }
            }

            return defaultCache;
        }

        /// <summary>把启动器设的游戏目录同步给 Nerr 自己的 game-dir.txt（它自带的界面也读这个）。</summary>
        public static void SyncGameDir(string root, string gameDir)
        {
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(gameDir)) return;
            try
            {
                string file = GameDirFile(root);
                string current = File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8).Trim() : string.Empty;
                if (string.Equals(current, gameDir, StringComparison.OrdinalIgnoreCase)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, gameDir + Environment.NewLine, new UTF8Encoding(false));
            }
            catch (Exception) { }
        }

        // ====================================================================== Menyoo

        public static string MenyooVersion(string root)
        {
            try
            {
                string[] lines = File.ReadAllLines(MenyooVersionPath(root));
                return lines.Length > 0 ? lines[0].Trim() : string.Empty;
            }
            catch (Exception) { return string.Empty; }
        }

        public static string MenyooExpectedProxyHash(string root)
        {
            try
            {
                string[] lines = File.ReadAllLines(MenyooVersionPath(root));
                if (lines.Length > 2 && Regex.IsMatch(lines[2].Trim(), "^[0-9A-Fa-f]{64}$")) return lines[2].Trim();
            }
            catch (Exception) { }
            return MenyooProxySha256;
        }

        public static bool MenyooInstalled(string root)
        {
            if (File.Exists(MenyooConfig(root)) || File.Exists(ActiveProxy(root))) return true;
            return File.Exists(StoredProxy(root));
        }

        private static bool HashMatches(string path, string expected)
        {
            try
            {
                if (!File.Exists(path)) return false;
                return string.Equals(Fs.Sha256File(path), expected, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        private static string RejectedMenyooProxy(string root)
        {
            string dir = Path.Combine(Package(root), "mods", "Menyoo", "rejected");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "dxgi-" + Guid.NewGuid().ToString("N") + ".dll");
        }

        /// <summary>把 Menyoo 的 dxgi.dll 代理从 runtime\mods\Menyoo 挪到 runtime\bin（和 Mousse 一样带哈希校验）。</summary>
        private static bool ActivateMenyooProxy(string root, string expected, out string error)
        {
            error = null;
            string active = ActiveProxy(root);
            string stored = StoredProxy(root);
            string recovery = RecoveryProxy(root);

            if (HashMatches(active, expected)) return true;

            string source = HashMatches(stored, expected) ? stored : recovery;
            if (source == recovery && !HashMatches(recovery, expected))
            {
                // 恢复文件也不对：只能指望当前挂着的或停着的那份
                string candidate = File.Exists(active) ? active : stored;
                if (!HashMatches(candidate, expected))
                {
                    error = "Menyoo 的 dxgi.dll 校验没通过（期望 " + expected.Substring(0, 12) + "…）";
                    return false;
                }
                source = stored;
            }

            try
            {
                if (source == stored)
                {
                    if (File.Exists(active)) File.Replace(stored, active, RejectedMenyooProxy(root));
                    else File.Move(stored, active);
                    return true;
                }

                string tmp = active + "." + Guid.NewGuid().ToString("N") + ".part";
                try
                {
                    File.Copy(source, tmp);
                    if (!HashMatches(tmp, expected))
                    {
                        error = "Menyoo 恢复文件校验没通过";
                        return false;
                    }
                    if (File.Exists(active)) File.Replace(tmp, active, RejectedMenyooProxy(root));
                    else File.Move(tmp, active);
                }
                finally
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>把代理从 runtime\bin 停回 runtime\mods\Menyoo（关掉修改器时做）。</summary>
        private static bool ParkMenyooProxy(string root, string expected, out string error)
        {
            error = null;
            string active = ActiveProxy(root);
            string stored = StoredProxy(root);
            string recovery = RecoveryProxy(root);

            if (!File.Exists(active)) return true;

            try
            {
                if (!HashMatches(active, expected))
                {
                    if (!HashMatches(stored, expected) && !HashMatches(recovery, expected))
                    {
                        error = "runtime\\bin\\dxgi.dll 不是 Menyoo 的代理，已挪到 rejected。";
                    }
                    File.Move(active, RejectedMenyooProxy(root));
                    return error == null;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(stored));
                if (File.Exists(stored))
                    File.Replace(active, stored, HashMatches(stored, expected) ? null : RejectedMenyooProxy(root));
                else
                    File.Move(active, stored);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        // ====================================================================== 启动翻译

        public enum Mode { Play, Warm }

        /// <summary>
        /// 版本补丁：通用路（CoreManager.ApplyToPlan）已经把主程序、工作目录、参数骨架和目录变量都摆好了，
        /// 这里只补 v5 自己那几处 —— --console / --stream-budget、options.ini → LARP_* 的翻译、
        /// 缓存校验、Streamline / 多帧生成解锁 / Menyoo 代理、会话日志目录。
        /// 启动器四个页面上那套 LARP_* 开关照旧生效（通用路不清它们），v5 自己算出来的同名变量在这里覆盖。
        /// </summary>
        public static void PostPlan(LaunchPlan plan, InstalledCore core, AppPaths paths,
                                    LauncherSettings settings, LauncherPrefs prefs, bool warm)
        {
            if (plan == null || core == null) return;
            string root = core.Root;
            if (!IsV5(root)) return;

            string gameDir = settings != null ? settings.GameDir : null;
            if (string.IsNullOrEmpty(gameDir)) return;
            string title = Path.Combine(gameDir, TitleName);

            var notes = plan.Notes;
            var options = ReadOptions(root, notes);
            Mode mode = warm ? Mode.Warm : Mode.Play;
            bool play = mode == Mode.Play;

            // ---- 关键文件
            foreach (string file in new[]
            {
                Engine(root), Path.Combine(Bin(root), "SDL3.dll"), Path.Combine(Bin(root), "D3D12", "D3D12Core.dll")
            })
            {
                if (File.Exists(file)) continue;
                if (notes != null) notes.Add("Nerr：运行组件缺少 " + Path.GetFileName(file) + "。");
            }

            string shaderReplace = Path.Combine(Bin(root),
                IsRayTracingOff(root) ? "shader-replace-rt-off" : "shader-replace");
            if (!Directory.Exists(shaderReplace) && notes != null)
                notes.Add("Nerr：缺少当前光追模式对应的替换着色器目录 " + Path.GetFileName(shaderReplace) + "。");

            // ---- HDR 插件完整性
            if (IsOn(options, "hdr_larp"))
            {
                string hdr = HdrDir(root);
                if (!HashMatches(Path.Combine(hdr, "larp-hdr.addon64"), HdrAddonSha256) ||
                    !HashMatches(Path.Combine(hdr, "ReShade64.dll"), ReShadeSha256))
                {
                    if (notes != null) notes.Add("Nerr：HDR 调节菜单需要的插件没通过完整性校验，本次不加载 HDR 插件。");
                    options["hdr_larp"] = "off";
                }
            }

            // ---- 游戏目录同步给 Nerr 自己的界面
            SyncGameDir(root, gameDir);

            // ---- 缓存：优先它在 cache-dir-v5.txt 里写的自定义目录（要过它自己的校验），否则沿用通用路给的 runtime\cache-v5
            string cache = ResolveCache(root, paths, gameDir, notes);
            string consoleModel = Value(options, "console_model");
            string activeCache = CacheFor(cache, consoleModel);

            // ---- 存档 / 游戏设置：通用路已经强制成启动器的 gamedata（并把 runtime\data 做成联接）
            try
            {
                string shared = CoreData.GameDataRoot(paths);
                if (notes != null && !SamePath(shared, Data(root)))
                    notes.Add("Nerr：存档 / 游戏设置已强制共用启动器的 gamedata 目录（内核自己写过的 data-dir.txt 本次不生效）。");
            }
            catch (Exception) { }

            // ---- 参数：通用路给的是 run <exe> --execute [附加参数] -- -skipToIIS，这里在 --execute 后面插 v5 的
            int at = plan.Args.IndexOf("--execute");
            at = at < 0 ? plan.Args.Count : at + 1;
            var insert = new List<string> { "--console", consoleModel };
            string budget = Value(options, "stream_budget");
            if (!string.Equals(budget, "default", StringComparison.OrdinalIgnoreCase) && budget.Length > 0)
            {
                insert.Add("--stream-budget");
                insert.Add(budget);
            }
            plan.Args.InsertRange(at, insert);
            plan.Title = "Nerr v5 · " + consoleModel;

            // ---- 环境变量：MENYOO_ / RESHADE_ 归 v5 自己管（它内置 Menyoo 和 HDR 插件），先清掉启动器那套；
            //      LARP_* 保留四个页面写的值，v5 自己算出来的同名变量在下面覆盖。
            var stale = new List<string>();
            foreach (string key in plan.Env.Keys)
                if (key.StartsWith("MENYOO_", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("RESHADE_", StringComparison.OrdinalIgnoreCase))
                    stale.Add(key);
            foreach (string key in stale) plan.Env.Remove(key);

            var env = plan.Env;
            env["LARP_CACHE_DIR"] = activeCache;
            env["LARP_GAME_DIR"] = gameDir;
            env["LARP_LANGUAGE"] = ReadLanguage(root);
            env["LARP_DLSS_PATH"] = Path.Combine(Bin(root), "dlss");
            env["LARP_FSR_PATH"] = Path.Combine(Bin(root), "fsr");

            // 通用路给的两个路径指的是内置 larp 自己的文件，v5 有自己的一套：
            //   · 按键 —— v5 读的是 runtime\controls.ini（启动器「按键设置」页改的也是它），必须指过去，
            //     不然会用内置 larp 的 controls.ini，Nerr 的键位和这里改的都不生效；
            //   · 替换着色器 —— v5 自己的启动器从不设这个变量，它按 bin 下的 shader-replace /
            //     shader-replace-rt-off 自己解析；留着启动器那份会让它去用内置 larp 的着色器。
            env["LARP_CONTROLS_INI"] = BindingsFile(root);
            env.Remove("LARP_SHADER_REPLACE");

            if (IsOn(options, "hdr_larp"))
            {
                env["LARP_HDR_ADDON"] = "1";
                env["LARP_HDR"] = "1";
                env["RESHADE_BASE_PATH_OVERRIDE"] = HdrDir(root);
            }

            string log = LogBase;

            if (!string.Equals(Value(options, "frame_rate"), "menu", StringComparison.OrdinalIgnoreCase))
                env["LARP_FRAME_RATE"] = Value(options, "frame_rate");
            if (!string.Equals(Value(options, "recording_threads"), "default", StringComparison.OrdinalIgnoreCase))
                env["LARP_SUBRENDER_WORKERS"] = Value(options, "recording_threads");
            if (!string.Equals(Value(options, "audio_gain"), "default", StringComparison.OrdinalIgnoreCase))
                env["LARP_DSP_GAIN"] = Value(options, "audio_gain");
            if (string.Equals(Value(options, "audio_reverb"), "off", StringComparison.OrdinalIgnoreCase))
                env["LARP_DSP_CONVOLVE"] = "0";
            if (string.Equals(Value(options, "mouse_camera"), "direct", StringComparison.OrdinalIgnoreCase))
                env["LARP_MOUSE_CAMERA"] = "direct";
            if (string.Equals(Value(options, "map_mouse"), "off", StringComparison.OrdinalIgnoreCase))
                env["LARP_MAP_MOUSE"] = "0";
            if (IsOn(options, "caps_driving")) env["LARP_CAPS_DRIVING"] = "1";
            if (string.Equals(Value(options, "vignette"), "off", StringComparison.OrdinalIgnoreCase))
                env["LARP_NO_VIGNETTE"] = "1";
            if (string.Equals(Value(options, "screen_gradient"), "off", StringComparison.OrdinalIgnoreCase))
                env["LARP_NO_SCREEN_GRADIENT"] = "1";
            if (play && string.Equals(Value(options, "aim_vignette"), "off", StringComparison.OrdinalIgnoreCase))
                env["LARP_NO_AIM_VIGNETTE"] = "1";

            if (play)
            {
                if (IsOn(options, "bind_fast")) env["LARP_BIND_FAST"] = "1";

                if (IsOn(options, "native_truekeys"))
                {
                    env["LARP_NATIVE_INPUT"] = "1";
                    env["LARP_MOUSSE_KEYBOARD"] = "1";
                    env["LARP_CONTROLS"] = "mnk";
                    log += ",larp::truekeys=info";
                }
                else
                {
                    env["LARP_CONTROLS"] = "pad";
                }

                log += LogPlayExtra;

                string backend = ReadSettingsValue(root, "framegen_backend");
                if (backend != null) backend = backend.Trim().ToLowerInvariant();
                if (backend != "streamline" && backend != "skodar" && backend != "legacy")
                    backend = Value(options, "framegen_backend");
                env["LARP_FRAMEGEN_BACKEND"] = backend;

                if (!string.Equals(Value(options, "dlss_preset"), "default", StringComparison.OrdinalIgnoreCase))
                    env["LARP_DLSS_PRESET"] = Value(options, "dlss_preset");
                if (!string.Equals(Value(options, "ds_haptics"), "auto", StringComparison.OrdinalIgnoreCase))
                    env["LARP_DS_HAPTICS"] = IsOn(options, "ds_haptics") ? "1" : "0";
                if (!string.Equals(Value(options, "haptics_gain"), "default", StringComparison.OrdinalIgnoreCase))
                    env["LARP_HAPTICS_GAIN_DB"] = Value(options, "haptics_gain");

                env["LARP_PIPELINE_WAIT"] = string.Equals(Value(options, "pipeline_preload"), "drawn", StringComparison.OrdinalIgnoreCase)
                    ? Value(options, "shader_wait") : "full";
                env["LARP_PIPELINE_PRELOAD"] = string.Equals(Value(options, "pipeline_preload"), "ram", StringComparison.OrdinalIgnoreCase)
                    ? "keep" : Value(options, "pipeline_preload");
                env["LARP_RECORD_SIDE"] = IsOn(options, "reserve_render_cores") ? "1" : "0";
                string patch = IsOn(options, "console_instruction_patch") ? "1" : "0";
                env["LARP_PATCH_WAITS"] = patch;
                env["LARP_PATCH_CLZERO"] = patch;
                log += LogRecordSide;

                if (!string.Equals(Value(options, "send_as_prepared"), "off", StringComparison.OrdinalIgnoreCase))
                {
                    env["LARP_SEND_AS_PREPARED"] = IsOn(options, "send_as_prepared") ? "1" : "report";
                    log += ",larp_gpu::host::sendprep=info";
                }

                env["LARP_WEATHER"] = Value(options, "weather");
                env["LARP_XMA_CARRY"] = IsOn(options, "xma_carry") ? "1" : "0";
                env["LARP_FILLED_LEVELS"] = IsOn(options, "filled_texture_mips") ? "1" : "0";
                env["LARP_SUBMISSION_TIMING"] = IsOn(options, "submission_timing") ? "1" : "0";
                env["LARP_FAST_HEAP_TABLES"] = IsOn(options, "fast_heap_tables") ? "1" : "0";
                env["LARP_DESCRIPTOR_STRIPES"] = IsOn(options, "descriptor_stripes") ? "1" : "0";
                env["LARP_OPT_RELEASE_HELD"] = IsOn(options, "release_uploads") ? "1" : "0";
                env["LARP_CULL_FIRST"] = IsOn(options, "protect_culling") ? "1" : "0";
            }

            if (play && IsOn(options, "retain_drawn_pipelines")) env["LARP_RETAIN_DRAWN_PIPELINES"] = "1";
            if (play && IsOn(options, "keep_graphics")) env["LARP_KEEP_GRAPHICS"] = "1";
            if (!warm && IsOn(options, "auto_pipeline_priority")) env["LARP_AUTO_PIPELINE_PRIORITY"] = "1";

            bool drawn = string.Equals(Value(options, "pipeline_preload"), "drawn", StringComparison.OrdinalIgnoreCase);
            bool selective = IsOn(options, "selective_preload");
            if (play && drawn && selective)
            {
                env["LARP_SELECTIVE_PRELOAD"] = "1";
                if (IsOn(options, "first_full_preload") && env["LARP_PIPELINE_WAIT"] == "full")
                    env["LARP_FIRST_FULL_PRELOAD"] = PreviousEngineSha256;
            }
            if (play && drawn && IsOn(options, "compact_startup") && selective)
                env["LARP_COMPACT_STARTUP"] = "1";

            if (IsOn(options, "ordered_samplers")) env["LARP_ORDERED_SAMPLERS"] = "1";

            if (play && IsOn(options, "driver_cache_trim"))
            {
                env["LARP_DRIVER_CACHE_TRIM"] = "60";
                log += ",larp_gpu::drivercache=info";
            }

            if (warm) env["LARP_PIPELINE_FAST_WARM"] = "1";

            if (play && !IsOn(options, "native_truekeys") &&
                File.Exists(Path.Combine(Bin(root), "input_icons_ps5.gfx")))
                env["LARP_PS5_PROMPTS"] = "1";

            // ---- Streamline
            string streamline = ReadDirectorySetting(root, StreamlineConfig(root));
            if (!HasCompleteStreamline(streamline)) streamline = Path.Combine(Bin(root), "streamline");
            if (File.Exists(Path.Combine(streamline, "sl.interposer.dll")))
                env["LARP_STREAMLINE_DIR"] = streamline;

            // ---- 多帧生成解锁工具（要自己放 runtime\bin\mfg\mfgunlocker.dll）
            if (IsOn(options, "mfg_unlocker"))
            {
                string dll = MfgUnlockerDll(root);
                if (!env.ContainsKey("LARP_STREAMLINE_DIR") || !File.Exists(dll))
                {
                    if (notes != null)
                        notes.Add("Nerr：多帧生成解锁工具需要完整的 Streamline 和 runtime\\bin\\mfg\\mfgunlocker.dll，本次不启用。");
                }
                else
                {
                    env["LARP_MFG_UNLOCKER_DLL"] = dll;
                }
            }

            env["LARP_LOG"] = log;

            // ---- 会话日志目录（Nerr 自己按「模式-时间-pid」建）
            try
            {
                string sessionLog = Path.Combine(Logs(root),
                    (warm ? "Warm" : "Play") + "-" +
                    DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" +
                    Process.GetCurrentProcess().Id);
                Directory.CreateDirectory(sessionLog);
                env["LARP_SESSION_LOG_DIR"] = sessionLog;
            }
            catch (Exception) { }

            // ---- Menyoo（内置 3.4.1，走 dxgi.dll 代理）
            ConfigureTrainer(root, IsOn(options, "menyoo"), title, env, notes);
        }

        private static void ConfigureTrainer(string root, bool enabled, string title,
                                             Dictionary<string, string> env, List<string> notes)
        {
            string expected = MenyooExpectedProxyHash(root);

            if (!enabled)
            {
                string error;
                if (!ParkMenyooProxy(root, expected, out error) && notes != null && error != null)
                    notes.Add("Nerr：" + error);
                return;
            }

            if (!HashMatches(title, MenyooTitleSha256))
            {
                if (notes != null)
                    notes.Add("Nerr：游戏主程序和内置 Menyoo 3.4.1 要求的版本对不上，本次不挂载修改器。");
                string parkError;
                ParkMenyooProxy(root, expected, out parkError);
                return;
            }

            if (!File.Exists(MenyooConfig(root)))
            {
                if (notes != null) notes.Add("Nerr：缺少 Menyoo 的配置文件（runtime\\bin\\menyooStuff\\menyooConfig.ini），本次不挂载修改器。");
                string parkError;
                ParkMenyooProxy(root, expected, out parkError);
                return;
            }

            string error2;
            if (!ActivateMenyooProxy(root, expected, out error2))
            {
                if (notes != null) notes.Add("Nerr：Menyoo 没挂上（" + (error2 ?? "未知原因") + "）。");
                return;
            }

            env["MENYOO_DX12"] = "1";
            env["MENYOO_DX12_DIR"] = MenyooStuff(root);
        }

        /// <summary>光追预编译用：runtime\data\7952987A\settings.ini 里的 ray_tracing。</summary>
        public static bool IsRayTracingOff(string root)
        {
            string value = ReadSettingsValue(root, "ray_tracing");
            if (value == null) return false;
            value = value.Trim();
            if (string.Equals(value, "off", StringComparison.OrdinalIgnoreCase)) return true;
            double number;
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                return Math.Abs(number) < 0.0001;
            return false;
        }

        private static string ReadLanguage(string root)
        {
            string value = ReadSettingsValue(root, "language");
            if (!string.IsNullOrWhiteSpace(value) &&
                !string.Equals(value.Trim(), "default", StringComparison.OrdinalIgnoreCase))
                return value.Trim();
            return "zh-CN";
        }

        /// <summary>读共用游戏设置文件里的一个键（不区分段，Nerr 的引擎设置都在 picture / untested 两段）。</summary>
        public static string ReadSettingsValue(string root, string key)
        {
            try
            {
                string path = SettingsFile(root);
                if (!File.Exists(path)) return null;
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                    if (line[0] == '[') continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    if (!string.Equals(line.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase)) continue;
                    return line.Substring(eq + 1).Trim();
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>把一个引擎设置写进共用游戏设置文件（保留注释和顺序，原地写）。</summary>
        public static void WriteSettingsValue(string root, NerrEngineSetting setting, string value)
        {
            string path = SettingsFile(root);
            IniFile ini = IniFile.Load(path);
            ini.SetLast(setting.Section, setting.Key, value ?? string.Empty);
            ini.SaveInPlace();
        }

    }
}
