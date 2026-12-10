using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 推荐预设数据库。
    ///
    /// 每一档预设都覆盖「除按键设置以外的所有设置」：启动器选项表里的全部键、启动器自己的偏好键、
    /// 自定义 LARP_* 变量、启动前写回 settings.ini 的固定项，以及当前内核自己暴露出来的选项。
    /// 一档预设 = 一份完整的目标状态：没在表里写出来的键一律回到「不设置」，
    /// 所以点一次就是一次性全部设好，不会留下上一档的残留。
    ///
    /// 取值来源：各内核官方文档与发布说明、社区（3DM / Reddit / GitHub issue）里被反复验证过的组合，
    /// 以及本机实测。每一项的说明写在 PresetNotes 里，预览时会显示出来。
    /// </summary>
    internal sealed class TunePreset
    {
        public string Id = string.Empty;
        public string Title = string.Empty;
        public string Summary = string.Empty;
        public string Expected = string.Empty;

        /// <summary>规范键 → 目标值。空字符串 = 不设置。</summary>
        public Dictionary<string, string> Items = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    internal static class TuneDatabase
    {
        // ------------------------------------------------------------------ 规范键空间

        /// <summary>启动器自己的偏好键（launcher-prefs.ini）。</summary>
        internal static readonly string[] PrefKeys =
        {
            UpscalePage.PrefEnvFrameRate, UpscalePage.PrefEnvAntiLag, UpscalePage.PrefEnvMfgUnlocker,
            UpscalePage.PrefEnvFgBackend, UpscalePage.PrefEnvControls, UpscalePage.PrefEnvPrompts,
            UpscalePage.PrefPadChannel, UpscalePage.PrefEnvMapMouse,
            UpscalePage.PrefOptXessFg, UpscalePage.PrefOptFgProxy, UpscalePage.PrefOptGameTaa,
            UpscalePage.PrefOptCompileThreads, UpscalePage.PrefOptFgHudless, UpscalePage.PrefOptWaveLanes,
            UpscalePage.PrefOptAudioReverb, UpscalePage.PrefEnvTilesAfterCopies, UpscalePage.PrefEnvCompilerGuard
        };

        /// <summary>自定义 LARP_* 变量（写进 custom_env）。</summary>
        internal static readonly string[] EnvKeys =
        {
            "LARP_VIEW_HEAP", "LARP_HOST_MAX_WAVE", "LARP_MNK", "LARP_BORDERLESS",
            "LARP_FSR_VERSION", "LARP_FSR_FG_VERSION", "LARP_BVH_FENCES", "LARP_D3D12_DRED",
            "LARP_DLSS_PRESET", "LARP_MAP_MOUSE", "LARP_DS_LIGHTBAR", "LARP_DESCRIPTOR_STRIPES",
            "LARP_NO_TEARING", "LARP_PERF_OVERLAY", "LARP_CARD_TIMES", "LARP_TEXTURE_AT_CACHE",
            "LARP_COPY_MEMO", "LARP_QUAD_VARIANT_WAIT", "LARP_WAIT_SPIN_US", "LARP_HOST_NAME",
            "LARP_CORES", "LARP_KEPT_MIPS_MB", "LARP_NATIVE_SHADERS", "LARP_DSTORAGE_FILE_READS"
        };

        /// <summary>启动前写回 settings.ini 的固定项。</summary>
        internal static readonly string[] PinKeys = UpscalePins.PinKeys;

        /// <summary>跨内核的语义键：同一个意思在不同内核里名字不一样，这里统一成一套。</summary>
        private sealed class Semantic
        {
            public string Name;
            public string Label;
            public string[] Match;

            public Semantic(string name, string label, params string[] match)
            {
                Name = name; Label = label; Match = match;
            }
        }

        private static readonly Semantic[] Semantics =
        {
            new Semantic("frame_rate",      "帧率上限",     "LARP_FRAME_RATE", "JAXE_FRAME_RATE", "DOOMSDAY_FRAME_RATE", "frame_rate"),
            new Semantic("console",         "主机档位",     "console_model", "console"),
            new Semantic("resolution",      "输出分辨率",   "LARP_RESOLUTION", "JAXE_RESOLUTION", "DOOMSDAY_RESOLUTION", "resolution"),
            new Semantic("upscaler",        "超分器",       "JAXE_UPSCALER", "LARP_UPSCALER", "DOOMSDAY_UPSCALER"),
            new Semantic("upscaler_scale",  "超分比例",     "JAXE_UPSCALER_SCALE", "LARP_UPSCALER_SCALE", "DOOMSDAY_UPSCALER_SCALE"),
            new Semantic("frame_generation","补帧倍数",     "JAXE_FRAME_GENERATION", "LARP_FRAME_GENERATION", "DOOMSDAY_FRAME_GENERATION"),
            new Semantic("frame_generator", "补帧后端",     "JAXE_FRAME_GENERATOR", "LARP_FRAME_GENERATOR"),
            new Semantic("sharpening",      "超分锐化",     "LARP_SHARPENING", "DOOMSDAY_SHARPENING", "sharpening"),
            new Semantic("texture_detail",  "纹理细节",     "LARP_TEXTURE_DETAIL", "DOOMSDAY_TEXTURE_DETAIL", "texture_detail"),
            new Semantic("prompts",         "按键提示图标", "JAXE_PROMPTS", "BOGDY_PROMPTS", "LARP_PROMPTS"),
            new Semantic("preload_threads", "着色器预载线程","LARP_PRELOAD_THREADS", "JAXE_PRELOAD_THREADS", "BOGDY_PRELOAD_THREADS", "preload_threads"),
            new Semantic("stream_budget",   "流式资源预算", "VICTORY_STREAM_BUDGET_MB", "stream_budget", "LARP_STREAM_BUDGET"),
            new Semantic("card_budget",     "显存预留",     "card_budget", "LARP_CARD_BUDGET"),
            new Semantic("skip_bink",       "跳过开场动画", "VICTORY_SKIP_BINK", "skip_bink", "LARP_SKIP_BINK"),
            new Semantic("lod_scale",       "LOD 缩放",     "VICTORY_LOD_SCALE"),
            new Semantic("dof",             "景深",         "JAXE_DOF"),
            new Semantic("vignette",        "暗角",         "JAXE_VIGNETTE"),
            new Semantic("antilag2",        "Anti-Lag 2",   "JAXE_ANTILAG2", "LARP_ANTILAG2"),
            new Semantic("reflex",          "Reflex",       "JAXE_REFLEX", "LARP_REFLEX", "DOOMSDAY_REFLEX"),
            new Semantic("display_mode",    "显示模式",     "JAXE_DISPLAY_MODE", "LARP_DISPLAY_MODE"),
            new Semantic("hw_rt",           "硬件光追",     "VICTORY_HW_RT"),
            new Semantic("rt_preset",       "光追预设",     "VICTORY_RT_PRESET"),
            new Semantic("wait_spin_us",    "等待自旋",     "BOGDY_WAIT_SPIN_US", "LARP_WAIT_SPIN_US"),
            new Semantic("host_max_wave",   "着色器波宽",   "BOGDY_HOST_MAX_WAVE", "LARP_HOST_MAX_WAVE"),
            new Semantic("mfg_unlock",      "多帧生成解锁", "LARP_DLSSG_UNLOCK", "dlss_mfg_unlock", "mfg_unlocker"),
            new Semantic("pipeline_preload","启动时预建管线","LARP_PIPELINE_PRELOAD", "pipeline_preload"),
            new Semantic("perf_log",        "性能计时日志", "LARP_LOG_DEBUG", "perf_log"),
            new Semantic("card_times",      "显卡分项计时", "LARP_CARD_TIMES"),
            new Semantic("ds_triggers",     "自适应扳机",   "LARP_DS_TRIGGERS"),
            new Semantic("owned",           "已拥有的资料片","LARP_OWNED", "DOOMSDAY_OWNED", "owned"),
            new Semantic("dsp_passthrough", "音频直通",     "LARP_DSP_PASSTHROUGH", "dsp_passthrough"),
            new Semantic("driving_camera",  "驾驶镜头自动回中","LARP_VEHICLE_AUTO_CENTER", "driving_camera"),
            new Semantic("audio_reverb",    "音频混响",     "audio_reverb"),
            new Semantic("game_taa",        "游戏自带抗锯齿","game_taa"),
            new Semantic("fg_proxy",        "FSR 补帧配速", "fg_proxy"),
            new Semantic("xess_fg",         "XeSS 补帧",    "xess_fg"),
            new Semantic("compile_threads", "着色器编译线程","compile_threads"),
            new Semantic("no_live_quads",   "Intel Arc 崩溃规避","no_live_quads"),
            new Semantic("fg_backend",      "补帧后端（N 卡）","fg_backend"),
            new Semantic("cvv",             "CVV",          "cvv"),
            new Semantic("nvidia_shadow",   "N 卡阴影替换", "nvidia_shadow_replace"),
            new Semantic("nvidia_mode",     "按 N 卡方式运行","VICTORY_NVIDIA"),
            new Semantic("fsr_version",     "FSR 版本",     "VICTORY_FSR_VERSION"),
            new Semantic("framegen_version","补帧版本",     "VICTORY_FRAMEGEN_VERSION"),
            new Semantic("fsr_framegen",    "FSR 补帧",     "VICTORY_FSR_FRAMEGEN"),
            new Semantic("dlss",            "DLSS 超分",    "VICTORY_DLSS"),
            new Semantic("dlss_framegen",   "DLSS 补帧",    "VICTORY_DLSS_FRAMEGEN"),
            new Semantic("borderless",      "无边框",       "VICTORY_BORDERLESS"),
            new Semantic("frame_interval",  "帧间隔",       "VICTORY_FRAME_INTERVAL_MS"),
            new Semantic("title_quality",   "标题画面画质", "VICTORY_TITLE_QUALITY"),
            new Semantic("precompile",      "启动前预编译", "precompile"),
            new Semantic("capture",         "截图目录",     "DOOMSDAY_CAPTURE"),
            new Semantic("capture_world",   "连世界帧一起截","DOOMSDAY_CAPTURE_WORLD"),
            new Semantic("mnk_bindings",    "键鼠绑定文件", "DOOMSDAY_MNK_BINDINGS"),
            new Semantic("discord",         "Discord 状态", "VICTORY_DISCORD_PRESENCE"),
            new Semantic("dualsense",       "DualSense",    "VICTORY_DUALSENSE"),
            new Semantic("dualshock",       "DualShock",    "VICTORY_DUALSHOCK")
        };

        // ------------------------------------------------------------------ 预设表

        private static List<TunePreset> _all;

        public static List<TunePreset> All
        {
            get
            {
                if (_all == null) _all = Build();
                return _all;
            }
        }

        public static TunePreset Find(string id)
        {
            foreach (TunePreset p in All)
                if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        /// <summary>按硬件分档推荐：低档走保帧，中档走强力提速，高档走无感提速。</summary>
        public static TunePreset Recommend(HardwareInfo hw)
        {
            if (hw == null) return Find("official");
            if (hw.SoftwareGpu || hw.Tier == "低") return Find("lowspec");
            if (hw.Tier == "中") return Find("strong");
            return Find("invisible");
        }

        private static List<TunePreset> Build()
        {
            var list = new List<TunePreset>();

            // ================================================================== 官方默认
            var official = new TunePreset
            {
                Id = "official",
                Title = "官方默认（偏官方）",
                Summary = "全部回到官方默认值，只保留几个不影响画面的基础项。",
                Expected = "画面与官方一致，帧数与官方一致。保证什么都不动也能进游戏。"
            };
            Set(official, "c:console", "series-x");
            Set(official, "s:console", "series-x");
            Set(official, "c:skip_intro", "1");
            Set(official, "c:language", "zh-CN");
            Set(official, "c:controls", "auto");
            Set(official, "c:prompts", "auto");
            Set(official, "c:ds_triggers", "1");
            Set(official, "c:frame_rate", "");
            list.Add(official);

            // ================================================================== 无感提速
            var invisible = new TunePreset
            {
                Id = "invisible",
                Title = "无感提速（画面几乎看不出变化）",
                Summary = "只动 CPU 侧与内存侧的优化：批处理、命令列表复用、堆表缓存、管线保留。" +
                          "不碰分辨率、超分、纹理细节和补帧。",
                Expected = "画面基本看不出差别；CPU 吃紧的机器上帧数提升很大，着色器编译卡顿明显减少。"
            };
            // ---- 引擎与内存：全是官方自己都默认开的快路径
            Set(invisible, "c:console", "series-x");
            Set(invisible, "s:console", "series-x");
            Set(invisible, "c:skip_intro", "1");
            Set(invisible, "c:language", "zh-CN");
            Set(invisible, "c:controls", "auto");
            Set(invisible, "c:prompts", "auto");
            Set(invisible, "c:ds_triggers", "1");
            Set(invisible, "c:preload_threads", "max");
            Set(invisible, "c:keep_drawn_pipelines", "1");
            Set(invisible, "c:keep_graphics_pipelines", "1");
            Set(invisible, "c:texture_at_cache", "1");
            Set(invisible, "c:fast_heap_tables", "1");
            Set(invisible, "c:opt_copy_batch", "1");
            Set(invisible, "c:opt_view_mirror", "1");
            Set(invisible, "c:opt_list_reuse", "1");
            Set(invisible, "c:opt_release_held", "1");
            Set(invisible, "c:byte_views", "1");
            Set(invisible, "c:memory_orphans", "1");
            Set(invisible, "c:skip_bink", "1");
            Set(invisible, "p:env_perf_copy_batch", "1");
            Set(invisible, "p:env_perf_list_reuse", "1");
            Set(invisible, "p:env_perf_release_held", "1");
            Set(invisible, "p:env_perf_view_mirror", "1");
            Set(invisible, "p:env_perf_fast_heap", "1");
            Set(invisible, "p:env_perf_alias_share", "1");
            Set(invisible, "p:env_perf_ownerless", "1");
            Set(invisible, "p:env_perf_even_pacing", "1");
            Set(invisible, "p:env_perf_byte_views", "1");
            Set(invisible, "p:env_perf_skip_intro", "1");
            Set(invisible, "p:env_compiler_guard", "1");
            Set(invisible, "p:env_tiles_after_copies", "1");
            Set(invisible, "e:LARP_TEXTURE_AT_CACHE", "1");
            Set(invisible, "e:LARP_COPY_MEMO", "1");
            Set(invisible, "s:preload_threads", "@max");
            Set(invisible, "s:skip_bink", "1");
            list.Add(invisible);

            // ================================================================== 强力提速
            var strong = new TunePreset
            {
                Id = "strong",
                Title = "强力提速（画面下降稍多）",
                Summary = "在「无感提速」的基础上再开超分（0.667 倍渲染）、关掉游戏自带抗锯齿、" +
                          "纹理降一档、收紧流送预算。",
                Expected = "帧数提升特别大；画面会比官方略糊、远处纹理细节少一档。"
            };
            foreach (KeyValuePair<string, string> kv in invisible.Items) strong.Items[kv.Key] = kv.Value;
            Set(strong, "c:upscaler", "fsr");
            Set(strong, "c:upscaler_scale", "0.667");
            Set(strong, "c:sharpening", "0.3");
            Set(strong, "c:texture_detail", "1 level down");
            Set(strong, "c:keep_game_taa", "0");
            Set(strong, "c:pipeline_hold_priority", "below");
            Set(strong, "c:frame_generation", "");
            Set(strong, "p:amd_game_taa", "auto");
            Set(strong, "pin:taa", "0");
            Set(strong, "pin:vrs_enabled", "on");
            Set(strong, "s:upscaler", "fsr");
            Set(strong, "s:upscaler_scale", "0.667");
            Set(strong, "s:sharpening", "0.3");
            Set(strong, "s:texture_detail", "1 level down");
            Set(strong, "s:stream_budget", "3000");
            Set(strong, "s:lod_scale", "@min");
            Set(strong, "s:game_taa", "auto");
            // 其它内核上同等含义的「少画一点」：硬件光追关掉、标题画面降档、不开补帧。
            Set(strong, "s:hw_rt", "");
            Set(strong, "s:rt_preset", "@min");
            Set(strong, "s:title_quality", "@min");
            Set(strong, "s:frame_generation", "");
            Set(strong, "s:framegen_version", "");
            Set(strong, "s:fsr_framegen", "");
            Set(strong, "s:dlss", "");
            Set(strong, "s:dlss_framegen", "");
            list.Add(strong);

            // ================================================================== 低配保帧
            var lowspec = new TunePreset
            {
                Id = "lowspec",
                Title = "低配保帧（显存 / 显卡吃紧）",
                Summary = "在「强力提速」的基础上再降渲染分辨率、纹理降两档、按 Series S 跑、帧率上限压到 40。",
                Expected = "帧数最稳；画面明显变糊、远处纹理更少。"
            };
            foreach (KeyValuePair<string, string> kv in strong.Items) lowspec.Items[kv.Key] = kv.Value;
            Set(lowspec, "c:console", "series-s");
            Set(lowspec, "s:console", "series-s");
            Set(lowspec, "c:resolution", "1280x720");
            Set(lowspec, "c:upscaler_scale", "0.5");
            Set(lowspec, "c:texture_detail", "2 levels down");
            Set(lowspec, "c:frame_rate", "40");
            Set(lowspec, "c:stream_budget", "2000");
            Set(lowspec, "s:resolution", "1280x720");
            Set(lowspec, "s:upscaler_scale", "0.5");
            Set(lowspec, "s:texture_detail", "2 levels down");
            Set(lowspec, "s:stream_budget", "2000");
            Set(lowspec, "s:frame_rate", "40");
            list.Add(lowspec);

            return list;
        }

        /// <summary>
        /// 「官方默认」再叠一层按硬件的小调整：显存不足 8 GB 按 Series S 跑并降一档纹理，
        /// 线程数够多就把着色器预载线程开到 max。
        /// </summary>
        public static TunePreset OfficialFor(HardwareInfo hw)
        {
            TunePreset basePreset = Find("official");
            var p = new TunePreset
            {
                Id = basePreset.Id,
                Title = basePreset.Title,
                Summary = basePreset.Summary,
                Expected = basePreset.Expected,
                Items = new Dictionary<string, string>(basePreset.Items, StringComparer.OrdinalIgnoreCase)
            };
            if (hw == null) return p;

            if (hw.VramGb > 0 && hw.VramGb < 8)
            {
                Set(p, "c:console", "series-s");
                Set(p, "s:console", "series-s");
                Set(p, "c:texture_detail", "1 level down");
            }
            if (hw.Cores >= 12) Set(p, "c:preload_threads", "max");
            if (hw.RamGb > 0 && hw.RamGb < 16) Set(p, "c:host_ram_floor_mb", "2048");
            return p;
        }

        private static void Set(TunePreset p, string key, string value)
        {
            p.Items[key] = value ?? string.Empty;
        }

        // ------------------------------------------------------------------ 解析与读写

        private sealed class Resolved
        {
            public string Key;        // 规范键
            public string Label;
            public string Current;
            public string Target;
            public Action<string> Write;
            public bool Skipped;
            public string SkipReason;
        }

        /// <summary>
        /// 这个内核走不走启动器那套 Catalog 选项 + LARP_* 启动变量。
        /// 内置的 larp 走；EnvPrefix 就是 LARP_ 的 LARP 系分支（larp-nvidia / larp-amd-fork /
        /// larp-amd-mousse / nerr）也走 —— CoreManager.ApplyToPlan 对它们是 keepLarp，
        /// 四个设置页上那套开关对它们同样生效，所以推荐预设必须把它们算进来。
        /// 真正不认这套的是 doomsday / jaxe / revictory / victory-bogdy。
        /// </summary>
        private static bool UsesCatalog(string coreId)
        {
            if (string.Equals(coreId, "larp", StringComparison.OrdinalIgnoreCase)) return true;
            CoreDef def = CoreRegistry.Find(coreId);
            return def != null && string.Equals(def.EnvPrefix, "LARP_", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>这个内核是不是自己处理多帧生成解锁（启动器那套 XeSS 外挂注入对它要让位）。</summary>
        private static bool MfgHandledByCore(InstalledCore core)
        {
            if (core == null || string.IsNullOrEmpty(core.Root)) return false;
            return NerrV5.IsV5(core.Root) || LarpMousse130.Is130(core.Root);
        }

        /// <summary>一档预设里有多少项因为「这个内核不认」而被整段跳过（给预览开头那句话用）。</summary>
        public static int LarpOnlyCount(TunePreset preset)
        {
            if (preset == null) return 0;
            int n = 0;
            foreach (string key in preset.Items.Keys)
                if (key.StartsWith("c:", StringComparison.Ordinal) ||
                    key.StartsWith("p:", StringComparison.Ordinal) ||
                    key.StartsWith("e:", StringComparison.Ordinal)) n++;
            return n;
        }

        /// <summary>把一档预设解析成「当前值 → 目标值」的具体条目（只对当前选中的内核生效）。</summary>
        private static List<Resolved> Resolve(TunePreset preset, AppPaths paths, LauncherSettings settings,
                                              LauncherPrefs prefs, string coreId)
        {
            var result = new List<Resolved>();
            if (preset == null || paths == null || settings == null || prefs == null) return result;

            bool larp = UsesCatalog(coreId);

            CoreDef def = CoreRegistry.Find(coreId);
            InstalledCore core = null;
            try
            {
                var mgr = new CoreManager(paths);
                core = mgr.Find(coreId);
            }
            catch (Exception) { }

            // ---- 启动器选项表（只有 LARP 系内核认）
            if (larp)
            {
                foreach (OptionDef option in Catalog.All)
                {
                    // custom_env 整份由下面的「自定义 LARP_* 变量」那一段重写，这里不能再动，
                    // 否则预览会多出一条互相打架的「整份清空」，套用时还可能把刚写进去的值抹掉。
                    if (string.Equals(option.Key, "custom_env", StringComparison.OrdinalIgnoreCase)) continue;

                    string key = "c:" + option.Key;
                    string target = preset.Items.TryGetValue(key, out string v) ? v : string.Empty;
                    string effective = string.IsNullOrEmpty(target) ? (option.Default ?? string.Empty) : target;
                    result.Add(new Resolved
                    {
                        Key = key,
                        Label = option.Label,
                        Current = settings.Get(option.Key) ?? string.Empty,
                        Target = effective,
                        Write = value =>
                        {
                            if (string.IsNullOrEmpty(target)) settings.Clear(option.Key);
                            else settings.Set(option.Key, target);
                        }
                    });
                }
            }

            // ---- 启动器偏好键（全是 LARP_* 变量或 core\larp-amd\options.ini）
            if (larp)
            {
                foreach (string pref in PrefKeys)
                {
                    string key = "p:" + pref;
                    string target = preset.Items.TryGetValue(key, out string v) ? v : string.Empty;

                    // 这个内核自带多帧生成解锁：预设里要开 XeSS 外挂也不能开，如实标成跳过。
                    if (!string.IsNullOrEmpty(target) &&
                        string.Equals(pref, UpscalePage.PrefEnvMfgUnlocker, StringComparison.Ordinal) &&
                        MfgHandledByCore(core))
                    {
                        result.Add(new Resolved
                        {
                            Key = key,
                            Label = PrefLabel(pref),
                            Current = prefs.Get(pref) ?? string.Empty,
                            Target = prefs.Get(pref) ?? string.Empty,
                            Skipped = true,
                            SkipReason = "这个内核自带多帧生成解锁，启动器不注入 XeSS 外挂"
                        });
                        continue;
                    }

                    result.Add(new Resolved
                    {
                        Key = key,
                        Label = PrefLabel(pref),
                        Current = prefs.Get(pref) ?? string.Empty,
                        Target = target,
                        Write = value => prefs.Set(pref, value ?? string.Empty)
                    });
                }
                foreach (string[] knob in UpscalePage.PerfKnobs)
                {
                    string pref = knob[0];
                    string key = "p:" + pref;
                    string target = preset.Items.TryGetValue(key, out string v) ? v : string.Empty;
                    result.Add(new Resolved
                    {
                        Key = key,
                        Label = knob[2],
                        Current = prefs.Get(pref) ?? string.Empty,
                        Target = target,
                        Write = value => prefs.Set(pref, value ?? string.Empty)
                    });
                }
                foreach (string[] knob in UpscalePage.PerfVersionKnobs)
                {
                    string pref = knob[0];
                    string key = "p:" + pref;
                    string target = preset.Items.TryGetValue(key, out string v) ? v : string.Empty;
                    result.Add(new Resolved
                    {
                        Key = key,
                        Label = knob[2],
                        Current = prefs.Get(pref) ?? string.Empty,
                        Target = target,
                        Write = value => prefs.Set(pref, value ?? string.Empty)
                    });
                }
            }

            // ---- settings.ini 固定项（游戏自己的设置，所有内核共用）
            foreach (string iniKey in PinKeys)
            {
                string pref = UpscalePins.PrefKeyFor(iniKey);
                string key = "pin:" + iniKey;
                string target = preset.Items.TryGetValue(key, out string v) ? v : string.Empty;
                result.Add(new Resolved
                {
                    Key = key,
                    Label = "settings.ini " + iniKey,
                    Current = prefs.Get(pref) ?? string.Empty,
                    Target = target,
                    Write = value => prefs.Set(pref, value ?? string.Empty)
                });
            }

            // ---- 自定义 LARP_* 变量（整份 custom_env 重写）
            if (larp)
            {
                var env = new CustomEnv();
                env.Load(settings.Get("custom_env"));
                foreach (string name in EnvKeys)
                {
                    string key = "e:" + name;
                    string target = preset.Items.TryGetValue(key, out string v) ? v : string.Empty;
                    string envName = name;
                    result.Add(new Resolved
                    {
                        Key = key,
                        Label = "环境变量 " + name,
                        Current = env.Get(envName) ?? string.Empty,
                        Target = target,
                        Write = value =>
                        {
                            var e = new CustomEnv();
                            e.Load(settings.Get("custom_env"));
                            e.Set(envName, value ?? string.Empty);
                            CustomEnvStore.Save(paths, settings, e.Serialize());
                        }
                    });
                }

                // 表外的自定义变量：一档预设是一份完整的目标状态，所以不在表里的也一并清掉。
                var others = new List<string>();
                foreach (string name in env.Keys)
                    if (Array.IndexOf(EnvKeys, name) < 0) others.Add(name);
                if (others.Count > 0)
                {
                    var names = others.ToArray();
                    result.Add(new Resolved
                    {
                        Key = "e:__other__",
                        Label = "其它自定义变量",
                        Current = string.Join("、", names),
                        Target = string.Empty,
                        Write = value =>
                        {
                            var e = new CustomEnv();
                            e.Load(settings.Get("custom_env"));
                            foreach (string n in names) e.Set(n, string.Empty);
                            CustomEnvStore.Save(paths, settings, e.Serialize());
                        }
                    });
                }
            }
            // 内核自己的选项只有走「内核接管启动」那条路才生效：CoreManager.ApplyToPlan 对 larp 直接 return，
            // 对 CanDirectLaunch == false 的内核也不碰。larp 的同类设置由上面的 Catalog 那一段负责。
            if (def != null && !string.Equals(coreId, "larp", StringComparison.OrdinalIgnoreCase) && def.CanDirectLaunch)
            {
                foreach (Semantic sem in Semantics)
                {
                    string key = "s:" + sem.Name;
                    string target = preset.Items.TryGetValue(key, out string v) ? v : string.Empty;

                    CoreOption option = null;
                    foreach (CoreOption o in def.Options)
                    {
                        string name = o.IsEnv ? o.EnvKey : o.Key;
                        if (string.IsNullOrEmpty(name)) continue;
                        foreach (string m in sem.Match)
                        {
                            if (string.Equals(name, m, StringComparison.OrdinalIgnoreCase)) { option = o; break; }
                        }
                        if (option != null) break;
                    }
                    if (option == null) continue;

                    CoreOption captured = option;
                    string prefKey = "core_" + def.Id + "_" + (captured.IsEnv ? captured.EnvKey : captured.Key);
                    string current = captured.IsEnv
                        ? (prefs.Get(prefKey) ?? string.Empty)
                        : ReadCoreIni(paths, prefs, core, def, captured.Key);

                    string resolvedTarget = ResolveValue(captured, target, out string skip);
                    var item = new Resolved
                    {
                        Key = key,
                        Label = def.Title + " · " + captured.Label,
                        Current = current ?? string.Empty,
                        Target = resolvedTarget ?? string.Empty,
                        Write = value =>
                        {
                            if (captured.IsEnv) prefs.Set(prefKey, value ?? string.Empty);
                            else WriteCoreIni(paths, prefs, core, def, captured.Key, value ?? string.Empty);
                        }
                    };
                    if (skip != null) { item.Skipped = true; item.SkipReason = skip; item.Target = item.Current; }
                    result.Add(item);
                }
            }

            return result;
        }

        /// <summary>
        /// 有些内核的超分比例写的是档位名而不是数字（doomsday 的 quality / balanced / performance / ultra performance）。
        /// 预设里统一用数字，这里按主程序自己给出的比例把档位名换算回去，取最接近的一档。
        /// </summary>
        private static readonly Dictionary<string, double> NamedScales =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
            {
                { "quality", 0.667 },
                { "balanced", 0.58 },
                { "performance", 0.5 },
                { "ultra performance", 0.333 }
            };

        /// <summary>把预设里的取值（可能是 @max / @min 这种选择器）落成这个内核真的有的值。</summary>
        private static string ResolveValue(CoreOption option, string target, out string skip)        {
            skip = null;
            if (string.IsNullOrEmpty(target)) return string.Empty;
            if (option.Values == null || option.Values.Length == 0) return target;

            // 第一项通常是「不设置」的空串，不能当成取值，否则 @min 会选到「什么都不设」。
            var candidates = new List<string>();
            foreach (string v in option.Values) if (!string.IsNullOrEmpty(v)) candidates.Add(v);
            if (candidates.Count == 0) return string.Empty;

            if (target == "@max")
            {
                // 先找 max 再找 high：值表里常常 high 排在 max 前面，一次循环会选错。
                foreach (string v in candidates)
                    if (string.Equals(v, "max", StringComparison.OrdinalIgnoreCase)) return v;
                foreach (string v in candidates)
                    if (string.Equals(v, "high", StringComparison.OrdinalIgnoreCase)) return v;
                return candidates[candidates.Count - 1];
            }
            if (target == "@min")
            {
                foreach (string v in candidates)
                    if (string.Equals(v, "min", StringComparison.OrdinalIgnoreCase)) return v;
                foreach (string v in candidates)
                    if (string.Equals(v, "low", StringComparison.OrdinalIgnoreCase)) return v;
                return candidates[0];
            }

            foreach (string v in candidates)
                if (string.Equals(v, target, StringComparison.OrdinalIgnoreCase)) return v;

            // 数值项：没有完全一样的值就取最接近的（0.667 → 0.6667）。
            double want;
            if (double.TryParse(target, NumberStyles.Float, CultureInfo.InvariantCulture, out want))
            {
                string best = null;
                double bestGap = double.MaxValue;
                foreach (string v in candidates)
                {
                    double got;
                    if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out got) &&
                        !NamedScales.TryGetValue(v, out got)) continue;
                    double gap = Math.Abs(got - want);
                    if (gap < bestGap) { bestGap = gap; best = v; }
                }
                if (best != null) return best;
            }

            skip = "这个内核的「" + option.Label + "」没有 " + target + " 这个值，已跳过";
            return null;
        }

        /// <summary>
        /// 读内核自己的配置文件里的一项。路径跟四个设置页、内核选项页走同一个入口：
        /// 收编之后读的是共用目录里那一份。
        /// </summary>
        private static string ReadCoreIni(AppPaths paths, LauncherPrefs prefs, InstalledCore core, CoreDef def, string key)
        {
            try
            {
                string path = CoreSettings.OptionsPath(paths, prefs, core, def);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return string.Empty;
                return IniFile.Load(path).Get(null, key, string.Empty);
            }
            catch (Exception) { return string.Empty; }
        }

        /// <summary>
        /// 写内核自己的配置文件里的一项。必须原地覆盖（SaveInPlace）：
        /// 收编后的文件在共用目录和内核目录里是同一个文件，「写临时文件再改名」会把硬链接断掉。
        /// </summary>
        private static void WriteCoreIni(AppPaths paths, LauncherPrefs prefs, InstalledCore core, CoreDef def,
                                         string key, string value)
        {
            string path = CoreSettings.OptionsPath(paths, prefs, core, def);
            if (string.IsNullOrEmpty(path)) return;
            IniFile ini = IniFile.Load(path);
            ini.Set(null, key, value ?? string.Empty);
            ini.SaveInPlace();
        }

        private static string PrefLabel(string pref)
        {
            foreach (string[] knob in UpscalePage.PerfKnobs)
                if (knob[0] == pref) return knob[2];
            foreach (string[] knob in UpscalePage.PerfVersionKnobs)
                if (knob[0] == pref) return knob[2];

            switch (pref)
            {
                case UpscalePage.PrefEnvFrameRate: return "帧率上限（启动器）";
                case UpscalePage.PrefEnvAntiLag: return "AMD Anti-Lag 2";
                case UpscalePage.PrefEnvMfgUnlocker: return "XeSS 补帧外挂";
                case UpscalePage.PrefEnvFgBackend: return "补帧后端";
                case UpscalePage.PrefEnvControls: return "兼容层输入设备";
                case UpscalePage.PrefEnvPrompts: return "游戏内按钮图标";
                case UpscalePage.PrefPadChannel: return "手柄通道";
                case UpscalePage.PrefEnvMapMouse: return "地图鼠标钩子";
                case UpscalePage.PrefOptXessFg: return "options.ini xess_fg";
                case UpscalePage.PrefOptFgProxy: return "options.ini fg_proxy";
                case UpscalePage.PrefOptGameTaa: return "options.ini game_taa";
                case UpscalePage.PrefOptCompileThreads: return "options.ini compile_threads";
                case UpscalePage.PrefOptFgHudless: return "options.ini fg_hudless";
                case UpscalePage.PrefOptWaveLanes: return "options.ini wave_lanes";
                case UpscalePage.PrefOptAudioReverb: return "options.ini audio_reverb";
                case UpscalePage.PrefEnvTilesAfterCopies: return "tile 映射等拷贝完成";
                case UpscalePage.PrefEnvCompilerGuard: return "着色器编译器崩溃保护";
                default: return pref;
            }
        }

        // ------------------------------------------------------------------ 对外：预览 / 套用

        /// <summary>选中的内核不走内置 larp 那套变量时的一句提醒（走就返回 null）。</summary>
        public static string ScopeNote(string coreId)
        {
            if (UsesCatalog(coreId)) return null;
            CoreDef def = CoreRegistry.Find(coreId);
            string title = def != null ? def.Title : coreId;
            return "「" + title + "」不走内置 larp 那套启动变量：启动器选项表、启动器偏好和自定义 LARP_* 变量对它全部无效，" +
                   "这一档里这部分已整段跳过，只改它自己的内核选项和游戏设置。";
        }

        /// <summary>这一档会改动哪些项（只列真的不一样的）。</summary>
        public static List<string> Preview(TunePreset preset, MainWindow win, string coreId)
        {
            return Preview(preset, win.Paths, win.Settings, win.Prefs, coreId);
        }

        public static List<string> Preview(TunePreset preset, AppPaths paths, LauncherSettings settings,
                                           LauncherPrefs prefs, string coreId)
        {
            var lines = new List<string>();
            foreach (Resolved r in Resolve(preset, paths, settings, prefs, coreId))
            {
                if (r.Skipped) { lines.Add("· " + r.Label + "：" + r.SkipReason); continue; }
                if (string.Equals(r.Current ?? string.Empty, r.Target ?? string.Empty, StringComparison.Ordinal)) continue;
                lines.Add("· " + r.Label + "：" + Show(r.Current) + " → " + Show(r.Target));
            }
            return lines;
        }

        private static string Show(string value)
        {
            return string.IsNullOrEmpty(value) ? "（不设置）" : value;
        }

        /// <summary>套用一档预设。返回真正改动的项数。</summary>
        public static int Apply(TunePreset preset, MainWindow win, string coreId, out List<string> skipped)
        {
            int changed = Apply(preset, win.Paths, win.Settings, win.Prefs, coreId, out skipped);
            try { win.SaveSettings(); } catch (Exception) { }
            return changed;
        }

        public static int Apply(TunePreset preset, AppPaths paths, LauncherSettings settings,
                                LauncherPrefs prefs, string coreId, out List<string> skipped)
        {
            skipped = new List<string>();
            int changed = 0;
            foreach (Resolved r in Resolve(preset, paths, settings, prefs, coreId))
            {
                if (r.Skipped) { skipped.Add(r.Label + "：" + r.SkipReason); continue; }
                if (string.Equals(r.Current ?? string.Empty, r.Target ?? string.Empty, StringComparison.Ordinal)) continue;
                try { r.Write(r.Target); changed++; }
                catch (Exception ex) { skipped.Add(r.Label + "：" + ex.Message); }
            }
            try { settings.Save(paths.LauncherIni); } catch (Exception) { }
            try { prefs.Save(); } catch (Exception) { }
            return changed;
        }
    }
}

