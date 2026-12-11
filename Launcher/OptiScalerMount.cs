using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// OptiScaler（A 卡 XeSS 多帧生成）的挂载模块。
    ///
    /// 载荷只放在启动器自己的 optiscaler\ 目录里。内核那边只有两种状态：
    /// 文件在（= 启用）或者文件不在（= 关闭），没有任何「开关文件」「配置项」留在内核里，
    /// 换内核、重装内核都不会留下半套东西。
    ///
    /// 「哪些内核已启用」记在启动器这边（state\optiscaler.ini 的 [cores] 段），
    /// 所以内核更新把它冲掉之后，启动器按这份记录自动装回去；用户也可以随时在界面上关掉。
    /// </summary>
    internal static class OptiScalerMount
    {
        /// <summary>代理名候选，按优先级。OptiScaler 放到哪个名字上都会自己接管加载。</summary>
        internal static readonly string[] ProxyNames =
        {
            "dxgi.dll", "winmm.dll", "version.dll", "dinput8.dll", "d3d12.dll"
        };

        /// <summary>载荷里必须有的文件（少一个就不算完整）。</summary>
        internal static readonly string[] RequiredPayload =
        {
            "OptiScaler.dll", "OptiScaler.ini", "fakenvapi.dll", "fakenvapi.ini",
            "libxess_fg.dll", "libxell.dll", Path.Combine("D3D12_Optiscaler", "D3D12Core.dll")
        };

        /// <summary>装进内核时一起拷过去的运行库（主 DLL 会改名成代理名，单独处理）。</summary>
        private static readonly string[] SideFiles =
        {
            "fakenvapi.dll", "fakenvapi.ini", "libxess_fg.dll", "libxell.dll"
        };

        /// <summary>配置文件。移除时先备份，装回来时优先用备份，让人调过的选项不白调。</summary>
        internal static readonly string[] ConfigFiles = { "OptiScaler.ini", "fakenvapi.ini" };

        /// <summary>备份的那份是不是我们这套汉化配置（别把人家自己的英文配置还原进来）。</summary>
        private static bool LooksLikeChineseIni(string path)
        {
            try
            {
                string head;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(fs, Encoding.UTF8, true))
                {
                    var buf = new char[4096];
                    int n = reader.Read(buf, 0, buf.Length);
                    head = new string(buf, 0, n);
                }
                foreach (char ch in head)
                    if (ch >= 0x4E00 && ch <= 0x9FFF) return true;
                return false;
            }
            catch (Exception) { return false; }
        }

        /// <summary>配置备份目录。</summary>
        internal static string BackupRoot(AppPaths paths)
        {
            return Path.Combine(paths.BackupsRoot, "optiscaler");
        }

        private static void BackupConfig(AppPaths paths, string coreId, string src, string iniName)
        {
            try
            {
                string dir = Path.Combine(BackupRoot(paths), coreId ?? "core");
                Directory.CreateDirectory(dir);
                File.Copy(src, Path.Combine(dir, iniName), true);
            }
            catch (Exception) { }
        }

        /// <summary>内核里这份配置是不是 OptiScaler 的（认键名，不认整份哈希，用户改过也认得出）。</summary>
        private static bool IsOptiScalerConfig(string path)
        {
            try
            {
                if (!File.Exists(path)) return false;
                if (new FileInfo(path).Length > 512 * 1024) return false;
                string text;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(fs, Encoding.UTF8, true))
                    text = reader.ReadToEnd();
                if (text.IndexOf("[Upscalers]", StringComparison.OrdinalIgnoreCase) < 0) return false;
                return text.IndexOf("OptiScaler", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       text.IndexOf("Dx12Upscaler", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (Exception) { return false; }
        }

        internal const string StateSection = "cores";

        internal static string PayloadRoot(AppPaths paths)
        {
            return Path.Combine(paths.ExeDir, "optiscaler");
        }

        internal static string PayloadDll(AppPaths paths)
        {
            return Path.Combine(PayloadRoot(paths), "OptiScaler.dll");
        }

        internal static string StatePath(AppPaths paths)
        {
            return Path.Combine(paths.StateRoot, "optiscaler.ini");
        }

        /// <summary>启动器自带的载荷全不全。</summary>
        internal static bool PayloadReady(AppPaths paths)
        {
            try
            {
                string root = PayloadRoot(paths);
                foreach (string f in RequiredPayload)
                    if (!File.Exists(Path.Combine(root, f))) return false;
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>载荷里的主 DLL 指纹，用来判断内核里那个代理 DLL 是不是我们放的。</summary>
        private static string _payloadHash;

        private static string PayloadHash(AppPaths paths)
        {
            if (!string.IsNullOrEmpty(_payloadHash)) return _payloadHash;
            try { _payloadHash = HashFile(PayloadDll(paths)); }
            catch (Exception) { _payloadHash = string.Empty; }
            return _payloadHash;
        }

        private static string HashFile(string path)
        {
            using (var sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", string.Empty);
        }

        // ------------------------------------------------------------------ 状态

        internal sealed class Mount
        {
            public string CoreId = string.Empty;
            public string CoreTitle = string.Empty;
            public string ProgramDir = string.Empty;

            /// <summary>内核里那个代理 DLL 的名字；没装就是空。</summary>
            public string ProxyName = string.Empty;

            /// <summary>代理名位置上有文件，但不是我们这份（比如内核自带的 dxgi）。</summary>
            public bool ProxyTaken;

            /// <summary>这套文件是不是全齐（主 DLL + 运行库 + 配置 + D3D12 运行库）。</summary>
            public bool Complete;

            /// <summary>启动器这边记为「启用」。</summary>
            public bool Enabled;

            /// <summary>界面上给这个内核用的状态文案。</summary>
            public string StateText
            {
                get
                {
                    if (Complete) return "已安装（" + ProxyName + "）";
                    if (ProxyName.Length > 0) return "残留不完整（" + ProxyName + "），建议移除后重装";
                    return "未安装";
                }
            }
        }

        private static bool LooksLikeOurs(AppPaths paths, string path)
        {
            try
            {
                string hash = PayloadHash(paths);
                if (hash.Length > 0 && string.Equals(HashFile(path), hash, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch (Exception) { }

            // 指纹对不上（用户升级过 OptiScaler）就看产品名，避免把内核自带的 dxgi 当成我们的。
            try
            {
                var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
                string text = (info.ProductName ?? string.Empty) + " " + (info.FileDescription ?? string.Empty) + " " +
                              (info.OriginalFilename ?? string.Empty);
                if (text.IndexOf("OptiScaler", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            catch (Exception) { }

            try
            {
                var head = new byte[Math.Min(2 * 1024 * 1024, (int)new FileInfo(path).Length)];
                int read = 0;
                using (FileStream fs = File.OpenRead(path))
                {
                    int n;
                    while (read < head.Length && (n = fs.Read(head, read, head.Length - read)) > 0) read += n;
                }
                string text = Encoding.ASCII.GetString(head, 0, read);
                return text.IndexOf("OptiScaler", StringComparison.Ordinal) >= 0;
            }
            catch (Exception) { return false; }
        }

        private static IniFile LoadState(AppPaths paths)
        {
            string path = StatePath(paths);
            try
            {
                if (File.Exists(path)) return IniFile.Load(path);
            }
            catch (Exception) { }
            return null;
        }

        internal static bool IsEnabled(AppPaths paths, string coreId)
        {
            if (string.IsNullOrEmpty(coreId)) return false;
            IniFile ini = LoadState(paths);
            if (ini == null) return false;
            try { return string.Equals(ini.Get(StateSection, coreId, "").Trim(), "1", StringComparison.Ordinal); }
            catch (Exception) { return false; }
        }

        private static void SetEnabled(AppPaths paths, string coreId, bool on)
        {
            if (string.IsNullOrEmpty(coreId)) return;
            try
            {
                string path = StatePath(paths);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                IniFile ini = LoadState(paths) ?? IniFile.Load(path);
                ini.Set(StateSection, coreId, on ? "1" : "0");
                ini.Save();
            }
            catch (Exception) { }
        }

        /// <summary>记为启用的内核 id 列表。</summary>
        internal static List<string> EnabledCores(AppPaths paths)
        {
            var list = new List<string>();
            IniFile ini = LoadState(paths);
            if (ini == null) return list;
            try
            {
                foreach (IniEntry e in ini.Entries())
                {
                    if (!string.Equals(e.Section, StateSection, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.Equals((e.Value ?? string.Empty).Trim(), "1", StringComparison.Ordinal)) continue;
                    if (e.Key.Length == 0) continue;
                    if (!list.Contains(e.Key)) list.Add(e.Key);
                }
            }
            catch (Exception) { }
            return list;
        }

        // ------------------------------------------------------------------ 探测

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

        internal static Mount Probe(AppPaths paths, string coreId)
        {
            if (paths == null || string.IsNullOrEmpty(coreId)) return null;
            InstalledCore core;
            try { core = new CoreManager(paths).Find(coreId); }
            catch (Exception) { return null; }
            if (core == null) return null;
            string dir = ProgramDirOf(paths, core);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;

            var m = new Mount
            {
                CoreId = coreId,
                CoreTitle = core.Def != null ? core.Def.Title : coreId,
                ProgramDir = dir,
                Enabled = IsEnabled(paths, coreId)
            };

            foreach (string name in ProxyNames)
            {
                string p = Path.Combine(dir, name);
                if (!File.Exists(p)) continue;
                if (LooksLikeOurs(paths, p))
                {
                    m.ProxyName = name;
                    break;
                }
                m.ProxyTaken = true;
            }

            if (m.ProxyName.Length > 0)
            {
                bool ok = true;
                foreach (string f in SideFiles)
                    if (!File.Exists(Path.Combine(dir, f))) { ok = false; break; }
                if (ok && !File.Exists(Path.Combine(dir, "OptiScaler.ini"))) ok = false;
                if (ok && !File.Exists(Path.Combine(dir, "D3D12_Optiscaler", "D3D12Core.dll"))) ok = false;
                m.Complete = ok;
            }

            return m;
        }

        /// <summary>所有能挂载的内核（有主程序、主程序目录里至少还有一个 exe）。</summary>
        internal static List<Mount> All(AppPaths paths)
        {
            var list = new List<Mount>();
            if (paths == null) return list;
            try
            {
                foreach (InstalledCore core in new CoreManager(paths).List())
                {
                    if (core == null || core.Def == null) continue;
                    string id = core.Def.Id;
                    if (string.IsNullOrEmpty(id)) continue;
                    Mount m = Probe(paths, id);
                    if (m == null) continue;
                    if (list.Exists(x => string.Equals(x.ProgramDir, m.ProgramDir, StringComparison.OrdinalIgnoreCase))) continue;
                    list.Add(m);
                }
            }
            catch (Exception) { }
            return list;
        }

        /// <summary>当前挂了几个内核。</summary>
        internal static int InstalledCount(AppPaths paths)
        {
            int n = 0;
            foreach (Mount m in All(paths)) if (m.Complete) n++;
            return n;
        }

        // ------------------------------------------------------------------ 挂 / 摘

        /// <summary>主程序旁边第一个空着的代理名；都被占了返回空。</summary>
        private static string FreeProxyName(string dir)
        {
            foreach (string name in ProxyNames)
                if (!File.Exists(Path.Combine(dir, name))) return name;
            return string.Empty;
        }

        /// <summary>拷贝载荷到这个内核的主程序旁边。返回给界面看的说明。</summary>
        internal static string Install(AppPaths paths, string coreId, out bool ok)
        {
            ok = false;
            if (!PayloadReady(paths))
                return "启动器自带的 OptiScaler 载荷不完整（缺 optiscaler\\ 下的文件），没法装。";

            Mount m = Probe(paths, coreId);
            if (m == null) return "这个内核没有可挂载的主程序目录。";

            string dir = m.ProgramDir;
            string proxy = m.ProxyName.Length > 0 ? m.ProxyName : FreeProxyName(dir);
            if (proxy.Length == 0)
                return "主程序旁边 " + ProxyNames.Length + " 个代理名都被占用了，没地方放 OptiScaler。";

            var notes = new List<string>();
            try
            {
                string pay = PayloadRoot(paths);

                string proxyDst = Path.Combine(dir, proxy);
                if (!File.Exists(proxyDst) || !LooksLikeOurs(paths, proxyDst))
                {
                    File.Copy(PayloadDll(paths), proxyDst, true);
                    notes.Add("主程序 → " + proxy);
                }

                foreach (string f in SideFiles)
                {
                    string dst = Path.Combine(dir, f);
                    // 配置类的不覆盖：内核里已有 fakenvapi.ini 就按人家的来。
                    if (f.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) && File.Exists(dst)) continue;
                    File.Copy(Path.Combine(pay, f), dst, true);
                }
                notes.Add("运行库 " + SideFiles.Length + " 个");

                // 配置：内核里没有就写。上次移除时备份过用户改的版本，优先还那份。
                string ini = Path.Combine(dir, "OptiScaler.ini");
                if (!File.Exists(ini))
                {
                    string saved = Path.Combine(BackupRoot(paths), coreId ?? "core", "OptiScaler.ini");
                    if (File.Exists(saved) && LooksLikeChineseIni(saved))
                    {
                        File.Copy(saved, ini, true);
                        notes.Add("中文配置（还原你上次改过的）");
                    }
                    else
                    {
                        File.Copy(Path.Combine(pay, "OptiScaler.ini"), ini, true);
                        notes.Add("中文配置");
                    }
                }
                else notes.Add("已有配置，保留不动");

                string d3dDir = Path.Combine(dir, "D3D12_Optiscaler");
                if (!Directory.Exists(d3dDir)) Directory.CreateDirectory(d3dDir);
                File.Copy(Path.Combine(pay, "D3D12_Optiscaler", "D3D12Core.dll"),
                          Path.Combine(d3dDir, "D3D12Core.dll"), true);

                SetEnabled(paths, coreId, true);
                ok = true;
                return "已装到「" + m.CoreTitle + "」：" + string.Join("；", notes.ToArray());
            }
            catch (Exception ex)
            {
                return "安装失败：" + ex.Message;
            }
        }

        /// <summary>把这些文件从这个内核里撤掉，回到「内核里什么都没有」的状态。</summary>
        internal static string Remove(AppPaths paths, string coreId, out bool ok)
        {
            ok = false;
            Mount m = Probe(paths, coreId);
            if (m == null) return "这个内核没有可挂载的主程序目录。";

            string dir = m.ProgramDir;
            var done = new List<string>();
            try
            {
                string pay = PayloadRoot(paths);
                bool ourInstall = false;

                // 代理 DLL：只删我们这份，内核自带的 dxgi 之类绝不碰。
                if (m.ProxyName.Length > 0)
                {
                    string p = Path.Combine(dir, m.ProxyName);
                    if (File.Exists(p) && LooksLikeOurs(paths, p))
                    {
                        File.Delete(p);
                        done.Add("移除 " + m.ProxyName);
                        ourInstall = true;
                    }
                }

                // 配置先留一份：用户改过的值不能因为「点了一下移除」就没了，
                // 下次装回来会自动用这份（内核里那份还是要删干净）。
                foreach (string iniName in ConfigFiles)
                {
                    string src = Path.Combine(dir, iniName);
                    if (!File.Exists(src)) continue;
                    string refIni = Path.Combine(pay, iniName);
                    bool same = File.Exists(refIni) &&
                                string.Equals(HashFile(src), HashFile(refIni), StringComparison.OrdinalIgnoreCase);
                    if (!same) BackupConfig(paths, coreId, src, iniName);
                }

                foreach (string f in SideFiles)
                {
                    string p = Path.Combine(dir, f);
                    if (!File.Exists(p)) continue;
                    // 只删我们放的：自己装的那份，或者和载荷一模一样的。
                    string refFile = Path.Combine(pay, f);
                    bool same = File.Exists(refFile) &&
                                string.Equals(HashFile(p), HashFile(refFile), StringComparison.OrdinalIgnoreCase);
                    if (ourInstall || same)
                    {
                        File.Delete(p);
                        done.Add(f);
                    }
                }

                foreach (string iniName in ConfigFiles)
                {
                    string ini = Path.Combine(dir, iniName);
                    if (!File.Exists(ini)) continue;
                    // 只要它还是一份 OptiScaler 配置就删掉，因为这份配置是我们塞进去的；
                    // 用户改动已经备份，装回来会还原。不是配置就留着别动。
                    if (ourInstall || IsOptiScalerConfig(ini))
                    {
                        File.Delete(ini);
                        done.Add(iniName);
                    }
                }

                string core = Path.Combine(dir, "D3D12_Optiscaler", "D3D12Core.dll");
                if (File.Exists(core)) { File.Delete(core); done.Add("D3D12_Optiscaler"); }
                string d3dDir = Path.Combine(dir, "D3D12_Optiscaler");
                try
                {
                    if (Directory.Exists(d3dDir) && Directory.GetFileSystemEntries(d3dDir).Length == 0)
                        Directory.Delete(d3dDir);
                }
                catch (Exception) { }

                SetEnabled(paths, coreId, false);
                ok = true;
                if (done.Count == 0) return "「" + m.CoreTitle + "」里本来就没有 OptiScaler。";
                return "已从「" + m.CoreTitle + "」移除：" + string.Join("；", done.ToArray());
            }
            catch (Exception ex)
            {
                return "移除失败：" + ex.Message;
            }
        }

        /// <summary>对所有能挂的内核装一遍。返回成功几个。</summary>
        internal static int InstallAll(AppPaths paths, Action<string> log)
        {
            int ok = 0;
            foreach (Mount m in All(paths))
            {
                bool good;
                string msg = Install(paths, m.CoreId, out good);
                if (good) ok++;
                if (log != null) log(msg);
            }
            return ok;
        }

        /// <summary>从所有内核撤掉。返回撤了几个。</summary>
        internal static int RemoveAll(AppPaths paths, Action<string> log)
        {
            int n = 0;
            foreach (Mount m in All(paths))
            {
                bool good;
                string msg = Remove(paths, m.CoreId, out good);
                if (good) n++;
                if (log != null && m.Complete) log(msg);
            }
            return n;
        }

        /// <summary>
        /// 内核装完 / 更新完之后调用：这个内核在启动器这边记着「启用」就自动装回去。
        /// 内核更新会把 bin 里的文件冲掉，靠这一句恢复。
        /// </summary>
        internal static void RestoreToCore(AppPaths paths, string coreId, Action<string> log)
        {
            try
            {
                if (paths == null || string.IsNullOrEmpty(coreId)) return;
                if (!IsEnabled(paths, coreId)) return;
                Mount m = Probe(paths, coreId);
                if (m == null) return;
                if (m.Complete) return;
                bool ok;
                string msg = Install(paths, coreId, out ok);
                if (log != null) log("OptiScaler 自动恢复：" + msg);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// 所有记着「启用」的内核都检查一遍，缺文件的补上。
        /// 内核更新走这条：不用管装的是哪个内核，装完统一收尾。
        /// </summary>
        internal static void RestoreAll(AppPaths paths, Action<string> log)
        {
            if (paths == null) return;
            foreach (string id in EnabledCores(paths))
            {
                try { RestoreToCore(paths, id, log); }
                catch (Exception) { }
            }
        }

        /// <summary>界面上那一行状态汇总。</summary>
        internal static string Describe(AppPaths paths)
        {
            if (!PayloadReady(paths)) return "载荷不完整：optiscaler\\ 下缺文件，功能不可用。";
            int total = All(paths).Count;
            int on = InstalledCount(paths);
            if (total == 0) return "没有可挂载的内核。";
            return "已装 " + on + " / " + total + " 个内核。载荷在启动器自己的 optiscaler\\ 目录，内核里不留开关。";
        }
    }
}
