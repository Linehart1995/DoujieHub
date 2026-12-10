using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 「LARP 1.3.0 AMD · Mousse 汉化版」的版本补丁。
    ///
    /// 这个内核照旧走启动器的通用路（CoreManager.ApplyToPlan）：主程序 bin\larp.exe、参数
    /// run &lt;游戏exe&gt; --execute … -- -skipToIIS、四个页面上那套 LARP_* 开关都和原来一样。
    /// 这里只补通用路表达不了的那几处：
    ///   · 工作目录是 bin\（定义里的 WorkingDirRel 负责）；
    ///   · 键鼠 Night truekeys 要 LARP_TRUEKEYS_PROFILE 指向内核里的 truekeys\，并保证配置文件和按键图标在位；
    ///   · 内置 Menyoo 3.4.1 是 bin\dxgi.dll 代理：开就放回原位并写 MENYOO_DX12_DIR，关就停放到 menyoo-parked\；
    ///   · 第一次用时把 Mousse 自带的默认模板（controls.ini / menu_style.ini / truekeys.ini）装进内核目录。
    /// 这些开关本身是定义里的 CoreOption（内核选项页可改），补丁只负责把它们变成文件和变量。
    /// </summary>
    internal static class LarpMousse130
    {
        public const string GameExe = "game_scarlett_master.exe";
        private const string TextureDb = @"data\ttdb\graphics\ttdb_graphics.ttpf";

        /// <summary>Mousse 自带的 Menyoo 代理与中文语言包哈希（和它自己的就绪校验一致）。</summary>
        public const string ProxyHash = "ca6fab12af4d1b19bc51e293d18ee53366301f6a96f012f66bdc5be3b599666c";
        public const string LanguageHash = "c7481fd4c9edcc2dc7df39d8576d9c815fda28f0d3b76fcd2ccf994cd3f67c9b";

        private const string ResTrueKeysDefaults = "Mousse.TrueKeys.Defaults";
        private const string ResControls = "Mousse.DefaultControls.ini";
        private const string ResPrompts = "Mousse.DefaultPrompts.ini";
        private const string ResIcons = "Mousse.TrueKeys.Icons";

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        // ------------------------------------------------------------------ 路径

        public static string Bin(string root) { return Path.Combine(root, "bin"); }
        public static string Engine(string root) { return Path.Combine(Bin(root), "larp.exe"); }
        public static string ControlsPath(string root) { return Path.Combine(root, "controls.ini"); }
        public static string TrueKeysDir(string root) { return Path.Combine(root, "truekeys"); }
        public static string TrueKeysIni(string root) { return Path.Combine(TrueKeysDir(root), "truekeys.ini"); }
        public static string TrueKeysIcons(string root) { return Path.Combine(TrueKeysDir(root), "input_icons_truekeys.gfx"); }
        public static string MenuStylePath(string root) { return Path.Combine(root, "data", "7952987A", "menu_style.ini"); }
        public static string MenyooStuff(string root) { return Path.Combine(Bin(root), "menyooStuff"); }
        public static string MenyooConfig(string root) { return Path.Combine(MenyooStuff(root), "menyooConfig.ini"); }
        public static string ActiveProxy(string root) { return Path.Combine(Bin(root), "dxgi.dll"); }
        public static string ParkedProxy(string root) { return Path.Combine(root, "menyoo-parked", "dxgi.dll"); }

        /// <summary>是不是 1.3.0 Mousse 包：bin\larp.exe + 包里带 xemfg（或 source\BUILD.txt 写着 1.3.0）。</summary>
        public static bool Is130(string root)
        {
            if (string.IsNullOrEmpty(root)) return false;
            try
            {
                if (!File.Exists(Engine(root))) return false;
                if (Directory.Exists(Path.Combine(Bin(root), "xemfg"))) return true;
                string build = Path.Combine(root, "source", "BUILD.txt");
                if (File.Exists(build))
                {
                    string text = Fs.ReadAllTextOrNull(build) ?? string.Empty;
                    if (text.IndexOf("1.3.0", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ------------------------------------------------------------------ 默认模板

        /// <summary>把 Mousse 自带的默认模板装进内核目录（只在文件不存在时装）。</summary>
        public static void InstallDefaults(string root)
        {
            try
            {
                if (!File.Exists(ControlsPath(root)))
                {
                    InstallResource(MenuStylePath(root), ResPrompts);
                    InstallResource(ControlsPath(root), ResControls);
                }
            }
            catch (Exception)
            {
                // 纯附加项，装不上就按内核自己的内置方案跑
            }
        }

        /// <summary>键鼠模式需要的 truekeys 配置：图标 + truekeys.ini（按 Mousse 的「v2 升级」逻辑）。</summary>
        public static void EnsureInputConfig(string root)
        {
            try
            {
                InstallResource(TrueKeysIcons(root), ResIcons);
                UpgradeTrueKeys(TrueKeysIni(root));
            }
            catch (Exception)
            {
                // 装不上时内核会退回内置键位，不阻断启动
            }
        }

        private static void InstallResource(string path, string resource)
        {
            if (File.Exists(path)) return;
            Fs.EnsureParent(path);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                {
                    if (stream == null) throw new InvalidOperationException("缺少内置资源 " + resource);
                    using (var dest = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        stream.CopyTo(dest);
                    }
                }
                try { File.Move(temp, path); }
                catch (IOException) { if (!File.Exists(path)) throw; }
            }
            finally
            {
                if (File.Exists(temp)) { try { File.Delete(temp); } catch (Exception) { } }
            }
        }

        /// <summary>照 InputProfileUpgrade：没打过 v2 标记就把 truekeys.ini 换成内置模板（旧的留一份 .地图修复前.bak）。</summary>
        private static void UpgradeTrueKeys(string path)
        {
            string stamp = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, ".mousse-input-v2");
            if (File.Exists(stamp) && File.Exists(path)) return;

            Fs.EnsureParent(path);
            byte[] template;
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResTrueKeysDefaults))
            {
                if (stream == null) return;
                using (var memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    template = memory.ToArray();
                }
            }

            bool existed = File.Exists(path);
            bool same = false;
            if (existed)
            {
                try
                {
                    byte[] current = File.ReadAllBytes(path);
                    same = current.Length == template.Length;
                    if (same)
                    {
                        for (int i = 0; i < current.Length; i++)
                        {
                            if (current[i] != template[i]) { same = false; break; }
                        }
                    }
                }
                catch (Exception) { same = false; }
            }

            if (!existed || !same)
            {
                string backup = null;
                if (existed && !File.Exists(stamp))
                {
                    backup = path + ".地图修复前.bak";
                    if (File.Exists(backup)) backup = backup + "." + Guid.NewGuid().ToString("N");
                }
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllBytes(temp, template);
                    if (existed) File.Replace(temp, path, backup);
                    else File.Move(temp, path);
                }
                finally
                {
                    if (File.Exists(temp)) { try { File.Delete(temp); } catch (Exception) { } }
                }
            }

            if (!File.Exists(stamp))
            {
                try { using (File.Create(stamp)) { } } catch (Exception) { }
            }
        }

        // ------------------------------------------------------------------ Menyoo（内置 3.4.1）

        public static bool ProxyActive(string root) { return File.Exists(ActiveProxy(root)); }
        public static bool ProxyParked(string root) { return File.Exists(ParkedProxy(root)); }

        /// <summary>开修改器：把停放的代理放回 bin\dxgi.dll，并保证 menyooConfig.ini 存在。</summary>
        public static bool ActivateProxy(string root, List<string> notes)
        {
            try
            {
                string active = ActiveProxy(root);
                string parked = ParkedProxy(root);
                if (!File.Exists(active))
                {
                    if (!File.Exists(parked))
                    {
                        if (notes != null) notes.Add("这个内核包里没有 Menyoo 代理（bin\\dxgi.dll），本次不挂修改器。");
                        return false;
                    }
                    Fs.EnsureParent(active);
                    File.Move(parked, active);
                }

                string stuff = MenyooStuff(root);
                if (!Directory.Exists(stuff))
                {
                    if (notes != null) notes.Add("缺少 bin\\menyooStuff，Menyoo 可能不完整，本次不挂修改器。");
                    return false;
                }
                if (!File.Exists(MenyooConfig(root)))
                {
                    Fs.WriteAllTextAtomic(MenyooConfig(root),
                        "[settings]" + Environment.NewLine + "open_key = 116" + Environment.NewLine);
                }

                string hash = Fs.Sha256File(active);
                if (!string.Equals(hash, ProxyHash, StringComparison.OrdinalIgnoreCase) && notes != null)
                {
                    notes.Add("bin\\dxgi.dll 的哈希和 Mousse 自带的 Menyoo 代理不一致（" + hash + "），可能不是这个版本的内核包。");
                }
                if (!File.Exists(Path.Combine(stuff, "languages", "zh-CN.json")) && notes != null)
                {
                    notes.Add("缺少 Menyoo 中文语言包 bin\\menyooStuff\\languages\\zh-CN.json，修改器界面会是英文。");
                }
                return true;
            }
            catch (Exception ex)
            {
                if (notes != null) notes.Add("启用 Menyoo 失败：" + ex.Message);
                return false;
            }
        }

        /// <summary>关修改器：把代理停放到 menyoo-parked，避免 larp.exe 加载到它。</summary>
        public static bool ParkProxy(string root, List<string> notes)
        {
            try
            {
                string active = ActiveProxy(root);
                if (!File.Exists(active)) return true;
                string parked = ParkedProxy(root);
                Fs.EnsureParent(parked);
                if (File.Exists(parked)) File.Delete(parked);
                File.Move(active, parked);
                return true;
            }
            catch (Exception ex)
            {
                if (notes != null) notes.Add("停放 Menyoo 代理失败：" + ex.Message + "（bin\\dxgi.dll 还在，Menyoo 可能仍会加载）");
                return false;
            }
        }

        // ------------------------------------------------------------------ 版本补丁

        private static string EnvValue(LaunchPlan plan, string key)
        {
            string value;
            return plan.Env.TryGetValue(key, out value) ? value : null;
        }

        /// <summary>
        /// 通用路已经把主程序、参数、目录变量和四个页面那套 LARP_* 都摆好了，这里只补 1.3.0 自己那几处。
        /// </summary>
        public static void PostPlan(LaunchPlan plan, InstalledCore core, AppPaths paths,
                                    LauncherSettings settings, LauncherPrefs prefs, bool warm)
        {
            if (plan == null || core == null) return;
            string root = core.Root;
            if (!Is130(root)) return;

            string gameDir = settings != null ? settings.GameDir : null;
            if (string.IsNullOrEmpty(gameDir)) return;
            List<string> notes = plan.Notes;

            // ---- 1.3.0 要求的运行组件（它自己的启动器也会查）
            string bin = Bin(root);
            foreach (string need in new[] { "SDL3.dll", @"D3D12\D3D12Core.dll" })
            {
                if (!File.Exists(Path.Combine(bin, need)))
                    notes.Add("LARP 1.3.0 Mousse：运行组件缺失 " + need + "（内核会起不来，请重新安装这个内核包）。");
            }
            string textureDb = Path.Combine(gameDir, TextureDb);
            if (!File.Exists(textureDb) || new FileInfo(textureDb).Length == 0)
            {
                notes.Add("游戏目录里的纹理数据库缺失或为空：data\\ttdb\\graphics\\ttdb_graphics.ttpf（内核自己也会拒绝启动）。");
            }

            // ---- 默认模板：和 Mousse 自己第一次启动时做的一样
            InstallDefaults(root);

            // ---- 先把「内核选项」里勾的开关读出来，再清掉启动器自己那套 MENYOO_*（这个内核的修改器是它自带的）
            bool wantTrueKeys = string.Equals(EnvValue(plan, "LARP_TRUEKEYS"), "1", StringComparison.Ordinal);
            bool wantMenyoo = string.Equals(EnvValue(plan, "MENYOO_DX12"), "1", StringComparison.Ordinal);
            var stale = new List<string>();
            foreach (string key in plan.Env.Keys)
                if (key.StartsWith("MENYOO_", StringComparison.OrdinalIgnoreCase)) stale.Add(key);
            foreach (string key in stale) plan.Env.Remove(key);

            // ---- Mousse 固定会写的那几个
            plan.Env["LARP_CONTROLS_INI"] = ControlsPath(root);
            // 启动器通用路给的 LARP_SHADER_REPLACE 是内置 larp 的那份；1.3.0 自带 bin\shader-replace，
            // 按它自己启动器的做法指到它自己的目录（没有就整个去掉，别让它用另一个版本的替换着色器）。
            string shaderReplace = Path.Combine(Bin(root), "shader-replace");
            if (Directory.Exists(shaderReplace)) plan.Env["LARP_SHADER_REPLACE"] = shaderReplace;
            else plan.Env.Remove("LARP_SHADER_REPLACE");
            plan.Env["LARP_LANGUAGE"] = "zh-CN";
            plan.Env["LARP_CONTROLS"] = "pad";
            plan.Env["LARP_PROMPTS"] = "auto";
            plan.Env["LARP_TRUEKEYS"] = wantTrueKeys ? "1" : "0";
            if (wantTrueKeys)
            {
                EnsureInputConfig(root);
                plan.Env["LARP_TRUEKEYS_PROFILE"] = TrueKeysDir(root);
            }
            else
            {
                plan.Env.Remove("LARP_TRUEKEYS_PROFILE");
            }

            // ---- 内置 Menyoo：开 = 代理放回 bin，关 = 停放（不挂的话 larp.exe 就不该加载到它）
            bool menyoo = false;
            if (wantMenyoo) menyoo = ActivateProxy(root, notes);
            else ParkProxy(root, notes);
            plan.Env["MENYOO_DX12"] = menyoo ? "1" : "0";
            if (menyoo) plan.Env["MENYOO_DX12_DIR"] = MenyooStuff(root);
        }
    }
}
