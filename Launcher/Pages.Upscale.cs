using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 画质与性能：超分、补帧、抗锯齿、垂直同步与游戏原生渲染。
    /// 外接超分/补帧走 LARP_* 环境变量（环境变量优先于游戏内 F10 菜单的同名项，所以游戏内改了也不生效）；
    /// 没有环境变量的项（垂直同步、游戏 TAA、渲染比例等）由启动器在每次启动前写回 settings.ini。
    ///
    /// 这一整套都是 LARP 系内核的东西：换了别的内核，这一页只显示那个内核自己支持的入口，
    /// 其余卡片不显示（那些内核的超分/补帧在它们自己的菜单里）。
    /// </summary>
    internal sealed class UpscalePage : CoreScopedPage
    {
        // ---- 启动器自己的偏好键（launcher-prefs.ini）
        internal const string PrefEnvFrameRate = "env_frame_rate";
        internal const string PrefEnvAntiLag = "env_antilag2";
        internal const string PrefEnvMfgUnlocker = "env_mfg_unlocker";
        /// <summary>启动器记住的 XeSS 外挂菜单键（十进制虚拟键码）。解锁器退出时会把自己面板里的键写回 ini，所以要在启动前再写一遍。</summary>
        internal const string PrefMfgToggleKey = "mfg_toggle_key";
        internal const string PrefEnvFgBackend = "env_fg_backend";
        internal const string PrefEnvControls = "env_controls";
        internal const string PrefEnvPrompts = "env_prompts";
        internal const string PrefPadChannel = "pad_channel";
        internal const string PrefEnvMapMouse = "env_map_mouse";
        internal const string PrefOptXessFg = "amd_xess_fg";
        internal const string PrefOptFgProxy = "amd_fg_proxy";
        // AMD branch 4.6: keep_game_taa became game_taa, plus three new options.ini keys.
        internal const string PrefOptGameTaa = "amd_game_taa";
        internal const string PrefOptCompileThreads = "amd_compile_threads";
        internal const string PrefOptFgHudless = "amd_fg_hudless";
        internal const string PrefOptWaveLanes = "amd_wave_lanes";
        // AMD branch 4.6.1: audio_reverb workaround + two new crash-guard environment variables.
        internal const string PrefOptAudioReverb = "amd_audio_reverb";
        internal const string PrefEnvTilesAfterCopies = "env_tiles_after_copies";
        internal const string PrefEnvCompilerGuard = "env_compiler_guard";

        // ---- 性能调优（larp.exe 读的隐藏开关，不在选项表里）
        // 每项：偏好键 → 环境变量。空值 = 不注入，走 larp 自己的默认。
        internal static readonly string[][] PerfKnobs = new[]
        {
            new[] { "env_perf_copy_batch",   "LARP_OPT_COPY_BATCH",   "copy-upload 批处理与合并",
                    "把多次上传拷贝合并成一批。jaxe 那句「CPU copy-coalescing 提速」对应的就是这一项。" },
            new[] { "env_perf_list_reuse",   "LARP_OPT_LIST_REUSE",   "命令列表重置/回收快路径",
                    "命令列表用完不销毁、直接重置复用。jaxe「CPU recording 提速」对应这一项。" },
            new[] { "env_perf_release_held", "LARP_OPT_RELEASE_HELD", "非阻塞 release_held + 有界 COM 回收",
                    "释放不再阻塞等待，改由有上限的回收器处理。" },
            new[] { "env_perf_view_mirror",  "LARP_OPT_VIEW_MIRROR",  "描述符 view 镜像快路径",
                    "描述符 view 走镜像快路径，省掉逐个重建。" },
            new[] { "env_perf_fast_heap",    "LARP_FAST_HEAP_TABLES", "快速堆表缓存",
                    "按索引挑 buffer view 时用缓存表。jaxe「range-indexed buffer-view updates」对应这一项。" },
            new[] { "env_perf_alias_share",  "LARP_ALIAS_SHARE",      "别名池共享",
                    "让别名池在多张资源间共享。jaxe「alias-pool 扩到 16 GB」对应这一项。" },
            new[] { "env_perf_ownerless",    "LARP_OWNERLESS_VIEWS",  "无主 view 封顶",
                    "给无主 view 加上限。jaxe「ownerless views capped」对应这一项。" },
            new[] { "env_perf_even_pacing",  "LARP_EVEN_PACING",     "均匀帧节奏",
                    "原文：a frame begins at least one interval after the last, never sooner to catch up —— " +
                    "帧至少隔一个间隔才开始，不会为了追赶而提前。帧率不稳时用。" },
            new[] { "env_perf_coherent",     "LARP_COHERENT_VIEWS",   "全局一致性 UAV（A 卡默认已开）",
                    "原文：unset, on for an AMD host only —— 不设时只有 A 卡开。显卡是 RX 6900 XT 所以本来就是开的，" +
                    "除非你想强制关掉，否则不用动。" },
            new[] { "env_perf_byte_views",   "LARP_BYTE_VIEWS",       "按字节偏移的 buffer view（默认已开）",
                    "原文：不开的话越过 buffer 前 4 GiB 的 view 会被微软运行时拒绝并移除设备。默认就是开的。" },
            new[] { "env_perf_skip_intro",   "LARP_SKIP_INTRO",       "跳过启动视频",
                    "原文：Bink movies are skipped —— 开机的 Bink 视频直接跳过，进游戏更快。" },
        };

        // ---- 版本类旋钮：取值是版本号，不是 1/0
        // FSR 超分版本不在这里：它和「启动参数」页的 LARP_FSR_VERSION 是同一个变量，
        // 留一个入口就够，统一放在「启动参数」页。
        internal static readonly string[][] PerfVersionKnobs = new[]
        {
            new[] { "env_perf_fsr_fg_version", "LARP_FSR_FG_VERSION", "FSR 补帧版本",
                    "原文：names no version the card offers → the newest is taken（填了卡不支持的版本就取最新的）。" +
                    "非 RDNA4 的卡固定填 3.1。" },
        };

        private static bool? _hasXessFg;
        private static bool? _hasFgProxy;
        private static bool? _hasMfgUnlocker;
        private static bool? _hasGameTaa;
        private static bool? _hasCompileThreads;
        private static bool? _hasFgHudless;
        private static bool? _hasWaveLanes;
        private static bool? _hasAudioReverb;
        private static bool? _hasTilesAfterCopies;
        private static bool? _hasCompilerGuard;
        private static string _probedExe;

        private List<GameOption> _ini = new List<GameOption>();

        public UpscalePage(MainWindow win) : base(win)
        {
        }

        protected override string PageTitle { get { return "画质与性能"; } }

        protected override string PageAbout
        {
            get
            {
                return "这里选中的项会在启动时压住游戏内 F10 菜单的同名选项。\r\n" +
                       "标「重开游戏生效」的项：启动器只在启动那一刻写一次，游戏已经开着时改它不生效，要退出来重开。\r\n" +
                       "标「启动器固定」的项：没有环境变量，启动器每次启动前把它写回 settings.ini，游戏内 F10 里改了会被下次启动覆盖。";
            }
        }

        // ------------------------------------------------------------------ capability probe

        /// <summary>扫一遍当前选中的内核主程序，看它到底带哪些只有部分分支才有的键。</summary>
        private static void Probe(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return;
            if (string.Equals(_probedExe, exePath, StringComparison.OrdinalIgnoreCase)) return;
            _probedExe = exePath;

            _hasXessFg = _hasFgProxy = _hasMfgUnlocker = _hasGameTaa = null;
            _hasCompileThreads = _hasFgHudless = _hasWaveLanes = null;
            _hasAudioReverb = _hasTilesAfterCopies = _hasCompilerGuard = null;

            try
            {
                if (!File.Exists(exePath)) return;
                byte[] bytes = File.ReadAllBytes(exePath);
                _hasXessFg = ContainsAscii(bytes, "xess_fg");
                _hasFgProxy = ContainsAscii(bytes, "fg_proxy");
                _hasMfgUnlocker = ContainsAscii(bytes, "LARP_MFG_UNLOCKER");
                // 分支 4.6 把 keep_game_taa 改名成 game_taa；"keep_game_taa" 里也含 "game_taa"，
                // 所以只有前面不是 "keep_" 的才算。
                _hasGameTaa = ContainsAsciiStandalone(bytes, "game_taa", "keep_");
                _hasCompileThreads = ContainsAscii(bytes, "compile_threads");
                _hasFgHudless = ContainsAscii(bytes, "fg_hudless") || ContainsAscii(bytes, "LARP_FG_HUDLESS");
                _hasWaveLanes = ContainsAscii(bytes, "wave_lanes");
                _hasAudioReverb = ContainsAscii(bytes, "audio_reverb");
                _hasTilesAfterCopies = ContainsAscii(bytes, "LARP_TILES_AFTER_COPIES");
                _hasCompilerGuard = ContainsAscii(bytes, "LARP_COMPILER_GUARD");
            }
            catch (Exception)
            {
                // 读不到就当作没有这些额外能力
            }
        }

        /// <summary>当前选中的内核主程序路径。</summary>
        private string CoreExe
        {
            get
            {
                InstalledCore c = Core;
                if (c != null && !string.IsNullOrEmpty(c.ProgramPath) && File.Exists(c.ProgramPath)) return c.ProgramPath;
                return Win.Paths.LarpExe;
            }
        }

        /// <summary>当前选中的内核的 bin 目录（XeSS 外挂就挂在这儿）。</summary>
        private string CoreBin
        {
            get
            {
                string exe = CoreExe;
                return string.IsNullOrEmpty(exe) ? Win.Paths.BinDir : (Path.GetDirectoryName(exe) ?? Win.Paths.BinDir);
            }
        }

        private static bool ContainsAscii(byte[] haystack, string needle)
        {
            if (haystack == null || string.IsNullOrEmpty(needle)) return false;
            int n = needle.Length;
            for (int i = 0; i + n <= haystack.Length; i++)
            {
                bool hit = true;
                for (int j = 0; j < n; j++)
                {
                    if (haystack[i + j] != (byte)needle[j]) { hit = false; break; }
                }
                if (hit) return true;
            }
            return false;
        }

        /// <summary>Like ContainsAscii, but an occurrence directly preceded by <paramref name="prefix"/> does not count.</summary>
        private static bool ContainsAsciiStandalone(byte[] haystack, string needle, string prefix)
        {
            if (haystack == null || string.IsNullOrEmpty(needle)) return false;
            int n = needle.Length;
            int p = prefix == null ? 0 : prefix.Length;
            for (int i = 0; i + n <= haystack.Length; i++)
            {
                bool hit = true;
                for (int j = 0; j < n; j++)
                {
                    if (haystack[i + j] != (byte)needle[j]) { hit = false; break; }
                }
                if (!hit) continue;
                if (p > 0 && i >= p)
                {
                    bool prefixed = true;
                    for (int j = 0; j < p; j++)
                    {
                        if (haystack[i - p + j] != (byte)prefix[j]) { prefixed = false; break; }
                    }
                    if (prefixed) continue;
                }
                return true;
            }
            return false;
        }

        private bool HasXessFg => _hasXessFg ?? false;
        private bool HasFgProxy => _hasFgProxy ?? false;
        private bool HasMfgUnlocker => _hasMfgUnlocker ?? false;
        private bool HasGameTaa => _hasGameTaa ?? false;
        private bool HasCompileThreads => _hasCompileThreads ?? false;
        private bool HasFgHudless => _hasFgHudless ?? false;
        private bool HasWaveLanes => _hasWaveLanes ?? false;
        private bool HasAudioReverb => _hasAudioReverb ?? false;
        private bool HasTilesAfterCopies => _hasTilesAfterCopies ?? false;
        private bool HasCompilerGuard => _hasCompilerGuard ?? false;

        /// <summary>What the capability probe found in the installed runtime (self-test only).</summary>
        internal static string DebugProbeReport(AppPaths paths)
        {
            Probe(paths == null ? null : paths.LarpExe);
            var text = new StringBuilder();
            text.AppendLine("exe=" + (paths == null ? "(null)" : paths.LarpExe));
            text.AppendLine("key xess_fg=" + (_hasXessFg ?? false));
            text.AppendLine("key fg_proxy=" + (_hasFgProxy ?? false));
            text.AppendLine("env LARP_MFG_UNLOCKER=" + (_hasMfgUnlocker ?? false));
            text.AppendLine("key game_taa=" + (_hasGameTaa ?? false));
            text.AppendLine("key compile_threads=" + (_hasCompileThreads ?? false));
            text.AppendLine("key/env fg_hudless=" + (_hasFgHudless ?? false));
            text.AppendLine("key wave_lanes=" + (_hasWaveLanes ?? false));
            text.AppendLine("key audio_reverb=" + (_hasAudioReverb ?? false));
            text.AppendLine("env LARP_TILES_AFTER_COPIES=" + (_hasTilesAfterCopies ?? false));
            text.AppendLine("env LARP_COMPILER_GUARD=" + (_hasCompilerGuard ?? false));
            text.AppendLine("cli --game-taa=" + UpscalePins.ExeHasFlag(paths, "--game-taa"));
            text.AppendLine("cli --compile-threads=" + UpscalePins.ExeHasFlag(paths, "--compile-threads"));
            text.AppendLine("cli --fg-hudless=" + UpscalePins.ExeHasFlag(paths, "--fg-hudless"));
            text.AppendLine("cli --wave-lanes=" + UpscalePins.ExeHasFlag(paths, "--wave-lanes"));
            return text.ToString();
        }

        // ------------------------------------------------------------------ page

        protected override void BuildCoreContent()
        {
            Probe(CoreExe);
            _ini = GameSettings.Load(Win.Paths.TitleSettingsIni);

            // XeSS 外挂是第三方模块，不靠 LARP_* 变量，所以每个内核都有这一张卡。
            BuildMfgMountCard();

            if (!UsesCatalog)
            {
                BuildForeignCoreCard();
                return;
            }

            BuildStatusCard();
            BuildFrameRateCard();
            BuildUpscaleCard();
            BuildFrameGenCard();
            BuildLatencyCard();
            BuildAntiAliasingCard();
            BuildVsyncCard();
            BuildNativeCard();
            BuildAmdCard();
        }

        /// <summary>不是内置 larp 的内核：这一页的 LARP_* 开关它不认，改成列它自己那一类选项。</summary>
        private void BuildForeignCoreCard()
        {
            BuildCoreOptionsCard(CoreOption.CatGfx, "这个内核的画质与性能",
                "这一页给内置的官方 A 卡分支准备的那套开关靠的是 LARP_* 环境变量和启动前写回 settings.ini，" +
                "别的内核不读它们。下面列的是「" + (Def != null ? Def.Title : CoreId) + "」自己支持的那一份。");
        }

        /// <summary>
        /// XeSS 补帧外挂（MFG Unlocker）：第三方模块，内嵌 Intel XeMFG 的计算着色器，所以 A 卡上也能用。
        /// 它必须放在运行时主程序旁边才会被加载，菜单键写在主程序旁边的 RTX40MFG-UI.ini 里。
        /// 这一页看的是**当前选中的内核**，不是写死的内置 larp。
        /// </summary>
        private void BuildMfgMountCard()
        {
            var card = new SlateCard("XeSS 补帧外挂（MFG Unlocker）", "layers");
            var layout = new CardLayout(card);

            // 这两个内核的多帧生成解锁不归启动器管（它们不读 LARP_MFG_UNLOCKER），
            // 所以还是这张卡，但只说明情况、不给注入开关。
            InstalledCore special = Core;
            if (special != null && NerrV5.IsV5(special.Root))
            {
                string dll = NerrV5.MfgUnlockerDll(special.Root);
                bool hasDll = File.Exists(dll);
                layout.Value(hasDll ? "这个内核自己管解锁器 · 文件已放好" : "这个内核自己管解锁器 · 文件还缺",
                    hasDll ? Theme.Good : Theme.Amber, Theme.Ui, 24);
                layout.Note("Nerr v5 不读启动器注入的 LARP_MFG_UNLOCKER：它在「内核选项」里有自己的「多帧生成解锁」开关，" +
                            "开了之后要 runtime\\bin\\mfg\\mfgunlocker.dll 加一整套 Streamline 才会生效。", Theme.Subtext);
                layout.Block("解锁器：" + dll + (hasDll ? "（已放好）" : "（缺少，包里没有这个文件）"),
                    hasDll ? Theme.Ink : Theme.Amber);
                Stack.AddCard(card, layout.Y);
                return;
            }
            if (special != null && LarpMousse130.Is130(special.Root))
            {
                string xemfg = Path.Combine(LarpMousse130.Bin(special.Root), "xemfg");
                bool has = File.Exists(Path.Combine(xemfg, "MFGUnlocker.dll"));
                layout.Value(has ? "这个内核自带解锁器" : "包里没有 bin\\xemfg\\MFGUnlocker.dll",
                    has ? Theme.Good : Theme.Amber, Theme.Ui, 24);
                layout.Note("LARP 1.3.0 Mousse 的包里自带 bin\\xemfg\\MFGUnlocker.dll 和 RTXMFG-XeSS 组件，引擎自己会加载，" +
                            "Mousse 自己的界面也不写任何 MFG 变量，所以启动器不注入。菜单键在 bin\\RTX40MFG-UI.ini 的 ToggleKey 里。",
                            Theme.Subtext);
                Stack.AddCard(card, layout.Y);
                return;
            }

            MfgUnlocker.Mount mount = MfgUnlocker.Probe(Win.Paths, CoreId);
            if (mount == null)
            {
                layout.Value("这个内核没有可挂的主程序", Theme.Danger, Theme.Small, 22);
                layout.Note("到「内核管理」里选一个装好的内核再回来。", Theme.Faint);
                Stack.AddCard(card, layout.Y);
                return;
            }

            layout.Value((mount.Ready ? "外挂已就位 · " : "外挂不完整 · ") + mount.CoreTitle,
                mount.Ready ? Theme.Good : Theme.Danger, Theme.Small, 22);
            layout.Note("解锁器：" + (mount.HasUnlocker ? "✓ " + mount.UnlockerPath : "✗ 缺失") +
                        "　·　XeMFG 运行库：" + (mount.HasXess ? "✓" : "✗ 缺失") +
                        "　·　Streamline：" + (mount.HasStreamline ? "✓" : "✗ 缺失"), Theme.Subtext);
            layout.Note("菜单键配置文件：" + mount.IniPath, Theme.Faint);

            // 显卡只做展示：N 卡自带 DLSS 帧生成（Streamline），A / I 卡游戏里只有 FSR。
            GpuVendor gpuVendor = Win.PrimaryGpu != null ? Win.PrimaryGpu.Vendor : GpuVendor.Unknown;
            layout.Note("显卡：" + Gpu.VendorName(gpuVendor) +
                        (gpuVendor == GpuVendor.Nvidia
                            ? "　·　N 卡自带 DLSS 帧生成（Streamline）"
                            : "　·　游戏里只有 FSR 帧生成"),
                        Theme.Subtext);

            if (!mount.Ready)
            {
                layout.Note("点下面的「挂到这个内核」，启动器会把解锁器、XeMFG 运行库和 Streamline " +
                            "从已经装齐的内核复制到「" + mount.CoreTitle + "」的主程序旁边。", Theme.Accent);
            }

            int controlWidth = Theme.Px(300);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            // ---------------- 四档开关
            string modeAbout = "自动：菜单键和游戏按键撞了、或者文件没齐，就自动关掉；都不撞就自动开。" +
                               "强制开启：缺文件也照挂。开启：文件齐了才挂。关闭：不加载解锁器。";
            layout.Text("XeSS 外挂解锁器", layout.X, layout.Y, captionWidth - Theme.Px(86), Theme.Px(20), Theme.Ink, Theme.Ui);
            var badge = Widgets.Badge("重开游戏生效", Theme.Accent);
            layout.Put(badge, layout.X + captionWidth - Theme.Px(82), layout.Y - Theme.Px(1), badge.Width, badge.Height);
            int modeAboutH = Theme.MeasureHeight(modeAbout, Theme.Small, captionWidth);
            layout.Text(modeAbout, layout.X, layout.Y + Theme.Px(21), captionWidth, modeAboutH, Theme.Dim, Theme.Small);
            int modeRowH = Math.Max(Theme.Px(30), Theme.Px(21) + modeAboutH + Theme.Px(4));

            string modeNow = MfgUnlocker.NormalizeMode(Win.Prefs.Get(PrefEnvMfgUnlocker));
            SlateCombo modeCombo = StagedCombo(PrefEnvMfgUnlocker, "XeSS 外挂解锁器",
                MfgUnlocker.ModeValues, MfgUnlocker.ModeLabels, modeNow,
                value => Win.Prefs.Set(PrefEnvMfgUnlocker, value ?? MfgUnlocker.ModeOn), true, 300);
            layout.Put(modeCombo, layout.X + captionWidth + Theme.Px(18),
                layout.Y + Math.Max(0, (modeRowH - modeCombo.Height) / 2), controlWidth, modeCombo.Height);
            layout.Y += modeRowH + Theme.Px(12);
            layout.Note("LARP 系内核读 LARP_MFG_UNLOCKER，解锁器放它自己认的 mfg\\ 目录；" +
                        "其它内核不认这个变量，挂着时解锁器会以代理名放在主程序旁边，由系统加载。", Theme.Faint);

            // ---------------- 菜单键
            string keyAbout = "解锁器自己的菜单用哪个键呼出。写进每个内核主程序旁边的 RTX40MFG-UI.ini，" +
                              "改了立刻生效，不用重开游戏。撞了游戏按键的话「按键设置」页会报出来。";
            layout.Text("解锁器菜单键", layout.X, layout.Y, captionWidth - Theme.Px(86), Theme.Px(20), Theme.Ink, Theme.Ui);
            var keyBadge = Widgets.Badge("立刻生效", Theme.Good);
            layout.Put(keyBadge, layout.X + captionWidth - Theme.Px(82), layout.Y - Theme.Px(1), keyBadge.Width, keyBadge.Height);
            int keyAboutH = Theme.MeasureHeight(keyAbout, Theme.Small, captionWidth);
            layout.Text(keyAbout, layout.X, layout.Y + Theme.Px(21), captionWidth, keyAboutH, Theme.Dim, Theme.Small);
            int keyRowH = Math.Max(Theme.Px(30), Theme.Px(21) + keyAboutH + Theme.Px(4));

            int[] keyValues = MfgUnlocker.KeyValues;
            string[] keyLabels = MfgUnlocker.KeyLabels();
            int keyIndex = Array.IndexOf(keyValues, mount.ToggleKey);
            var keyCombo = new SlateCombo();
            keyCombo.SetItems(keyLabels, keyIndex < 0 ? 0 : keyIndex);
            keyCombo.Width = controlWidth;
            // 高度必须显式给：SlateCombo 默认高 0，之前这里只设了宽，下拉被摆成 0 高，整行看不见。
            keyCombo.Height = Theme.Px(30);
            layout.Put(keyCombo, layout.X + captionWidth + Theme.Px(18),
                layout.Y + Math.Max(0, (keyRowH - keyCombo.Height) / 2), controlWidth, keyCombo.Height);
            layout.Y += keyRowH + Theme.Px(12);
            if (keyIndex < 0)
                layout.Note("当前配置文件里的菜单键是 " + MfgUnlocker.KeyName(mount.ToggleKey) +
                            "（" + mount.ToggleKey + "），不在上面的候选里；选一个就会覆盖它。", Theme.Amber);
            keyCombo.SelectedIndexChanged += (s, e) =>
            {
                int i = keyCombo.SelectedIndex;
                if (i < 0 || i >= keyValues.Length) return;
                ApplyMfgToggleKey(keyValues[i]);
            };

            AddPrefEnvRow(layout, PrefEnvFgBackend, "LARP_FG_BACKEND", "补帧节拍由谁负责",
                "larp 是它自带的节拍器；streamline 是 NVIDIA Streamline，帧时间更均匀。" +
                "MFG Unlocker 走的是 Streamline，所以要开 3x–6x 就选 streamline。",
                new[] { "", "larp", "streamline" },
                new[] { "不设置（由游戏内 F10 决定）", "larp（自带节拍）", "streamline（帧时间更稳，MFG 需要）" });

            layout.Note("帧率预期：官方日志实测世界里约 29 帧原生。原生帧率上限是游戏自己定的，谁都改不了；" +
                        "能改的是显示帧数 —— 补帧把 29 帧原生翻成 58 帧显示。", Theme.Faint);

            layout.StartButtons(3);
            if (!mount.Ready)
            {
                var mountBtn = layout.Button("挂到这个内核", ButtonKind.Primary, "download", 150, 32);
                mountBtn.Click += (s, e) => MountMfg();
            }
            var open = layout.Button("打开外挂目录", ButtonKind.Ghost, "folder", 150, 32);
            var remove = layout.Button("卸载外挂", ButtonKind.Ghost, "trash", 120, 32);
            layout.EndButtons();

            open.Click += (s, e) => Win.OpenFolder(mount.ProgramDir);
            remove.Click += (s, e) => RemoveMfgMount(mount);

            Stack.AddCard(card, layout.Y);
        }

        private void MountMfg()
        {
            bool ok;
            string msg = MfgUnlocker.Install(Win.Paths, CoreId, out ok);
            Win.SetStatus(msg);
            Win.AppendLog("XeSS 外挂：" + msg);
            if (ok) AfterChange();
        }

        /// <summary>把菜单键写进每个装了解锁器的内核的 RTX40MFG-UI.ini。</summary>
        private void ApplyMfgToggleKey(int vk)
        {
            // 只写真正装了外挂的内核：Probe 对没装外挂的内核也会返回一个 Mount，
            // 照写会凭空造出一个 RTX40MFG-UI.ini，让那个内核看起来像挂了一半。
            int written = 0;
            foreach (string id in AllCoreIds())
            {
                MfgUnlocker.Mount m = MfgUnlocker.Probe(Win.Paths, id);
                if (m == null || !m.HasUnlocker || string.IsNullOrEmpty(m.IniPath)) continue;
                MfgUnlocker.WriteToggleKey(m.IniPath, vk);
                written++;
            }
            // 解锁器退出时会把它自己面板里的键写回 ini，所以把选择记下来，启动前再写一遍。
            Win.Prefs.Set(PrefMfgToggleKey, vk.ToString(CultureInfo.InvariantCulture));
            Win.Prefs.Save();
            Win.SetStatus("XeSS 外挂菜单键已改成 " + MfgUnlocker.KeyName(vk) + "（写了 " + written + " 个装了外挂的内核）。");
            Win.AppendLog("XeSS 外挂菜单键 → " + MfgUnlocker.KeyName(vk) + "（" + vk + "），写了 " + written + " 个内核的 RTX40MFG-UI.ini");
            AfterChange();
        }

        private List<string> AllCoreIds()
        {
            var ids = new List<string> { "larp" };
            try
            {
                foreach (string dir in Directory.GetDirectories(Win.Paths.CoresRoot))
                    ids.Add(Path.GetFileName(dir));
            }
            catch (Exception) { }
            return ids;
        }

        /// <summary>Deletes the mounted directories of the selected core. Official files are never touched.</summary>
        private void RemoveMfgMount(MfgUnlocker.Mount mount)
        {
            if (mount == null) return;
            var dirs = new List<string>();
            if (mount.NativeMount) dirs.Add(Path.GetDirectoryName(mount.UnlockerPath));
            dirs.Add(mount.StreamlineDir);

            if (SlateDialog.Confirm(this.Root, "卸载 XeSS 补帧外挂",
                "将删除这个内核主程序旁边的这些目录：\n\n" + string.Join("\n", dirs.ToArray()) +
                "\n\n官方运行时的文件一个都不会动，删掉后随时可以重新挂载。\n确定删除吗？",
                "删除", "取消", true) != DialogResult.Yes)
            {
                return;
            }

            int removed = 0;
            foreach (string dir in dirs)
            {
                try
                {
                    if (Directory.Exists(dir)) { Directory.Delete(dir, true); removed++; }
                }
                catch (Exception ex)
                {
                    SlateDialog.Info(this.Root, "卸载未完成", "删不掉 " + dir + "：\n" + ex.Message +
                        "\n\n游戏正在运行时这些 DLL 被占用，请先退出游戏。");
                }
            }

            Win.SetStatus(removed > 0 ? "外挂已卸载，官方运行时恢复原样。" : "没有可删的外挂目录。");
            AfterChange();
        }

        /// <summary>
        /// The frame-rate cap, on its own card and above everything else: it is the one setting that
        /// silently fails, because three different places claim to control it and only one of them is
        /// read when the launcher starts the game.
        /// </summary>
        private void BuildFrameRateCard()
        {
            var card = new SlateCard("帧率上限（强制解锁）", "flame");
            var layout = new CardLayout(card);

            string current = Win.Prefs.Get(PrefEnvFrameRate) ?? string.Empty;
            layout.Value(DescribeFrameRate(current), current.Length == 0 ? Theme.Accent : Theme.Good, Theme.Small, 22);

            AddPrefEnvRow(layout, PrefEnvFrameRate, "LARP_FRAME_RATE", "帧率上限档位",
                "游戏瞄准的每秒帧数，同时决定游戏时钟的最小步长。启动时写进环境变量，" +
                "优先级高于游戏内 F10 菜单和 settings.ini —— 也就是「强制」生效。",
                new[] { "", "30", "40", "60", "120", "240" },
                new[]
                {
                    "不设置（游戏原生 30 帧）",
                    "30 帧",
                    "40 帧",
                    "60 帧",
                    "120 帧",
                    "不限制（240，上限拉满）"
                });

            layout.Note("为什么在游戏菜单里改了没用 —— 有三个地方都叫帧率，只有一个真正生效：", Theme.Subtext);
            layout.Note("① Larp\\options.ini 里的 frame_rate：只有官方的 series-x.cmd / series-s.cmd 会读它。" +
                        "启动器不走那两个脚本，所以那里的值（现在是 60）从头到尾没被读过。", Theme.Faint);
            layout.Note("② 游戏里 F10 菜单改的是 data\\7952987A\\settings.ini 的 frame_rate（现在是 default），" +
                        "而 LARP_FRAME_RATE 环境变量优先级更高，设了就会把它盖掉。", Theme.Faint);
            layout.Note("③ 菜单里的「期望帧率」（desired_fps）：LARP 官方注释写明「没找到读取它的地方」，改它没有任何作用。", Theme.Faint);

            layout.Note("关于「不限制」：LARP 只认 30 / 40 / 60 / 120 / 240 这五个数，填 0 会被直接拒绝" +
                        "（日志里是 LARP_FRAME_RATE=0 is not a value this option takes, not used），" +
                        "所以最接近「不限制」的就是 240 —— 实际帧率由显示器刷新率和显卡性能决定。", Theme.Subtext);
            layout.Note("选「不限制」后如果想顶到显示器刷新率，把下面「垂直同步与帧率」里的垂直同步设为 1；" +
                        "设成 2/3/4 会把帧率再除以 2/3/4。", Theme.Subtext);
            layout.Note("验证方法：进游戏按 F9 看性能面板的帧率；或看 Larp\\logs\\play.log 里 frame rate 那一行，" +
                        "它会写明游戏的原始上限是多少、LARP 把它改成了多少。", Theme.Faint);

            layout.Gap(6);
            layout.Note("重要 —— 为什么「落地能到 60，进世界又锁回 30」：", Theme.Accent);
            layout.Note("上面这个档位改的是 LARP 的帧率上限，它只决定 LARP 在哪些场景愿意跑到 60。" +
                        "但 GTA VI 主机版本身就是官方锁 30 帧的作品（PS5 Pro 也不解锁），进到世界里之后游戏自己把上限压回 30，" +
                        "这一段不受任何 LARP 选项控制，所以「进世界锁 30」是游戏的设计，不是启动器没生效。", Theme.Subtext);
            layout.Note("AMD 分支作者在 4.5.1 的发布说明里写的实测原话是：世界里约 29 帧原生，" +
                        "开 XeSS 2x 补帧后显示约 58 帧 —— 也就是说「60 帧」= 30 原生 + 补帧翻倍，从来不是原生 60。", Theme.Subtext);
            layout.Note("想要世界里显示 60 帧以上，两条路都能走，都不需要换分支：", Theme.Accent);
            layout.Note("　· 补帧器选 MVFG —— 官方自带的一层，任何显卡都能用，最高 6x（下面「补帧」那张卡里选）。", Theme.Subtext);
            layout.Note("　· 或者用「XeSS 补帧外挂」那张卡挂 MFG Unlocker，游戏里按 Backspace 选倍率。", Theme.Subtext);

            Stack.AddCard(card, layout.Y);
        }

        /// <summary>
        /// The hidden larp.exe switches that cover the ground jaxe compiled into its own GPU backend.
        /// None of them are in larp's option table, so the launcher has to write them as environment
        /// variables; all of them default to "not injected", which leaves larp's own behaviour alone.
        /// </summary>
        /// <summary>
        /// 性能调优：全是 larp.exe 读的隐藏环境变量（LARP_OPT_*），属于「内核选项」而不是画质，
        /// 所以由「内核选项」页调用，卡片本身不再放在画质页里。改动照样走那一页的暂存 + 保存。
        /// </summary>
        internal void BuildPerfTuningInto(Stack target, CoreScopedPage page)
        {
            var card = new SlateCard("性能调优", "gauge");
            var layout = new CardLayout(card);

            int on = 0;
            foreach (string[] knob in PerfKnobs)
                if ((page.ValueOf(knob[0], Win.Prefs.Get(knob[0]) ?? string.Empty)) == "1") on++;
            foreach (string[] knob in PerfVersionKnobs)
                if ((page.ValueOf(knob[0], Win.Prefs.Get(knob[0]) ?? string.Empty)).Length > 0) on++;

            layout.Value(on == 0 ? "当前：一项都没开。" : "当前：开了 " + on + " 项。",
                on == 0 ? Theme.Good : Theme.Accent, Theme.Small, 22);
            layout.Note("全部默认「不设置」，也就是不动官方运行时的任何行为。", Theme.Subtext);

            foreach (string[] knob in PerfKnobs)
            {
                page.AddStagedPrefRow(layout, knob[0], knob[2], knob[3],
                    new[] { "", "1", "0" },
                    new[] { "不设置（官方默认）", "开", "关" }, true, null);
            }

            layout.Gap(6);
            layout.Note("下面两项是版本号，不是开关。", Theme.Subtext);

            foreach (string[] knob in PerfVersionKnobs)
            {
                page.AddStagedPrefRow(layout, knob[0], knob[2], knob[3],
                    new[] { "", "4.1", "4.0", "3.1" },
                    new[]
                    {
                        "不设置（用驱动提供的最新版本）",
                        "4.1（FSR 4）",
                        "4.0（FSR 4）",
                        "3.1（FSR 3）"
                    }, true, null);
            }

            layout.StartButtons();
            var reset = layout.Button("全部恢复官方默认", ButtonKind.Secondary, "rotate-ccw", 0, 32);
            reset.Click += (s, e) =>
            {
                foreach (string[] knob in PerfKnobs) page.Stage(knob[0], knob[2], Win.Prefs.Get(knob[0]) ?? string.Empty, string.Empty, v => Win.Prefs.Set(knob[0], v ?? string.Empty));
                foreach (string[] knob in PerfVersionKnobs) page.Stage(knob[0], knob[2], Win.Prefs.Get(knob[0]) ?? string.Empty, string.Empty, v => Win.Prefs.Set(knob[0], v ?? string.Empty));
                Win.SetStatus("性能调优已全部改成官方默认，点「保存改动」才写进配置。");
                page.Rebuild();
            };
            layout.EndButtons();

            layout.Note("开了之后如果游戏不稳或画面异常，把对应项改回「不设置」。", Theme.Faint);

            target.AddCard(card, layout.Y);
        }

        private static string DescribeFrameRate(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "当前：没有设置 → 游戏按自己的原生上限跑（这款是 30 帧），所以你会一直卡在 30。";
            if (value == "240")
                return "当前：LARP_FRAME_RATE=240 → 不限制（上限拉满），实际帧率由显示器刷新率和显卡决定。";
            return "当前：LARP_FRAME_RATE=" + value + " → 启动时强制把游戏上限从 30 改成 " + value + " 帧。";
        }

        private void BuildStatusCard()
        {
            var card = new SlateCard("运行时能力", "info");
            var layout = new CardLayout(card);

            string stamp = "未找到 larp.exe";
            try
            {
                if (File.Exists(Win.Paths.LarpExe))
                {
                    FileInfo info = new FileInfo(Win.Paths.LarpExe);
                    stamp = info.Name + "（" + info.LastWriteTime.ToString("yyyy-MM-dd HH:mm") + "，" + Fs.HumanBytes(info.Length) + "）";
                }
            }
            catch (Exception)
            {
                // keep the fallback text
            }

            layout.Value("已装运行时：" + stamp, Theme.Ink, Theme.Small, 22);
            layout.Block(
                "• 外接超分：DLSS（仅 NVIDIA）、FSR（AMD 与通用）、DittoSR（需要 larp.exe 旁边的 dittosr 文件夹）\r\n" +
                "• 外接补帧：DLSS、FSR、DittoSR，以及 MVFG（LARP 自带的一层，任何显卡都能用，最高 6x）\r\n" +
                "• 游戏原生超分：把「超分器」选「关闭（用游戏自带超分）」，游戏会按输出分辨率的 2/3 渲染后自己放大\r\n" +
                "• 锐化：FSR 用自己的、NVIDIA 用 NIS，游戏自带锐化在外接超分时不会运行\r\n" +
                "• XeSS 补帧：官方版没有编进 xess_fg 这条代码路径，但可以用外部挂载补上 —— 见下面那张卡",
                Theme.Subtext);

            string bin = Win.Paths.BinDir ?? string.Empty;
            bool mounted = File.Exists(Path.Combine(bin, "mfg", "MFGUnlocker.dll")) &&
                           File.Exists(Path.Combine(bin, "streamline", "sl.interposer.dll"));

            layout.Note(
                "本机探测：官方运行时带外部挂载入口 LARP_MFG_UNLOCKER " +
                (HasMfgUnlocker ? "✓ 有" : "✗ 没有") +
                "；XeSS 外挂 " + (mounted ? "已挂载，可以直接用" : "未挂载") +
                "。fg_proxy " + (HasFgProxy ? "可用" : "不可用（官方版没有）") +
                "。不需要换分支。",
                mounted ? Theme.Subtext : Theme.Accent);

            Stack.AddCard(card, layout.Y);
        }

        private void BuildUpscaleCard()
        {
            var card = new SlateCard("超分辨率（外接）", "maximize");
            var layout = new CardLayout(card);

            AddCatalogRow(layout, "upscaler");
            AddCatalogRow(layout, "upscaler_scale");
            AddCatalogRow(layout, "sharpening");

            layout.Note(
                "渲染比例对应关系：1 = 原生（只做抗锯齿）· 0.77 = ultra quality · 0.667 = quality · 0.58 = balanced · " +
                "0.5 = performance · 0.333 = ultra performance。",
                Theme.Faint);
            layout.Note(
                "「关闭（用游戏自带超分）」= 游戏自己的放大；此时下面的「游戏原生渲染」卡片里的渲染比例才会生效。",
                Theme.Faint);

            Stack.AddCard(card, layout.Y);
        }

        private void BuildFrameGenCard()
        {
            var card = new SlateCard("补帧（帧生成）", "refresh");
            var layout = new CardLayout(card);

            AddCatalogRow(layout, "frame_generator");
            AddCatalogRow(layout, "frame_generation");
            AddCatalogRow(layout, "mfg_unlocker");
            AddCatalogRow(layout, "fg_backend");

            string generator = Win.Settings.Get("frame_generator") ?? string.Empty;
            string scale = Win.Settings.Get("frame_generation") ?? string.Empty;
            bool multi = scale == "3x" || scale == "4x" || scale == "5x" || scale == "6x";
            if (multi && (generator == "fsr" || generator == "ditto"))
            {
                layout.Note("⚠ FSR 与 DittoSR 每帧只能生成 1 张（= 2x）。要 3x–6x 请把补帧器换成 DLSS 或 MVFG。", Theme.Accent);
            }

            layout.Note(
                "补帧需要先开外接超分（DLSS / FSR / DittoSR 之一）。MVFG 是 LARP 自带的一层，任何显卡都能用，最高 6x。",
                Theme.Faint);
            layout.Note(
                "要 3x–6x：补帧器选 MVFG（任何显卡），或者用上面那张「XeSS 补帧外挂」挂 MFG Unlocker。" +
                "FSR 与 DittoSR 每帧只能生成 1 张，锁死 2x。", Theme.Faint);

            Stack.AddCard(card, layout.Y);
        }

        private void BuildLatencyCard()
        {
            var card = new SlateCard("低延迟", "clock");
            var layout = new CardLayout(card);

            AddCatalogRow(layout, "reflex");
            AddPrefEnvRow(layout, PrefEnvAntiLag, "LARP_ANTILAG2", "AMD Anti-Lag 2",
                "让驱动尽量晚地开始每一帧，手柄操作更跟手。仅 AMD 显卡。",
                new[] { "", "on", "off" },
                new[] { "不设置（由游戏内设置决定）", "开", "关" });

            layout.Note("帧生成运行时 Anti-Lag 2 会自动关闭（游戏内说明：Off by itself while frame generation runs）。", Theme.Faint);

            Stack.AddCard(card, layout.Y);
        }

        private void BuildAntiAliasingCard()
        {
            var card = new SlateCard("抗锯齿", "check");
            var layout = new CardLayout(card);

            AddPinRow(layout, "taa", "游戏自带 TAA",
                "游戏自带的时间性抗锯齿：0 关，1 开（游戏默认），2 更强。外接超分生效时 LARP 会自动把它设成 0。",
                new Dictionary<string, string>
                {
                    { "default", "不设置（交给 LARP 自动决定）" },
                    { "0", "0（关闭游戏抗锯齿）" },
                    { "1", "1（开启，游戏默认）" },
                    { "2", "2（更强）" }
                });

            AddCatalogRow(layout, "keep_game_taa");

            AddOptionIniRow(layout, PrefOptGameTaa, "game_taa", "游戏自带抗锯齿（分支 4.6 键名）", HasGameTaa,
                new[] { "", "auto", "keep" },
                new[] { "不设置（4.6.1 默认 auto）", "auto（超分时关掉游戏抗锯齿）", "keep（保留游戏自带抗锯齿）" },
                HasGameTaa
                    ? "AMD 分支 4.6 把 keep_game_taa 改名成 game_taa：上面那一行（LARP_KEEP_GAME_TAA）对 4.6 不再生效，请用这一项。" +
                      "4.6.1 起默认回到 auto —— 用 FSR / XeSS / DLSS 超分时自动关掉游戏自带抗锯齿（两者同时开画面会发糊）；" +
                      "细线条有锯齿或闪烁时改成 keep（分支自带启动器：Problems → Game's anti-aliasing → Keep the game's own）。"
                    : "已装运行时没有 game_taa（官方 v1.2.4-amd 仍是旧键 keep_game_taa），这一项被禁用。");

            AddPinRow(layout, "map_msaa", "地图多重采样",
                "游戏自带的地图多重采样抗锯齿（与 TAA 相互独立）。",
                new Dictionary<string, string>
                {
                    { "default", "不设置" },
                    { "off", "关" },
                    { "on", "开" }
                });

            string upscaler = Win.Settings.Get("upscaler") ?? string.Empty;
            string taa = Win.Prefs.Get(UpscalePins.PrefKeyFor("taa")) ?? string.Empty;
            string keep = Win.Settings.Get("keep_game_taa") ?? string.Empty;
            bool external = upscaler == "dlss" || upscaler == "fsr" || upscaler == "dittosr";

            if (external)
            {
                layout.Note("已选外接超分（" + upscaler.ToUpperInvariant() + "）：LARP 会自动把游戏 TAA 设为 0，游戏内抗锯齿不生效。", Theme.Subtext);
                if (taa == "1" || taa == "2" || keep == "1")
                {
                    layout.Note("⚠ 你同时把 TAA 固定为开启或选了「保留游戏自带 TAA」，游戏抗锯齿会重新生效。" +
                                "想让启动器压住它，请把「游戏自带 TAA」设为 0（关闭）并把「保留游戏自带 TAA」设为绕过。", Theme.Accent);
                }
            }
            else
            {
                layout.Note("当前没有选外接超分：游戏自带 TAA 按上面的设置生效。", Theme.Faint);
            }

            Stack.AddCard(card, layout.Y);
        }

        private void BuildVsyncCard()
        {
            var card = new SlateCard("垂直同步与帧率", "clock");
            var layout = new CardLayout(card);

            AddPinRow(layout, "sync_interval", "垂直同步（sync_interval）",
                "显示器每几帧刷新一次：1 = 每帧同步（标准垂直同步，可消除画面撕裂），2/3/4 = 每 2/3/4 帧同步。" +
                "它只在帧率上限为 0（不限）时才会限制帧率。",
                new Dictionary<string, string>
                {
                    { "default", "不设置（游戏默认）" },
                    { "1", "1（每帧同步 = 垂直同步开）" },
                    { "2", "2（每 2 帧）" },
                    { "3", "3（每 3 帧）" },
                    { "4", "4（每 4 帧）" }
                });

            layout.Note("帧率上限本身在上面那张「帧率上限（强制解锁）」卡里。", Theme.Subtext);
            layout.Note("画面撕裂严重时：把「垂直同步」设为 1，并把上面的帧率上限选「不限制（240）」。", Theme.Subtext);

            Stack.AddCard(card, layout.Y);
        }

        private void BuildNativeCard()
        {
            var card = new SlateCard("游戏原生渲染", "gpu");
            var layout = new CardLayout(card);

            AddPinRow(layout, "scaling_mode", "游戏自带渲染比例",
                "游戏自己的渲染尺寸占输出尺寸的比例。外接超分（DLSS/FSR/DittoSR）生效时会被超分档位取代。",
                new Dictionary<string, string>
                {
                    { "default", "不设置（游戏默认）" },
                    { "1/1", "1/1（原生）" },
                    { "1/2", "1/2" },
                    { "2/3", "2/3" },
                    { "3/4", "3/4" },
                    { "4/5", "4/5" },
                    { "5/6", "5/6" },
                    { "7/8", "7/8" },
                    { "9/10", "9/10" },
                    { "11/12", "11/12" },
                    { "14/15", "14/15" },
                    { "29/30", "29/30" }
                });

            AddPinRow(layout, "vrs_enabled", "可变速率着色（VRS）",
                "游戏自带的可变速率着色，着色器按区域降低精度以省性能。",
                new Dictionary<string, string>
                {
                    { "default", "不设置" },
                    { "off", "关" },
                    { "on", "开" }
                });

            Stack.AddCard(card, layout.Y);
        }

        private void BuildAmdCard()
        {
            var card = new SlateCard("AMD 分支专属（options.ini）", "warn");
            var layout = new CardLayout(card);

            layout.Block(
                "AMD 分支 4.5 起把 XeSS 补帧、FSR 补帧代理与管线保持写进了 options.ini，官方 v1.2.x 没有这些键。" +
                "只有已装运行时里探测到对应键时，下面两项才会启用。",
                Theme.Subtext);

            AddOptionIniRow(layout, PrefOptXessFg, "xess_fg", "Intel XeSS 补帧", HasXessFg,
                new[] { "", "off", "2x", "3x", "4x" },
                new[] { "不设置（4.6.1 默认 off）", "off（关）", "2x", "3x", "4x" },
                HasXessFg
                    ? "4.6.1 起默认关闭：它把 RX 7600 8GB 从 22 帧拖到 8 帧、RX 6600 8GB 拖到 3～6 帧，甚至在游戏菜单里也照跑。" +
                      "分支建议：显存 ≥12GB 的 A 卡 / I 卡用 XeSS 2x，N 卡用 DLSS 2x。8GB 卡请保持 off。"
                    : "已装运行时没有 xess_fg（官方 v1.2.4-amd 没有这个键），这一项被禁用。");

            AddOptionIniRow(layout, PrefOptFgProxy, "fg_proxy", "FSR 补帧代理（AMD 交换链）", HasFgProxy,
                new[] { "", "off", "on" },
                new[] { "不设置（4.6.1 默认 off）", "off（larp 自己给 FSR 补帧配速）", "on（走 AMD 交换链）" },
                HasFgProxy
                    ? "4.6.1 起默认 off：larp 重新自己给 FSR 补帧配速，AMD 交换链降级成可选项（分支启动器：Problems → Frame generation pacing）。" +
                      "4.6.1 修掉了走 AMD 交换链时 FSR 补帧黑屏闪烁（RX 6000 / 7000 / 9000 都有），想用交换链可以改成 on。"
                    : "已装运行时没有 fg_proxy（官方 v1.2.4-amd 没有这个键），这一项被禁用。");

            layout.Block(
                "AMD 分支 4.6 新增的三个键（官方 v1.2.4-amd 没有这些键，探测到才会启用）：\r\n" +
                "• compile_threads：着色器编译线程数，4.6 默认 max（用满所有线程）；编译着色器时崩溃才需要改回旧设置。\r\n" +
                "• fg_hudless：生成帧里不含 HUD，4.6 默认 on（小地图、标记、文字转弯不再拖影）；过场动画崩溃时改成在生成帧里画 HUD。\r\n" +
                "• wave_lanes：着色器波宽；以前为绕开 RX 9000 崩溃设成 32 的，4.6 要改回 default。\r\n" +
                "本启动器直接调 larp.exe、不读 options.ini，所以下面三项除了写 options.ini（给包里的 series-x.cmd 用）以外，" +
                "还会在启动时按下面的说明传等效的环境变量或命令行参数。",
                Theme.Subtext);
            AddOptionIniRow(layout, PrefOptCompileThreads, "compile_threads", "着色器编译线程", HasCompileThreads,
                new[] { "", "max" },
                new[] { "不设置（分支默认 max）", "max（用满所有线程）" },
                HasCompileThreads
                    ? "AMD 分支 4.6：默认已经用满所有线程；只有编译着色器时崩溃才需要旧设置（旧值名分支没写明，可在「启动参数」页的 options.ini 里手写）。" +
                      "选 max 时启动器还会传 LARP_PRELOAD_THREADS=max（官方文档：max = 用满所有逻辑处理器）。"
                    : "已装运行时没有 compile_threads（需要 AMD 分支 4.6+），这一项被禁用。");

            AddOptionIniRow(layout, PrefOptFgHudless, "fg_hudless", "生成帧不含 HUD", HasFgHudless,
                new[] { "", "on", "off" },
                new[] { "不设置（默认 on）", "on（生成帧不含 HUD）", "off（HUD 画进生成帧）" },
                HasFgHudless
                    ? "AMD 分支 4.6 默认 on，小地图 / 标记 / 文字转弯不再拖影；过场动画里开帧生成崩溃时改成 off。" +
                      "这一项和官方环境变量 LARP_FG_HUDLESS 是同一个开关：选 off 时启动器会传 LARP_FG_HUDLESS=0（官方默认 on，0/off/false/no 关闭）。"
                    : "已装运行时没有 fg_hudless / LARP_FG_HUDLESS，这一项被禁用。");

            AddOptionIniRow(layout, PrefOptWaveLanes, "wave_lanes", "着色器波宽（只写 options.ini）", HasWaveLanes,
                new[] { "", "default", "32" },
                new[] { "不设置", "default（自动）", "32（旧的 RX 9000 变通）" },
                HasWaveLanes
                    ? "AMD 分支 4.6：如果你以前为了绕开 RX 9000 崩溃把 wave_lanes 设成 32，现在要改回 default。" +
                      "这一项只写 options.ini（分支自带 launcher / series-x.cmd 读）；用本启动器启动时请改用「启动参数」页的 LARP_HOST_MAX_WAVE（32 / 64 / 不设置），两个不要同时设。"
                    : "已装运行时没有 wave_lanes（需要 AMD 分支 4.6+），这一项被禁用。");

            layout.Block(
                "AMD 分支 4.6.1 新增的崩溃修复与变通（4.6.1 才有的键 / 环境变量，探测到才会启用）：\r\n" +
                "• LARP_COMPILER_GUARD：A 卡上默认已开。着色器编译器在构建管线时崩溃不再直接结束游戏，会记录并跳过那条管线。\r\n" +
                "• LARP_TILES_AFTER_COPIES：默认已开。修掉「拷贝队列写流式几何体时图形队列改了同一批缓冲的 tile 映射」这个竞态，" +
                "它是页错误设备丢失（RX 9070 XT 上 8 分钟里 D3D12 调试层报了 37 次）背后的原因。\r\n" +
                "• audio_reverb：写进 options.ini 的变通，繁忙场景里声音爆音时设成 off。",
                Theme.Subtext);

            if (HasCompilerGuard)
            {
                AddPrefEnvRow(layout, PrefEnvCompilerGuard, "LARP_COMPILER_GUARD", "着色器编译器崩溃保护",
                    "4.6.1 起 A 卡默认已开：驱动着色器编译器在构建管线时崩溃，不再直接结束游戏，而是记进日志并跳过那条管线。" +
                    "只有想复现原始崩溃行为时才关掉。",
                    new[] { "", "1", "0" },
                    new[] { "不设置（分支默认：开）", "1（开）", "0（关）" });
            }

            if (HasTilesAfterCopies)
            {
                AddPrefEnvRow(layout, PrefEnvTilesAfterCopies, "LARP_TILES_AFTER_COPIES", "tile 映射等拷贝完成",
                    "4.6.1 默认已开：图形队列改 tile 映射前先等拷贝队列写完流式几何体，修掉页错误设备丢失背后的竞态；" +
                    "作者实测关掉也不掉帧，所以没有理由关。这一项只写环境变量，不进 options.ini。",
                    new[] { "", "1", "0" },
                    new[] { "不设置（分支默认：开）", "1（开）", "0（关）" });
            }

            AddOptionIniRow(layout, PrefOptAudioReverb, "audio_reverb", "音频混响（爆音变通）", HasAudioReverb,
                new[] { "", "on", "off" },
                new[] { "不设置（分支默认 on）", "on（开）", "off（关，繁忙场景爆音时用）" },
                HasAudioReverb
                    ? "4.6.1 更新说明里点名的变通：繁忙场景里声音噼啪爆音时，把 audio_reverb 设成 off。这一项只写 options.ini。"
                    : "已装运行时没有 audio_reverb（需要 AMD 分支 4.6.1+），这一项被禁用。");

            if (!HasXessFg)
            {
                layout.StartButtons();
                var update = layout.Button("打开 LARP 更新页", ButtonKind.Secondary, "download", 0, 32);
                update.Click += (s, e) => Win.ShowPage("update");
                layout.EndButtons();
                layout.Note("提示：这两项是 AMD 分支 4.5 写进 options.ini 的键，当前装的官方运行时探测不到，" +
                            "所以被禁用 —— 不需要换分支。XeSS 补帧走上面那张「XeSS 补帧外挂」卡。", Theme.Faint);
            }

            Stack.AddCard(card, layout.Y);
        }

        // ------------------------------------------------------------------ row builders

        /// <summary>Row backed by a DoujieHub.Core catalog option (written to launcher.ini, turned into a LARP_* env var).</summary>
        private void AddCatalogRow(CardLayout layout, string key)
        {
            OptionDef option = Catalog.ForPage(Catalog.PageQuality).FirstOrDefault(o => o.Key == key);
            if (option == null) return;

            Channel channel = Win.EffectiveChannel;
            bool usable = option.IsSettable && Gpu.ScopeMatches(option.Scope, channel);
            int controlWidth = Theme.Px(300);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            string about = option.About ?? string.Empty;
            if (!Gpu.ScopeMatches(option.Scope, channel))
            {
                about += "（当前渠道不可用：仅 " + Gpu.ScopeBadge(option.Scope) + "）";
            }

            // 徽标右对齐到控件左沿内侧 6px。写死偏移时，徽标一宽（"NVIDIA 专用" 90px）右边就会压到下拉框上。
            SlateBadge scopeBadge = null;
            if (option.Scope != GpuScope.Any)
            {
                scopeBadge = Widgets.Badge(Gpu.ScopeBadge(option.Scope),
                    Theme.VendorColor(option.Scope == GpuScope.AmdOnly ? GpuVendor.Amd : GpuVendor.Nvidia));
            }
            int badgeReserve = scopeBadge != null ? scopeBadge.Width + Theme.Px(12) : 0;

            layout.Text(option.Label, layout.X, layout.Y, captionWidth - badgeReserve, Theme.Px(20),
                usable ? Theme.Ink : Theme.Faint, Theme.Ui);
            if (scopeBadge != null)
            {
                layout.Put(scopeBadge, layout.X + captionWidth - scopeBadge.Width - Theme.Px(6),
                    layout.Y - Theme.Px(1), scopeBadge.Width, scopeBadge.Height);
            }

            int aboutHeight = Theme.MeasureHeight(about, Theme.Small, captionWidth);
            layout.Text(about, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);
            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));

            string current = Win.Settings.Get(option.Key) ?? string.Empty;
            var values = new List<string>();
            var labels = new List<string>();
            for (int i = 0; i < option.Values.Length; i++)
            {
                values.Add(option.Values[i]);
                labels.Add(option.Labels != null && i < option.Labels.Length ? option.Labels[i] : option.Values[i]);
            }

            string optionKey = option.Key;
            SlateCombo combo = StagedCombo(optionKey, option.Label, values.ToArray(), labels.ToArray(), current, value =>
            {
                if (string.IsNullOrEmpty(value)) Win.Settings.Clear(optionKey);
                else Win.Settings.Set(optionKey, value);
            }, usable, 300);
            layout.Put(combo, layout.X + captionWidth + Theme.Px(18), layout.Y + Math.Max(0, (rowHeight - combo.Height) / 2),
                controlWidth, combo.Height);

            layout.Y += rowHeight + Theme.Px(12);
        }

        /// <summary>Row whose value becomes an environment variable that DoujieHub.Core's catalog does not know.</summary>
        private void AddPrefEnvRow(CardLayout layout, string prefKey, string envName, string label, string about,
            string[] values, string[] labels)
        {
            AddStagedPrefRow(layout, prefKey, label, about, values, labels, true,
                             "启动时写入环境变量 " + envName + "，优先于游戏内同名选项。");
        }

        /// <summary>
        /// 暂存版的环境变量行：改了只记在待保存列表里，点「保存改动」才写进 launcher-prefs.ini。
        /// </summary>
        private void AddStagedPrefRow(CardLayout layout, string prefKey, string label, string about,
            string[] values, string[] labels, bool enabled, string tail)
        {
            int controlWidth = Theme.Px(300);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            layout.Text(label, layout.X, layout.Y, captionWidth - Theme.Px(86), Theme.Px(20), Theme.Ink, Theme.Ui);
            var badge = Widgets.Badge("重开游戏生效", Theme.Accent);
            layout.Put(badge, layout.X + captionWidth - Theme.Px(82), layout.Y - Theme.Px(1), badge.Width, badge.Height);
            int aboutHeight = Theme.MeasureHeight(about, Theme.Small, captionWidth);
            layout.Text(about, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);
            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));

            string current = Win.Prefs.Get(prefKey) ?? string.Empty;
            SlateCombo combo = StagedCombo(prefKey, label, values, labels, current,
                value => Win.Prefs.Set(prefKey, value ?? string.Empty), enabled, 300);
            layout.Put(combo, layout.X + captionWidth + Theme.Px(18), layout.Y + Math.Max(0, (rowHeight - combo.Height) / 2),
                controlWidth, combo.Height);

            layout.Y += rowHeight + Theme.Px(12);
            if (!string.IsNullOrEmpty(tail)) layout.Note(tail, Theme.Faint);
        }

        /// <summary>
        /// The row itself, usable from any page: a caption + explanation on the left, a combo on the right
        /// whose value is stored in launcher prefs and written as an environment variable at launch.
        /// The empty first value means "do not set the variable", which leaves larp's own default alone.
        /// </summary>
        internal static void AddPrefEnvRowCore(CardLayout layout, LauncherPrefs prefs, string prefKey, string envName,
            string label, string about, string[] values, string[] labels, Action afterChange)
        {
            int controlWidth = Theme.Px(300);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            layout.Text(label, layout.X, layout.Y, captionWidth - Theme.Px(86), Theme.Px(20), Theme.Ink, Theme.Ui);
            var badge = Widgets.Badge("重开游戏生效", Theme.Accent);
            layout.Put(badge, layout.X + captionWidth - Theme.Px(82), layout.Y - Theme.Px(1), badge.Width, badge.Height);
            int aboutHeight = Theme.MeasureHeight(about, Theme.Small, captionWidth);
            layout.Text(about, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);
            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));

            string current = prefs.Get(prefKey) ?? string.Empty;
            var combo = new SlateCombo();
            combo.SetItems(labels, Math.Max(0, Array.IndexOf(values, current)));
            combo.Width = controlWidth;
            combo.Height = Theme.Px(30);
            combo.SelectedIndexChanged += (s, e) =>
            {
                int index = combo.SelectedIndex;
                if (index < 0 || index >= values.Length) return;
                prefs.Set(prefKey, values[index]);
                if (afterChange != null) afterChange();
            };
            layout.Put(combo, layout.X + captionWidth + Theme.Px(18), layout.Y + Math.Max(0, (rowHeight - combo.Height) / 2),
                controlWidth, combo.Height);

            layout.Y += rowHeight + Theme.Px(12);
            layout.Note("启动时写入环境变量 " + envName + "，优先于游戏内同名选项。", Theme.Faint);
        }

        /// <summary>Row pinned into settings.ini before every launch (no environment variable exists for it).</summary>
        private void AddPinRow(CardLayout layout, string iniKey, string label, string about,
            Dictionary<string, string> valueLabels)
        {
            int controlWidth = Theme.Px(300);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            GameOption ini = _ini.FirstOrDefault(o => string.Equals(o.Key, iniKey, StringComparison.OrdinalIgnoreCase));
            string inGame = ini != null ? ini.Value : "（settings.ini 里没有这一项）";

            layout.Text(label, layout.X, layout.Y, captionWidth - Theme.Px(70), Theme.Px(20), Theme.Ink, Theme.Ui);
            var badge = Widgets.Badge("启动器固定", Theme.Accent);
            layout.Put(badge, layout.X + captionWidth - Theme.Px(66), layout.Y - Theme.Px(1), badge.Width, badge.Height);

            string full = about + "\r\n游戏内当前值：" + inGame;
            int aboutHeight = Theme.MeasureHeight(full, Theme.Small, captionWidth);
            layout.Text(full, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);
            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));

            var values = new List<string> { string.Empty };
            var labels = new List<string> { "不固定（交给游戏内设置）" };
            foreach (KeyValuePair<string, string> pair in valueLabels)
            {
                values.Add(pair.Key);
                labels.Add(pair.Value);
            }

            string prefKey = UpscalePins.PrefKeyFor(iniKey);
            string current = Win.Prefs.Get(prefKey) ?? string.Empty;
            SlateCombo combo = StagedCombo(prefKey, label, values.ToArray(), labels.ToArray(), current,
                value => Win.Prefs.Set(prefKey, value ?? string.Empty), true, 300);
            layout.Put(combo, layout.X + captionWidth + Theme.Px(18), layout.Y + Math.Max(0, (rowHeight - combo.Height) / 2),
                controlWidth, combo.Height);

            layout.Y += rowHeight + Theme.Px(12);
            layout.Note("这一项没有环境变量：启动器会在每次启动前把它写回 settings.ini，游戏内 F10 菜单里改了也会被下次启动覆盖。",
                Theme.Faint);
        }

        /// <summary>Row written into options.ini (AMD-branch-only keys).</summary>
        private void AddOptionIniRow(CardLayout layout, string prefKey, string iniKey, string label, bool supported,
            string[] values, string[] labels, string about = null)
        {
            int controlWidth = Theme.Px(300);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            if (string.IsNullOrEmpty(about))
                about = supported
                    ? "写入 options.ini 的 " + iniKey + "，仅 AMD 分支 4.5+ 读取。"
                    : "已装运行时不支持 " + iniKey + "（需要 AMD 分支 4.5+），因此这一项被禁用。";

            layout.Text(label, layout.X, layout.Y, captionWidth, Theme.Px(20), supported ? Theme.Ink : Theme.Faint, Theme.Ui);
            int aboutHeight = Theme.MeasureHeight(about, Theme.Small, captionWidth);
            layout.Text(about, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);
            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));

            string current = Win.Prefs.Get(prefKey) ?? string.Empty;
            SlateCombo combo = StagedCombo(prefKey, label, values, labels, current,
                value => Win.Prefs.Set(prefKey, value ?? string.Empty), supported, 300);
            layout.Put(combo, layout.X + captionWidth + Theme.Px(18), layout.Y + Math.Max(0, (rowHeight - combo.Height) / 2),
                controlWidth, combo.Height);

            layout.Y += rowHeight + Theme.Px(12);
        }

        /// <summary>Saves prefs/settings, then rebuilds while keeping the scroll position.</summary>
        private void AfterChange()
        {
            try
            {
                Win.SaveSettings();
                Win.Prefs.Save();
            }
            catch (Exception)
            {
                // a failed save must not break the page
            }

            int scroll = 0;
            try { scroll = -Root.AutoScrollPosition.Y; }
            catch (Exception) { scroll = 0; }

            Rebuild();

            try
            {
                if (scroll > 0) Root.AutoScrollPosition = new Point(0, scroll);
            }
            catch (Exception)
            {
                // the range may be shorter than the old offset; WinForms clamps it anyway
            }
        }
    }

    /// <summary>Applies the pinned settings.ini keys, the extra environment variables and the options.ini keys at launch.</summary>
    internal static class UpscalePins
    {
        private static byte[] _exeBytes;
        private static bool _exeRead;

        /// <summary>The installed larp.exe, read once per process (the capability probes share it).</summary>
        internal static byte[] ExeBytes(AppPaths paths)
        {
            if (_exeRead) return _exeBytes;
            _exeRead = true;
            try
            {
                if (paths == null || string.IsNullOrEmpty(paths.LarpExe) || !File.Exists(paths.LarpExe)) return null;
                _exeBytes = File.ReadAllBytes(paths.LarpExe);
            }
            catch (Exception)
            {
                _exeBytes = null;
            }
            return _exeBytes;
        }

        /// <summary>True when the installed runtime knows that command-line flag.</summary>
        internal static bool ExeHasFlag(AppPaths paths, string flag)
        {
            byte[] bytes = ExeBytes(paths);
            if (bytes == null || string.IsNullOrEmpty(flag)) return false;
            int n = flag.Length;
            for (int i = 0; i + n <= bytes.Length; i++)
            {
                bool hit = true;
                for (int j = 0; j < n; j++)
                {
                    if (bytes[i + j] != (byte)flag[j]) { hit = false; break; }
                }
                if (hit) return true;
            }
            return false;
        }

        /// <summary>
        /// The AMD-branch option keys the launcher also passes as command-line flags, but only when the
        /// installed runtime really has the flag: options.ini is not read when larp.exe is started
        /// directly, and an unknown flag would only make the game refuse to start.
        /// </summary>
        internal static void ApplyForkArgs(LaunchPlan plan, AppPaths paths, LauncherPrefs prefs)
        {
            if (plan == null || paths == null || prefs == null) return;
            try
            {
                var tokens = new List<string>();
                AppendFlag(tokens, paths, prefs, "--game-taa", UpscalePage.PrefOptGameTaa);
                AppendFlag(tokens, paths, prefs, "--compile-threads", UpscalePage.PrefOptCompileThreads);
                AppendFlag(tokens, paths, prefs, "--fg-hudless", UpscalePage.PrefOptFgHudless);
                AppendFlag(tokens, paths, prefs, "--wave-lanes", UpscalePage.PrefOptWaveLanes);
                // In front of the "--" separator: what follows it is passed to the game, not to larp.
                PlanTweaks.InsertOptions(plan, tokens);

                // The launcher starts larp.exe directly, so options.ini alone would do nothing.
                // Two of the four keys have an equivalent variable that larp.exe itself reads.
                string hudless = prefs.Get(UpscalePage.PrefOptFgHudless);
                if (string.Equals(hudless, "off", StringComparison.OrdinalIgnoreCase) &&
                    !plan.Env.ContainsKey("LARP_FG_HUDLESS"))
                {
                    plan.Env["LARP_FG_HUDLESS"] = "0";
                }

                string threads = prefs.Get(UpscalePage.PrefOptCompileThreads);
                if (string.Equals(threads, "max", StringComparison.OrdinalIgnoreCase) &&
                    !plan.Env.ContainsKey("LARP_PRELOAD_THREADS"))
                {
                    plan.Env["LARP_PRELOAD_THREADS"] = "max";
                }
            }
            catch (Exception)
            {
                // purely additive; ignore
            }
        }

        private static void AppendFlag(List<string> tokens, AppPaths paths, LauncherPrefs prefs, string flag, string prefKey)
        {
            string value = prefs.Get(prefKey);
            if (string.IsNullOrEmpty(value)) return;
            if (!ExeHasFlag(paths, flag)) return;
            tokens.Add(flag);
            tokens.Add(value);
        }

        /// <summary>settings.ini keys the launcher can pin (they have no LARP_* environment variable).</summary>
        internal static readonly string[] PinKeys = { "taa", "sync_interval", "scaling_mode", "map_msaa", "vrs_enabled" };

        internal static string PrefKeyFor(string iniKey)
        {
            return "pin_" + iniKey;
        }

        /// <summary>Writes every pinned key back into settings.ini. Returns how many were applied.</summary>
        internal static int Apply(AppPaths paths, LauncherPrefs prefs, Action<string> log)
        {
            if (paths == null || prefs == null) return 0;
            int applied = 0;

            try
            {
                if (!string.IsNullOrEmpty(paths.TitleSettingsIni) && File.Exists(paths.TitleSettingsIni))
                {
                    foreach (string key in PinKeys)
                    {
                        string value = prefs.Get(PrefKeyFor(key));
                        if (string.IsNullOrEmpty(value)) continue;
                        GameSettings.Save(paths.TitleSettingsIni, key, value);
                        applied++;
                        if (log != null) log("启动器固定：settings.ini " + key + " = " + value);
                    }
                }
            }
            catch (Exception ex)
            {
                if (log != null) log("写回 settings.ini 失败：" + ex.Message);
            }

            try
            {
                if (!string.IsNullOrEmpty(paths.OptionsIni) && File.Exists(paths.OptionsIni))
                {
                    WriteOptionIni(paths.OptionsIni, "xess_fg", prefs.Get(UpscalePage.PrefOptXessFg), log);
                    WriteOptionIni(paths.OptionsIni, "fg_proxy", prefs.Get(UpscalePage.PrefOptFgProxy), log);
                    WriteOptionIni(paths.OptionsIni, "game_taa", prefs.Get(UpscalePage.PrefOptGameTaa), log);
                    WriteOptionIni(paths.OptionsIni, "compile_threads", prefs.Get(UpscalePage.PrefOptCompileThreads), log);
                    WriteOptionIni(paths.OptionsIni, "fg_hudless", prefs.Get(UpscalePage.PrefOptFgHudless), log);
                    WriteOptionIni(paths.OptionsIni, "wave_lanes", prefs.Get(UpscalePage.PrefOptWaveLanes), log);
                    WriteOptionIni(paths.OptionsIni, "audio_reverb", prefs.Get(UpscalePage.PrefOptAudioReverb), log);
                }
            }
            catch (Exception ex)
            {
                if (log != null) log("写回 options.ini 失败：" + ex.Message);
            }

            return applied;
        }

        private static void WriteOptionIni(string path, string key, string value, Action<string> log)
        {
            if (string.IsNullOrEmpty(value)) return;
            IniFile ini = IniFile.Load(path);
            ini.Set(null, key, value);
            ini.Save();
            if (log != null) log("启动器写入：options.ini " + key + " = " + value);
        }

        /// <summary>
        /// Adds the environment variables DoujieHub.Core's planner does not cover.
        ///
        /// Two passes. The first is generic: every catalog option the user explicitly set in the
        /// launcher goes out under its own LARP_* name — without this the 超分与补帧 dropdowns wrote
        /// to launcher.ini and never reached the game (frame_generator / frame_generation /
        /// upscaler / upscaler_scale / sharpening / reflex were all dead). The second is the
        /// hand-written extras below, which therefore wins on any key both touch.
        /// </summary>
        internal static void ApplyEnv(LaunchPlan plan, AppPaths paths, LauncherPrefs prefs, LauncherSettings settings = null)
        {
            if (plan == null || prefs == null) return;
            try
            {
                // ---- generic pass: whatever was explicitly chosen in the launcher reaches the game
                if (settings != null)
                {
                    foreach (OptionDef option in Catalog.All)
                    {
                        if (option == null || !option.IsSettable || string.IsNullOrEmpty(option.Env)) continue;
                        if (!settings.IsExplicit(option.Key)) continue;
                        string chosen = settings.Get(option.Key);
                        // The first entry of most catalogs is "" = 不设置; injecting that would pin the
                        // option to an empty value and stop larp falling back to its own default.
                        if (string.IsNullOrEmpty(chosen)) continue;
                        plan.Env[option.Env] = chosen;
                    }
                }

                string frameRate = prefs.Get(UpscalePage.PrefEnvFrameRate);
                if (!string.IsNullOrEmpty(frameRate)) plan.Env["LARP_FRAME_RATE"] = frameRate;

                string antiLag = prefs.Get(UpscalePage.PrefEnvAntiLag);
                if (!string.IsNullOrEmpty(antiLag)) plan.Env["LARP_ANTILAG2"] = antiLag;

                // ---- input: device, glyphs and the pad channel, all plain env vars (no game file touched)
                string controls = prefs.Get(UpscalePage.PrefEnvControls);
                if (!string.IsNullOrEmpty(controls)) plan.Env["LARP_CONTROLS"] = controls;

                string prompts = prefs.Get(UpscalePage.PrefEnvPrompts);
                if (!string.IsNullOrEmpty(prompts)) plan.Env["LARP_PROMPTS"] = prompts;

                string mapMouse = prefs.Get(UpscalePage.PrefEnvMapMouse);
                if (!string.IsNullOrEmpty(mapMouse)) plan.Env["LARP_MAP_MOUSE"] = mapMouse;

                // ---- AMD branch 4.6.1 crash guards: both default to on inside larp, so only an explicit
                // choice is injected (the empty first value means "leave larp's own default alone").
                string compilerGuard = prefs.Get(UpscalePage.PrefEnvCompilerGuard);
                if (!string.IsNullOrEmpty(compilerGuard)) plan.Env["LARP_COMPILER_GUARD"] = compilerGuard;

                string tilesAfterCopies = prefs.Get(UpscalePage.PrefEnvTilesAfterCopies);
                if (!string.IsNullOrEmpty(tilesAfterCopies)) plan.Env["LARP_TILES_AFTER_COPIES"] = tilesAfterCopies;

                // Pad channel: pointing LARP_SDL_PATH at a folder that holds no SDL3.dll makes larp fall
                // back to XInput, which is what Menyoo's SDL3 hooks leave alone. The game folder is not
                // modified and SDL3.dll stays where the official build put it.
                string padChannel = prefs.Get(UpscalePage.PrefPadChannel);
                if (padChannel == "xinput")
                {
                    string noSdl = Path.Combine(Path.GetTempPath(), "larp-launcher-no-sdl");
                    try { Directory.CreateDirectory(noSdl); }
                    catch (Exception) { }
                    plan.Env["LARP_SDL_PATH"] = noSdl;
                }

                // ---- performance knobs: not in larp's option table, so they only exist as raw env vars
                foreach (string[] knob in UpscalePage.PerfKnobs)
                {
                    string chosen = prefs.Get(knob[0]);
                    if (string.IsNullOrEmpty(chosen)) continue;
                    plan.Env[knob[1]] = chosen;
                }
                foreach (string[] knob in UpscalePage.PerfVersionKnobs)
                {
                    string chosen = prefs.Get(knob[0]);
                    if (string.IsNullOrEmpty(chosen)) continue;
                    plan.Env[knob[1]] = chosen;
                }

                // ---- XeSS 外挂解锁器：放在 CoreTweaks.Apply 末尾注入，
                // 因为 CoreManager.ApplyToPlan 会把非内置 larp 内核的 LARP_* 变量整段清掉。
                string backend = prefs.Get(UpscalePage.PrefEnvFgBackend);
                if (!string.IsNullOrEmpty(backend)) plan.Env["LARP_FG_BACKEND"] = backend;
            }
            catch (Exception)
            {
                // purely additive; ignore
            }
        }

        /// <summary>Human-readable summary of what the launcher currently pins (for other pages).</summary>
        internal static List<string> Describe(LauncherPrefs prefs)
        {
            var result = new List<string>();
            if (prefs == null) return result;
            foreach (string key in PinKeys)
            {
                string value = prefs.Get(PrefKeyFor(key));
                if (!string.IsNullOrEmpty(value)) result.Add(key + " = " + value);
            }
            return result;
        }
    }
}

