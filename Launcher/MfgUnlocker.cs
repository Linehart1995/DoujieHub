using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DoujieHub.Core;
using SharpCompress.Common;

namespace DoujieHub
{
    /// <summary>
    /// XeSS 补帧外挂（MFG Unlocker）的挂载状态、菜单键和四档开关。
    ///
    /// 解锁器是第三方模块：它得放在运行时的**主程序旁边**才会被加载 —— 要么用运行时自己认的目录
    /// （LARP 系是 bin\mfg\ 或 bin\xemfg\，由 LARP_MFG_UNLOCKER / LARP_MFG_UNLOCKER_DLL 指过去），
    /// 要么把 MFGUnlocker.dll 改名成下面 ProxyNames 里的一个代理名。
    /// 菜单键写在主程序旁边的 RTX40MFG-UI.ini 里： [Overlay] ToggleKey = 十进制虚拟键码。
    /// </summary>
    internal static class MfgUnlocker
    {
        /// <summary>上游支持的代理名：MFGUnlocker.dll 改成其中之一放在主程序旁边，游戏才会自动加载它。</summary>
        internal static readonly string[] ProxyNames =
        {
            "winmm.dll", "version.dll", "dinput8.dll", "dsound.dll", "wininet.dll", "winhttp.dll",
            "d3d9.dll", "d3d10.dll", "d3d11.dll", "d3d12.dll", "dxgi.dll",
            "binkw64.dll", "bink2w64.dll",
            "xinput1_1.dll", "xinput1_2.dll", "xinput1_3.dll", "xinput1_4.dll", "xinput9_1_0.dll", "xinputuap.dll"
        };

        /// <summary>上游 README 写的默认菜单键：F7。</summary>
        internal const int DefaultToggleKey = 118;

        /// <summary>四档开关的取值。</summary>
        internal const string ModeAuto = "auto";
        internal const string ModeForce = "force";
        internal const string ModeOn = "on";
        internal const string ModeOff = "off";

        internal static readonly string[] ModeValues = { ModeAuto, ModeForce, ModeOn, ModeOff };
        internal static readonly string[] ModeLabels =
        {
            "自动（有冲突就关，没冲突就开）",
            "强制开启（缺文件也照挂）",
            "开启（文件齐了才挂）",
            "关闭（不加载解锁器）"
        };

        /// <summary>菜单键候选：只列上游 keybinds_policy.h 允许绑的键（鼠标侧键 + 0x08 以上的虚拟键，扣掉 Esc / Shift / Ctrl / Alt / Win）。</summary>
        internal static readonly int[] KeyValues = BuildKeyValues();

        private static int[] BuildKeyValues()
        {
            var list = new List<int> { 0x05, 0x06, 0x08, 0x13, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2D, 0x2E, 0x90, 0x91 };
            for (int vk = 0x70; vk <= 0x7B; vk++) list.Add(vk);          // F1–F12
            for (int vk = 0x60; vk <= 0x69; vk++) list.Add(vk);          // 小键盘 0–9
            return list.ToArray();
        }

        internal static string[] KeyLabels()
        {
            var labels = new string[KeyValues.Length];
            for (int i = 0; i < KeyValues.Length; i++) labels[i] = KeyName(KeyValues[i]);
            return labels;
        }

        /// <summary>把虚拟键码写成按键名。解锁器自己只认得 Backspace / Mouse 4 / Mouse 5，其余显示 0x%02X。</summary>
        internal static string KeyName(int vk)
        {
            switch (vk)
            {
                case 0x05: return "Mouse 4";
                case 0x06: return "Mouse 5";
                case 0x08: return "BACKSPACE";
                case 0x13: return "PAUSE";
                case 0x21: return "PAGEUP";
                case 0x22: return "PAGEDOWN";
                case 0x23: return "END";
                case 0x24: return "HOME";
                case 0x25: return "LEFT";
                case 0x26: return "UP";
                case 0x27: return "RIGHT";
                case 0x28: return "DOWN";
                case 0x2D: return "INSERT";
                case 0x2E: return "DELETE";
                case 0x90: return "NUMLOCK";
                case 0x91: return "SCROLLLOCK";
            }
            if (vk >= 0x70 && vk <= 0x7B) return "F" + (vk - 0x6F);
            if (vk >= 0x60 && vk <= 0x69) return "NUMPAD" + (vk - 0x60);
            return "0x" + vk.ToString("X2", CultureInfo.InvariantCulture);
        }

        /// <summary>旧版本只写 1 / 0 / 空，这里统一成四档之一。</summary>
        /// <summary>
        /// 启动前由按键设置页算好的「菜单键撞了游戏按键」标记，CoreTweaks 在注入时读它。
        /// 启动器没有窗口上下文时它保持 false，等于按「没冲突」处理。
        /// </summary>
        internal static bool MenuKeyClashes;

        internal static string NormalizeMode(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return ModeOn;
            if (string.Equals(raw, ModeAuto, StringComparison.OrdinalIgnoreCase)) return ModeAuto;
            if (string.Equals(raw, ModeForce, StringComparison.OrdinalIgnoreCase)) return ModeForce;
            if (string.Equals(raw, ModeOff, StringComparison.OrdinalIgnoreCase)) return ModeOff;
            if (string.Equals(raw, "0", StringComparison.Ordinal)) return ModeOff;
            return ModeOn;
        }

        internal static int IndexOfMode(string mode)
        {
            for (int i = 0; i < ModeValues.Length; i++)
                if (string.Equals(ModeValues[i], mode, StringComparison.OrdinalIgnoreCase)) return i;
            return 2;
        }

        // ------------------------------------------------------------------ 挂载状态

        internal sealed class Mount
        {
            public string CoreId = string.Empty;
            public string CoreTitle = string.Empty;
            public string ProgramDir = string.Empty;
            public string UnlockerPath = string.Empty;
            public string XessDir = string.Empty;
            public string StreamlineDir = string.Empty;
            public string IniPath = string.Empty;

            public bool HasUnlocker;
            public bool HasXess;
            public bool HasStreamline;

            /// <summary>已经用哪个代理名挂上了（没有就是空）。</summary>
            public string ProxyName = string.Empty;

            /// <summary>运行时自己认的目录（bin\mfg 或 bin\xemfg）里有解锁器。</summary>
            public bool NativeMount;

            public int ToggleKey = DefaultToggleKey;

            public bool Ready { get { return HasUnlocker && HasXess && (HasStreamline || ProxyName.Length > 0); } }
        }

        /// <summary>查这个内核的挂载情况。找不到主程序就返回 null。</summary>
        internal static Mount Probe(AppPaths paths, string coreId)
        {
            if (paths == null || string.IsNullOrEmpty(coreId)) return null;
            InstalledCore core = null;
            try { core = new CoreManager(paths).Find(coreId); }
            catch (Exception) { return null; }
            if (core == null) return null;

            string program = string.Equals(coreId, "larp", StringComparison.OrdinalIgnoreCase)
                ? paths.LarpExe
                : core.ProgramPath;
            if (string.IsNullOrEmpty(program) || !File.Exists(program))
            {
                // 登记的主程序路径和实际布局对不上时，按指纹再找一遍。
                program = null;
                if (core.Def != null && core.Def.Fingerprints != null)
                {
                    foreach (string fp in core.Def.Fingerprints)
                    {
                        if (string.IsNullOrEmpty(fp)) continue;
                        string p = Path.Combine(core.Root, fp.Replace('/', '\\'));
                        if (File.Exists(p)) { program = p; break; }
                    }
                }
            }
            if (string.IsNullOrEmpty(program) || !File.Exists(program)) return null;
            string dir = Path.GetDirectoryName(program) ?? string.Empty;

            var m = new Mount
            {
                CoreId = coreId,
                CoreTitle = core.Def != null ? core.Def.Title : coreId,
                ProgramDir = dir,
                IniPath = Path.Combine(dir, "RTX40MFG-UI.ini")
            };

            // 运行时自己认的目录：LARP 系是 bin\mfg，LARP 的汉化分支用 bin\xemfg。
            foreach (string name in new[] { "mfg", "xemfg" })
            {
                string d = Path.Combine(dir, name);
                string dll = Path.Combine(d, "MFGUnlocker.dll");
                if (!File.Exists(dll)) continue;
                m.UnlockerPath = dll;
                m.XessDir = Path.Combine(d, "RTXMFG-XeSS");
                m.NativeMount = true;
                break;
            }

            // 代理名挂法：主程序旁边有一个我们放进去的解锁器。
            if (m.UnlockerPath.Length == 0)
            {
                foreach (string proxy in ProxyNames)
                {
                    string p = Path.Combine(dir, proxy);
                    if (!File.Exists(p)) continue;
                    if (!LooksLikeUnlocker(p)) continue;
                    m.ProxyName = proxy;
                    m.UnlockerPath = p;
                    m.XessDir = Path.Combine(dir, "RTXMFG-XeSS");
                    break;
                }
            }

            m.HasUnlocker = m.UnlockerPath.Length > 0;
            m.HasXess = m.XessDir.Length > 0 &&
                        File.Exists(Path.Combine(m.XessDir, "libxess_fg.dll")) &&
                        File.Exists(Path.Combine(m.XessDir, "libxell.dll"));
            m.StreamlineDir = Path.Combine(dir, "streamline");
            m.HasStreamline = File.Exists(Path.Combine(m.StreamlineDir, "sl.interposer.dll")) &&
                              File.Exists(Path.Combine(m.StreamlineDir, "sl.common.dll")) &&
                              File.Exists(Path.Combine(m.StreamlineDir, "sl.dlss_g.dll")) &&
                              File.Exists(Path.Combine(m.StreamlineDir, "sl.reflex.dll")) &&
                              File.Exists(Path.Combine(m.StreamlineDir, "sl.pcl.dll"));
            m.ToggleKey = ReadToggleKey(m.IniPath);

            return m;
        }

        /// 解压 .7z：启动器**内置**解压（SharpCompress，纯托管），不依赖系统里装没装 7-Zip。
        /// 只有内置解压失败时才退回系统 7z.exe。返回解压目录，失败返回 null。
        /// </summary>
        internal static string Extract7z(string archive, string dest)
        {
            if (string.IsNullOrEmpty(archive) || !File.Exists(archive)) return null;
            try
            {
                Directory.CreateDirectory(dest);
                int files = 0;
                using (var sevenZip = SharpCompress.Archives.SevenZip.SevenZipArchive.Open(archive))
                {
                    foreach (var entry in sevenZip.Entries)
                    {
                        if (entry.IsDirectory || string.IsNullOrEmpty(entry.Key)) continue;
                        string rel = entry.Key.Replace('/', Path.DirectorySeparatorChar);
                        if (rel.Contains("..")) continue;
                        string target = Path.Combine(dest, rel);
                        string dir = Path.GetDirectoryName(target);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        using (Stream src = entry.OpenEntryStream())
                        using (Stream dst = File.Create(target))
                            src.CopyTo(dst);
                        files++;
                    }
                }
                if (files > 0) return dest;
            }
            catch (Exception) { }

            return Extract7zExternal(archive, dest);
        }

        /// <summary>内置解压失败时的兜底：系统里的 7-Zip。</summary>
        private static string Extract7zExternal(string archive, string dest)
        {
            string exe = Find7z();
            if (exe == null) return null;
            try
            {
                Directory.CreateDirectory(dest);
                var psi = new System.Diagnostics.ProcessStartInfo(exe,
                    "x \"" + archive + "\" \"-o" + dest + "\" -y")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    if (p == null) return null;
                    p.WaitForExit(300000);
                    return p.ExitCode == 0 ? dest : null;
                }
            }
            catch (Exception) { return null; }
        }

        private static string Find7z()
        {
            string[] candidates =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "7-Zip", "7z.exe"),
                "7z.exe", "7za.exe"
            };
            foreach (string c in candidates)
            {
                try
                {
                    if (Path.IsPathRooted(c) && File.Exists(c)) return c;
                    if (!Path.IsPathRooted(c))
                    {
                        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(';'))
                        {
                            if (string.IsNullOrEmpty(dir)) continue;
                            string p = Path.Combine(dir.Trim(), c);
                            if (File.Exists(p)) return p;
                        }
                    }
                }
                catch (Exception) { }
            }
            return null;
        }

        /// <summary>这个 DLL 是不是解锁器：MFGUnlocker.dll 里带着 RTXMFG 的版本串。</summary>
        private static bool LooksLikeUnlocker(string path)
        {
            try
            {
                var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
                string text = (info.ProductName ?? string.Empty) + " " + (info.FileDescription ?? string.Empty) + " " +
                              (info.Comments ?? string.Empty);
                if (text.IndexOf("MFG", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            catch (Exception) { }

            try
            {
                byte[] head = new byte[Math.Min(4 * 1024 * 1024, (int)new FileInfo(path).Length)];
                int read = 0;
                using (FileStream fs = File.OpenRead(path))
                {
                    int n;
                    while (read < head.Length && (n = fs.Read(head, read, head.Length - read)) > 0) read += n;
                }
                string text = System.Text.Encoding.ASCII.GetString(head, 0, read);
                return text.IndexOf("RTXMFG", StringComparison.Ordinal) >= 0 ||
                       text.IndexOf("MFGUnlocker", StringComparison.Ordinal) >= 0;
            }
            catch (Exception) { return false; }
        }

        // ------------------------------------------------------------------ 一键挂载 / 摘掉

        /// <summary>
        /// 载荷来源：任意一个已经装齐「解锁器 + XeMFG 运行库 + Streamline」的内核。
        /// 启动器自己不存这 150 多 MB 的文件，谁先装好了就从谁那儿复制。
        /// </summary>
        internal static Mount FindPayload(AppPaths paths)
        {
            if (paths == null) return null;
            try
            {
                foreach (InstalledCore c in new CoreManager(paths).List())
                {
                    if (c == null || c.Def == null) continue;
                    Mount m = Probe(paths, c.Def.Id);
                    if (m == null || !m.NativeMount || !m.HasXess || !m.HasStreamline) continue;
                    return m;
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>这个内核读不读 LARP_MFG_UNLOCKER（读的话用运行时自己认的 mfg\ 目录挂）。</summary>
        private static bool ReadsLarpEnv(AppPaths paths, string coreId)
        {
            try
            {
                InstalledCore core = new CoreManager(paths).Find(coreId);
                return core != null && core.Def != null &&
                       string.Equals(core.Def.EnvPrefix, "LARP_", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        /// <summary>主程序旁边还没被占用的第一个代理名；全被占了就返回空。</summary>
        private static string FreeProxyName(string dir)
        {
            foreach (string name in ProxyNames)
                if (!File.Exists(Path.Combine(dir, name))) return name;
            return string.Empty;
        }

        /// <summary>
        /// 把解锁器 + XeMFG 运行库 + Streamline 复制到这个内核主程序旁边。
        /// LARP 系（EnvPrefix = LARP_）用运行时自己认的 mfg\ 目录；其它内核用代理名，
        /// 代理名挑主程序旁边还没被占用的第一个。
        /// 返回给界面看的说明；成功时 ok = true。
        /// </summary>
        internal static string Install(AppPaths paths, string coreId, out bool ok)
        {
            ok = false;
            Mount dst = Probe(paths, coreId);
            if (dst == null) return "这个内核没有可挂的主程序。";
            if (dst.Ready) { ok = true; return "这个内核已经挂好了，不用再挂。"; }

            Mount src = FindPayload(paths);
            if (src == null)
                return "找不到可用的解锁器文件：需要任意一个内核已经装齐「解锁器 + XeMFG 运行库 + Streamline」。";

            bool native = ReadsLarpEnv(paths, coreId);
            var steps = new List<string>();
            try
            {
                // 只补缺的：已经装好的那一部分不动，免得在同一个内核上出现两份解锁器。
                if (!dst.HasUnlocker)
                {
                    string unlockerDst;
                    if (native)
                    {
                        string dir = Path.Combine(dst.ProgramDir, "mfg");
                        Directory.CreateDirectory(dir);
                        unlockerDst = Path.Combine(dir, "MFGUnlocker.dll");
                    }
                    else
                    {
                        string proxy = FreeProxyName(dst.ProgramDir);
                        if (proxy.Length == 0)
                            return "主程序旁边 " + ProxyNames.Length + " 个代理名全被占用了，没地方放解锁器。";
                        unlockerDst = Path.Combine(dst.ProgramDir, proxy);
                        steps.Add("解锁器以代理名 " + proxy + " 放在主程序旁边");
                    }
                    File.Copy(src.UnlockerPath, unlockerDst, true);
                    steps.Add("解锁器 → " + unlockerDst);
                }

                if (!dst.HasXess)
                {
                    string xessDst = dst.XessDir.Length > 0
                        ? dst.XessDir
                        : Path.Combine(dst.ProgramDir, native ? "mfg" : string.Empty, "RTXMFG-XeSS");
                    CopyTree(src.XessDir, xessDst);
                    steps.Add("XeMFG 运行库 → " + xessDst);
                }

                if (!dst.HasStreamline)
                {
                    string sl = Path.Combine(dst.ProgramDir, "streamline");
                    CopyTree(src.StreamlineDir, sl);
                    steps.Add("Streamline → " + sl);
                }

                if (!File.Exists(dst.IniPath)) WriteToggleKey(dst.IniPath, DefaultToggleKey);

                ok = true;
                return "已挂到「" + dst.CoreTitle + "」：" + string.Join("；", steps.ToArray());
            }
            catch (Exception ex)
            {
                return "挂载失败：" + ex.Message;
            }
        }

        private static void CopyTree(string src, string dst)
        {
            if (string.IsNullOrEmpty(src) || !Directory.Exists(src)) return;
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src))
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(src))
                CopyTree(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        // ------------------------------------------------------------------ 菜单键

        /// <summary>读 [Overlay] ToggleKey；文件不在或值不是数字就返回默认键。</summary>
        internal static int ReadToggleKey(string iniPath)
        {
            if (string.IsNullOrEmpty(iniPath) || !File.Exists(iniPath)) return DefaultToggleKey;
            try
            {
                IniFile ini = IniFile.Load(iniPath);
                string raw = ini.Get("Overlay", "ToggleKey", string.Empty);
                int vk;
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out vk) && vk > 0 && vk < 0xFF)
                    return vk;
            }
            catch (Exception) { }
            return DefaultToggleKey;
        }

        /// <summary>写 [Overlay] ToggleKey，保留文件里其它键。</summary>
        internal static void WriteToggleKey(string iniPath, int vk)
        {
            if (string.IsNullOrEmpty(iniPath)) return;
            try
            {
                string dir = Path.GetDirectoryName(iniPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string text = vk.ToString(CultureInfo.InvariantCulture);
                if (!File.Exists(iniPath))
                {
                    File.WriteAllText(iniPath, "[Overlay]\r\nToggleKey=" + text + "\r\n");
                    return;
                }
                IniFile ini = IniFile.Load(iniPath);
                ini.Set("Overlay", "ToggleKey", text);
                ini.Save();
            }
            catch (Exception) { }
        }

        // ------------------------------------------------------------------ 注入

        /// <summary>
        /// 按四档开关往启动计划里写环境变量。
        /// conflict = 这个内核的解锁器菜单键和游戏按键撞了，或者挂载不完整。
        /// </summary>
        internal static void Inject(LaunchPlan plan, Mount mount, string mode, bool conflict, List<string> notes)
        {
            if (plan == null) return;
            string m = NormalizeMode(mode);

            if (m == ModeOff)
            {
                plan.Env["LARP_MFG_UNLOCKER"] = "0";
                return;
            }

            bool want = m == ModeForce;
            if (!want)
            {
                if (m == ModeAuto && conflict) { plan.Env["LARP_MFG_UNLOCKER"] = "0"; return; }
                want = mount != null && mount.Ready;
                if (!want)
                {
                    if (notes != null) notes.Add("XeSS 外挂未生效：" + (mount == null ? "这个内核没有可挂的主程序" : "挂载不完整"));
                    return;
                }
            }

            if (mount == null || mount.UnlockerPath.Length == 0)
            {
                if (notes != null) notes.Add("XeSS 外挂未生效：没找到 MFGUnlocker.dll");
                return;
            }

            plan.Env["LARP_MFG_UNLOCKER"] = "1";
            plan.Env["LARP_MFG_UNLOCKER_DLL"] = mount.UnlockerPath;
            if (mount.HasStreamline) plan.Env["LARP_STREAMLINE_DIR"] = mount.StreamlineDir;
        }
    }
}
