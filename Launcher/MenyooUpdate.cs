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
    /// 所以启动器不再需要外挂汉化：这里只负责「换版本 + 保留你的配置 + 补齐新版本新增的配置键 + 保留你自己放进 menyooStuff 的文件」。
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
        /// 当前实际生效的那份 menyooStuff：停用状态下是带 .disabled 的那份。
        /// 界面上「打开配置 / 设语言」在停用时也要指到真正存在的那个文件。
        /// </summary>
        private static string StuffRoot(AppPaths paths)
        {
            string live = InstalledStuff(paths);
            if (Directory.Exists(live)) return live;
            string off = live + DisabledSuffix;
            return Directory.Exists(off) ? off : live;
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
            string stuff = StuffRoot(paths);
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

                string newDll = Directory.GetFiles(work, "dxgi.dll", SearchOption.AllDirectories).FirstOrDefault();
                string newStuff = Directory.GetDirectories(work, "menyooStuff", SearchOption.AllDirectories).FirstOrDefault();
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
                string oldStuff = StuffRoot(paths);
                string oldConfig = Path.Combine(oldStuff, "menyooConfig.ini");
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

        // ---------------------------------------------------------------- 配置键补齐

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
