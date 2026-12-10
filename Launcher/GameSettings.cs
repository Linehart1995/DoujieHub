using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>One option of the in-game F10 menu, as documented by the layer's own settings.ini.</summary>
    internal sealed class GameOption
    {
        public string Section = string.Empty;
        public string Key = string.Empty;
        public string Value = string.Empty;
        public string EnglishTitle = string.Empty;
        public string EnglishAbout = string.Empty;
        public readonly List<string> Values = new List<string>();
        public string Env = string.Empty;
        public string Timing = string.Empty;
        public bool Untested;

        public string Group = "其他";
        public string Label = string.Empty;
        public string About = string.Empty;

        /// <summary>
        /// 归到启动器的哪一页：gfx = 画质与性能，menu = 游戏内菜单，input = 按键设置，launch = 启动参数。
        /// </summary>
        public string Page = CoreOption.CatGfx;

        public bool IsDefault => string.Equals(Value, "default", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads the layer's settings.ini (the file the in-game F10 menu writes) so the launcher can show
    /// and change exactly the same options, with hand-written Chinese labels instead of the English
    /// comments the layer ships.
    ///
    /// 同一个读取器也用来读各内核自己的配置文件（options.ini / default-settings.ini / bindings.ini），
    /// 靠第二个参数告诉它「注释里哪个前缀的环境变量会盖掉这一项」。
    /// </summary>
    internal static class GameSettings
    {
        private static Regex EnvRegex(string prefix)
        {
            if (string.IsNullOrEmpty(prefix)) return new Regex(@"\b[A-Z][A-Z0-9_]{4,}\b", RegexOptions.Compiled);
            return new Regex(prefix + @"[A-Z0-9_]+", RegexOptions.Compiled);
        }

        public static List<GameOption> Load(string path)
        {
            return Load(path, "LARP_");
        }

        public static List<GameOption> Load(string path, string envPrefix)
        {
            var result = new List<GameOption>();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return result;

            Regex envPattern = EnvRegex(envPrefix);
            IniFile ini = IniFile.Load(path);
            foreach (IniEntry entry in ini.Entries())
            {
                var option = new GameOption
                {
                    Section = entry.Section,
                    Key = entry.Key,
                    Value = entry.Value,
                    Untested = string.Equals(entry.Section, "untested", StringComparison.OrdinalIgnoreCase)
                };
                ParseComments(entry.Comments, option, envPattern, envPrefix);
                ApplyLabels(option);
                result.Add(option);
            }
            return result;
        }

        private static void ParseComments(List<string> comments, GameOption option, Regex envPattern, string envPrefix)
        {
            if (comments.Count == 0) return;

            var about = new StringBuilder();
            for (int i = 0; i < comments.Count; i++)
            {
                string line = comments[i];
                if (line.StartsWith("Values:", StringComparison.OrdinalIgnoreCase))
                {
                    string values = line.Substring("Values:".Length).Trim();
                    string timing = string.Empty;
                    int cut = values.IndexOf(". Takes effect", StringComparison.OrdinalIgnoreCase);
                    if (cut >= 0)
                    {
                        timing = values.Substring(cut + 2).Trim();
                        values = values.Substring(0, cut);
                    }
                    else
                    {
                        int envAt = string.IsNullOrEmpty(envPrefix)
                            ? -1
                            : values.IndexOf(" " + envPrefix, StringComparison.Ordinal);
                        if (envAt > 0)
                        {
                            timing = values.Substring(envAt).Trim();
                            values = values.Substring(0, envAt);
                        }
                    }

                    foreach (string value in values.Split(','))
                    {
                        string trimmed = value.Trim().TrimEnd('.');
                        if (trimmed.Length > 0) option.Values.Add(trimmed);
                    }

                    if (timing.Length > 0)
                    {
                        Match env = envPattern.Match(timing);
                        if (env.Success) option.Env = env.Value;
                        option.Timing = timing;
                    }
                    continue;
                }

                if (about.Length > 0) about.Append(' ');
                about.Append(line);
            }

            string text = about.ToString();
            int dot = text.IndexOf(". ", StringComparison.Ordinal);
            if (dot > 0 && dot < 60)
            {
                option.EnglishTitle = text.Substring(0, dot);
                option.EnglishAbout = text.Substring(dot + 2);
            }
            else
            {
                option.EnglishTitle = text;
            }

            if (option.Env.Length == 0)
            {
                foreach (string comment in comments)
                {
                    Match env = envPattern.Match(comment);
                    if (env.Success) { option.Env = env.Value; break; }
                }
            }
        }

        private static void ApplyLabels(GameOption option)
        {
            string[] row;
            if (Labels.TryGetValue(option.Key, out row))
            {
                option.Group = row[0];
                option.Label = row[1];
                option.About = row[2];
            }
            else
            {
                option.Group = option.Untested ? "未测试（官方未核实效果）" : "其他";
                option.Label = option.EnglishTitle.Length > 0 ? option.EnglishTitle : option.Key;
                option.About = option.EnglishAbout;
            }

            // 有些内核的配置文件注释里没有「Values:」那一行（LARP 系的 options.ini 就是），
            // 候选值只能靠启动器自己知道；知道了就补上，没知道就留空，界面上给自由输入。
            string[] known;
            if (option.Values.Count == 0 && KnownValues.TryGetValue(option.Key, out known))
                option.Values.AddRange(known);

            option.Page = PageOf(option);
        }

        /// <summary>这一项归到启动器哪一页。</summary>
        private static string PageOf(GameOption o)
        {
            if (string.Equals(o.Section, "controls", StringComparison.OrdinalIgnoreCase)) return CoreOption.CatInput;

            string page;
            if (KeyPages.TryGetValue(o.Key, out page)) return page;

            switch (o.Group)
            {
                case "界面与语言": return CoreOption.CatMenu;
                case "按键": return CoreOption.CatInput;
            }

            string k = o.Key.ToUpperInvariant();
            if (k.Contains("PROMPT") || k.Contains("LANGUAGE") || k.Contains("MENU") || k.Contains("HUD") ||
                k.Contains("DISCORD") || k.Contains("DRIVING_CAMERA"))
                return CoreOption.CatMenu;
            if (k.Contains("BINDING") || k.StartsWith("PAD_") || k.Contains("MOUSE") || k.Contains("INVERT") ||
                k.Contains("SENSITIVITY") || k.Contains("AUTO_CENTER"))
                return CoreOption.CatInput;
            if (k.Contains("SKIP_INTRO") || k.Contains("PRECOMPILE") || k.Contains("PIPELINE_PRELOAD") ||
                k.Contains("PIPELINE_HOLD") || k.Contains("PIPELINE_WAIT") || k.Contains("COMPILE_THREADS") ||
                k.Contains("CPU_CORES") || k.Contains("BUDGET") || k.Contains("GPU_DEBUG") ||
                k.Contains("LEAVE_OUT") || k.Contains("NO_LIVE_QUADS") || k.Contains("DEFER_DISCARDS") ||
                k.Contains("HEAP_") || k.Contains("PERF_LOG") || k.Contains("OWNED") || k.Contains("DSP_") ||
                k.Contains("CACHE_DIR") || k.Contains("WAVE_LANES"))
                return CoreOption.CatLaunch;

            return CoreOption.CatGfx;
        }

        public static void Save(string path, string key, string value)
        {
            IniFile ini = IniFile.Load(path);
            ini.Set(null, key, value);
            ini.Save();
        }

        public static string TimingText(GameOption option)
        {
            if (string.IsNullOrEmpty(option.Timing)) return string.Empty;
            if (option.Timing.IndexOf("next start", StringComparison.OrdinalIgnoreCase) >= 0) return "下次启动生效";
            if (option.Timing.IndexOf("at once", StringComparison.OrdinalIgnoreCase) >= 0) return "立即生效";
            return string.Empty;
        }

        // key | group | 中文名 | 人话说明
        private static readonly Dictionary<string, string[]> Labels = ParseLabels(@"
language|界面与语言|菜单语言|游戏内菜单、性能面板和提示文字的语言，改完立即生效。
resolution|画面与输出|输出分辨率|游戏画面输出的尺寸（含窗口与后备缓冲）。只能在下次启动时生效。
frame_rate|画面与输出|帧率上限|游戏瞄准的每秒帧数，决定它请求的帧间隔。立即生效。
scaling_mode|画面与输出|渲染比例（游戏自带）|游戏自己渲染的尺寸占输出尺寸的比例；开启 DLSS/FSR 时由超分模式决定。立即生效。
gamma|画面与输出|画面伽马|画面的伽马值，游戏默认 15 对应 2.4。立即生效。
exposure|画面与输出|曝光 (EV)|成品画面的实时亮度偏移，-2.0 到 +2.0 EV，不用重启。
sync_interval|画面与输出|垂直同步间隔|每帧等待屏幕刷新的次数；只有帧率上限为 0 时才起作用。
desired_fps|画面与输出|期望帧率|游戏在上限之外保留的目标帧率；官方没找到读取它的地方。
taa|画面与输出|时间性抗锯齿|游戏自带的时间性抗锯齿：0 关闭，大于 0 开启（游戏默认 1）。
motion_blur|画面与输出|动态模糊|游戏自带的动态模糊开关。立即生效。
motion_blur_limit|画面与输出|动态模糊上限|动态模糊的最大长度（游戏默认 16）。
motion_blur_scale|画面与输出|动态模糊强度|动态模糊的长度倍数（游戏默认 1）。
first_person|画面与输出|第一人称视角|以角色视角观看，步行和驾驶都能用；游戏内按 F7 也能切。仅游戏版本 1.0.2.1。
hud_placement|画面与输出|HUD 位置|原生超宽屏下雷达的实验性位置：居中或贴屏幕边缘。
hud_scale|画面与输出|HUD 缩放|左下角雷达的实验性尺寸。
sharpen_intensity|画面与输出|锐化强度（高级）|高级设置里的第二锐化强度；官方没找到读取它的地方。
upscaler|超分与帧生成|超分器|用什么来放大画面：DLSS（NVIDIA）、FSR（AMD，支持 FSR 4 的卡用 FSR 4，否则 3.1）或 DittoSR；关闭则用游戏自带超分。
upscaler_mode|超分与帧生成|超分模式|开启超分时的渲染尺寸比例：原生 1、超高质量 0.77、质量 0.667、平衡 0.58、性能 0.5、超级性能 0.333。
upscaler_sharpening|超分与帧生成|超分锐化|超分后画面的锐化：FSR 用自带的，DLSS 用 NIS，游戏自带超分下不启用。
frame_generation|超分与帧生成|帧生成倍数|在游戏帧之间插入几帧（2x 到 6x；FSR 与 DittoSR 固定生成 1 帧）。需要先开启超分。
frame_generator|超分与帧生成|帧生成器|由谁生成中间帧：DLSS、FSR、MVFG（LARP 自带，任何显卡）或 DittoSR。
reflex|延迟|低延迟（Reflex）|驱动尽量推迟每帧的游戏逻辑以降低手柄延迟；增强模式还会锁定显卡高频。仅 NVIDIA。
antilag2|延迟|Anti-Lag 2|AMD 的低延迟技术，帧生成运行时自动关闭。仅 AMD 显卡。
texture_detail|显存与纹理|纹理细节|把流式纹理整体降 1 或 2 级，显存吃紧时用（看 F9 面板的 VRAM 行）。
nvapi_cvv|显存与纹理|NVAPI 显存直写 (CVV)|给无法使用 D3D12 GPU_UPLOAD 的 NVIDIA 显卡启用 CPU 可写显存，默认关闭，下次启动生效。
texture_quality|显存与纹理|纹理品质|纹理品质；官方没找到读取它的地方。
texture_streaming_quality|显存与纹理|纹理流式加载|纹理流式加载的品质。
max_tex_upgrades_per_frame|显存与纹理|每帧纹理升级数|流式加载器每帧最多执行的纹理细节升级次数。
manual_mip_bias|显存与纹理|纹理层级偏移|手动加减的纹理层级偏移：小于 0 更锐利，大于 0 更模糊。
lod_scale|显存与纹理|物体细节距离|物体细节的距离缩放。
tex_lod_scale_global|显存与纹理|纹理距离（全部）|所有纹理的细节距离缩放。
tex_lod_scale_buildings|显存与纹理|纹理距离（建筑）|建筑纹理的细节距离缩放。
tex_lod_scale_objects|显存与纹理|纹理距离（物体）|物体纹理的细节距离缩放。
tex_lod_scale_hd|显存与纹理|纹理距离（高清）|高精度模型纹理的细节距离缩放。
tex_lod_scale_orphan_hd|显存与纹理|纹理距离（独立高清）|无父级高精度模型纹理的细节距离缩放。
tex_lod_scale_mat_high|显存与纹理|纹理距离（高材质）|高细节材质纹理的细节距离缩放。
tex_lod_scale_mat_med|显存与纹理|纹理距离（中材质）|中细节材质纹理的细节距离缩放。
tex_lod_scale_mat_low|显存与纹理|纹理距离（低材质）|低细节材质纹理的细节距离缩放。
tex_lod_scale_lod|显存与纹理|纹理距离（远景）|远景模型纹理的细节距离缩放。
tex_lod_scale_slod1|显存与纹理|纹理距离（超远 1）|超远景模型 1 级纹理的细节距离缩放。
tex_lod_scale_slod2|显存与纹理|纹理距离（超远 2）|超远景模型 2 级纹理的细节距离缩放。
tex_lod_scale_slod3|显存与纹理|纹理距离（超远 3）|超远景模型 3 级纹理的细节距离缩放。
tex_lod_scale_slod4|显存与纹理|纹理距离（超远 4）|超远景模型 4 级纹理的细节距离缩放。
small_cull_threshold|显存与纹理|小物体剔除阈值|小于这个尺寸的小物体不会被绘制。
hair_gpu_memory_budget|显存与纹理|毛发显存预算|显卡上给毛发用的显存预算。
ped_max_texture_quality|显存与纹理|行人纹理上限|行人最高纹理品质。
ped_prop_max_texture_quality|显存与纹理|行人配饰纹理|行人配饰的最高纹理品质。
vehicle_max_texture_quality|显存与纹理|载具纹理上限|载具最高纹理品质。
weapon_max_texture_quality|显存与纹理|武器纹理上限|武器最高纹理品质。
vehicle_lod_bias|显存与纹理|载具细节偏移|载具的细节偏移。
vehicle_hd_count|显存与纹理|高精度载具数|同时保持高精度模型的载具数量。
directional_shadow_quality|阴影|太阳阴影品质|太阳阴影的品质。
local_shadow_quality|阴影|局部阴影品质|局部光源阴影的品质。
rt_directional_shadows|阴影|光追太阳阴影|太阳的光线追踪阴影品质。
rt_local_shadows|阴影|光追局部阴影|局部光源的光线追踪阴影品质。
rt_lod_light_shadows|阴影|光追远景灯光|远景灯光的光线追踪阴影。
rt_dynamic_shadows|阴影|光追动态阴影|移动物体的光线追踪阴影。
shadow_alpha_shadow_quality|阴影|半透明阴影品质|半透明表面（树叶、布料）阴影的品质。
shadow_alpha_tinted_shadows|阴影|半透明染色阴影|半透明表面阴影的染色。
shadow_grass_shadows|阴影|草地阴影|草地阴影的品质。
shadow_long_shadows|阴影|长阴影|长距离阴影。
shadow_particle_shadows|阴影|粒子阴影|粒子的阴影。
shadow_soft_shadows|阴影|柔和阴影|柔和阴影；改动后游戏会重建渲染资源。
world_height_shadow_quality|阴影|高度图阴影|世界高度图阴影的品质。
directional_screen_space_shadow_quality|阴影|太阳屏幕空间阴影|太阳的屏幕空间阴影品质。
lighting_quality|光照与后期|光照品质|光照的品质。
global_illumination_quality|光照与后期|全局光照品质|全局光照的品质。
volumetrics_quality|光照与后期|体积效果品质|体积效果（雾、光柱）的品质。
volumetrics_lighting_quality|光照与后期|体积光照品质|体积效果光照的品质。
volumetrics_raymarch_resolution_unclamped|光照与后期|体积全分辨率|以未限制的分辨率执行体积光线步进；改动后重建渲染资源。
lens_flares_screen_res_div_exponent|光照与后期|镜头光晕分辨率|镜头光晕分辨率，按屏幕的 2 的幂次缩放。
timecycle_quality|光照与后期|昼夜效果品质|昼夜时间循环效果的品质。
mirror_quality|光照与后期|镜面反射品质|镜面反射的品质。
reflection_quality|光照与后期|反射品质|反射的品质。
ssro_sample_count|光照与后期|屏幕空间采样|屏幕空间反射与遮蔽的采样数。
pom_quality|光照与后期|视差遮蔽品质|视差遮蔽贴图的品质。
subsurface_scatter_quality|光照与后期|次表面散射|皮肤等材质的次表面散射品质。
alpha_transmission|光照与后期|薄表面透光|光线穿透薄表面（树叶、布料）的品质。
async_compute_enabled|光照与后期|异步计算|允许游戏在异步计算队列上执行任务。
transfer_queues_enabled|光照与后期|传输队列|允许游戏使用传输队列。
tessellation|几何与模型|曲面细分|曲面细分级别。
tree_quality|几何与模型|树木品质|树木的品质。
tree_tessellation_enabled|几何与模型|树木曲面细分|树木的曲面细分。
grass_lod|几何与模型|草地细节距离|草地细节的距离缩放。
imposter_quality|几何与模型|远景替代体|远景平面替代体（Imposter）的品质。
fur_display_quality|几何与模型|毛发显示品质|毛发显示的品质。
hair_simulation_quality|几何与模型|毛发模拟品质|毛发物理模拟的品质。
particle_quality|几何与模型|粒子品质|粒子效果的品质。
decal_quality|几何与模型|贴花品质|贴花的品质。
damage_models_enabled|几何与模型|损毁模型|载具与物体的损毁模型。
decoration_resolution_shift|几何与模型|装饰纹理降级|装饰纹理分辨率的 2 的幂次降级。
deepsurface_quality|几何与模型|深层地表品质|雪地、泥泞、沙地变形等深层地表的品质。
graphics_quality_preset|几何与模型|画质预设|游戏画质预设编号；官方没找到读取它的地方。
bvh_quality|几何与模型|光追结构品质|光线追踪加速结构的品质。
vrs_enabled|几何与模型|可变速率着色|可变速率着色（VRS）。
map_msaa|几何与模型|地图抗锯齿|地图的多重采样抗锯齿。
water_quality|水面|水面品质|水面光照的品质。
water_lighting_quality|水面|水面光照|水面光照的品质。
water_reflection_res_x|水面|水面反射宽度|水面反射的宽度。
water_reflection_res_y|水面|水面反射高度|水面反射的高度。
water_reflection_ssr|水面|水面屏幕反射|水面屏幕空间反射。
water_simulation_quality|水面|水体模拟品质|水体模拟的品质。
water_surface_wave_sim_quality|水面|水面波浪模拟|水面波浪模拟的品质。
water_tessellation_quality|水面|水面曲面细分|水面的曲面细分。
pipeline_cache_dir|兼容层|管线缓存目录|编译好的管线（驱动 blob）存放的文件夹，替代缓存里的 pipelines 文件夹。下次启动生效。
keep_graphics_pipelines|兼容层|保留图形管线|把预热过的图形管线常驻在系统内存里；只有 64GB 以上内存的机器才建议开。下次启动生效。
decoration_texture_shift|未测试（官方未核实效果）|装饰物贴图降档|装饰物贴图的分辨率，按 2 的幂次往下调。立即生效。
object_detail_distance|未测试（官方未核实效果）|物体细节距离|物体细节的距离倍率。立即生效。
texture_distance_all|未测试（官方未核实效果）|贴图距离（全部）|全部贴图的细节距离倍率。立即生效。
texture_distance_high_mat|未测试（官方未核实效果）|贴图距离（高精度材质）|高精度材质的贴图细节距离倍率。立即生效。
texture_distance_medium_mat|未测试（官方未核实效果）|贴图距离（中精度材质）|中精度材质的贴图细节距离倍率。立即生效。
texture_distance_low_mat|未测试（官方未核实效果）|贴图距离（低精度材质）|低精度材质的贴图细节距离倍率。立即生效。
texture_distance_buildings|未测试（官方未核实效果）|贴图距离（建筑）|建筑的贴图细节距离倍率。立即生效。
texture_distance_objects|未测试（官方未核实效果）|贴图距离（物体）|物体的贴图细节距离倍率。立即生效。
texture_distance_hd_models|未测试（官方未核实效果）|贴图距离（高精度模型）|高精度模型的贴图细节距离倍率。立即生效。
texture_distance_lone_hd|未测试（官方未核实效果）|贴图距离（独立高精度模型）|没有父级的高精度模型的贴图细节距离倍率。立即生效。
texture_distance_distant|未测试（官方未核实效果）|贴图距离（远景）|远景模型的贴图细节距离倍率。立即生效。
texture_distance_far_1|未测试（官方未核实效果）|贴图距离（远处 1 级）|远处模型第 1 级的贴图细节距离倍率。立即生效。
texture_distance_far_2|未测试（官方未核实效果）|贴图距离（远处 2 级）|远处模型第 2 级的贴图细节距离倍率。立即生效。
texture_distance_far_3|未测试（官方未核实效果）|贴图距离（远处 3 级）|远处模型第 3 级的贴图细节距离倍率。立即生效。
texture_distance_far_4|未测试（官方未核实效果）|贴图距离（远处 4 级）|远处模型第 4 级的贴图细节距离倍率。立即生效。
texture_upgrades_a_frame|未测试（官方未核实效果）|每帧贴图升级数|贴图流送器每帧最多升级多少张贴图。立即生效。
people_texture_limit|未测试（官方未核实效果）|人物贴图上限|人物贴图的最高品质档。立即生效。
people_props_texture_limit|未测试（官方未核实效果）|人物道具贴图上限|人物随身道具贴图的最高品质档。立即生效。
vehicle_texture_limit|未测试（官方未核实效果）|载具贴图上限|载具贴图的最高品质档。立即生效。
weapon_texture_limit|未测试（官方未核实效果）|武器贴图上限|武器贴图的最高品质档。立即生效。
texture_level_bias|未测试（官方未核实效果）|贴图层级偏移|手动加的贴图层级偏移（小于 0 更锐，大于 0 更糊）。立即生效。
stream_budget|显存与纹理|流送预算|游戏给流式纹理与几何体的显存预算（MB）。Series X 约 6236、Series S 约 3977；显存吃紧时调低。
card_budget|显存与纹理|卡侧预算|留给其它程序、不让内核占用的显存（MB）。
fsr_fg_version|超分与帧生成|FSR 帧生成版本|把 FSR 帧生成钉在某个版本（如 3.1）。RX 9000 上帧生成出问题可以试试 3.1；驱动没有这个版本时自动回退最新的。
fsr_version|超分与帧生成|FSR 版本|FSR 运行时用哪个版本：auto 用运行时自己挑的（卡支持 FSR 4 就用 4，否则 3.1）。
menu_style|界面与语言|菜单样式|内核自带菜单的样式：经典文本面板或新样式。
picture_mode|画面与输出|画面模式|一次设好主机档位、分辨率、超分和渲染尺寸的组合档。
display_mode|画面与输出|显示模式|启动时的窗口形态：窗口 / 无边框 / 全屏（无边框）。
wave_lanes|兼容层|着色器波宽度|着色器按多宽的波翻译。RX 9000 黑屏可以试 32；改了要重新翻译全部着色器（20–30 分钟）。
darner_mouse|按键|Mouse 1:1 视角|鼠标直接转镜头（不做摇杆模拟）。点窗口抓鼠标，F6 放开 / 抓回。
gpu_debug|兼容层|显卡崩溃信息|崩溃（device removed / hung）时把出事的着色器记进日志，方便定位。实测不掉帧。
heap_first_lane|兼容层|RX 6000 进世界崩溃修复|修 RX 6000 进世界几秒后掉驱动的问题，但可能让水和部分灯光发绿。RX 7000/9000 保持 default。
heap_nonuniform|兼容层|RX 6000 首段过场崩溃修复|修首段过场和受击特效的计算着色器崩溃。
no_live_quads|兼容层|进世界崩溃着色器加固|把崩溃报告里点名的像素着色器翻译成更安全的形式。选 all 最稳，但首次启动要编译好几个小时。
amd_leave_out|兼容层|RX 9000 枪店 / 船任务崩溃修复|在枪店、船上任务和过场里少画一个着色器。
defer_discards|兼容层|进世界崩溃修复（实验）|另一个进世界崩溃修复，只用来测试；开了首次启动要编译一个多小时。
leave_out|兼容层|跳过指定着色器|填 play.log 里看到的着色器哈希，这些着色器的绘制会被跳过。只用来排查崩溃。
pipeline_wait|兼容层|管线等待上限|full = 等管线建好再画（永远正确）；填毫秒数 = 最多等这么久，超了就这一帧先不画（更顺）。
pipeline_hold|兼容层|首屏等待范围|all = 等游戏之前建过的所有着色器；drawn = 只等以前画过的（进菜单更快，其余边玩边建）。
pipeline_preload|兼容层|启动预载管线|drawn = 预载以前画过的；all = 每个管线都预载一次（首次要几分钟）；keep = 全预载并常驻内存（10 GB 以上）。
compile_threads|兼容层|编译线程数|max = 用满所有线程（最快，但电脑会满载）；default = 四分之三，AMD 上最多 8（编译时崩了可以试）；或填 1–32。
cpu_cores|兼容层|CPU 核心选择|fast = 用快的核；free = 交给 Windows 自己排（Intel 有 E 核的机器可以试试）；title = 跟游戏一样。
precompile|兼容层|启动前预编译|auto = 有变化时先翻译着色器、预热管线并显示进度条；off = 关掉。
fg_hudless|超分与帧生成|生成帧不含 HUD|on = 生成的中间帧里不带 HUD（转头时 HUD 不拖影）；off = 带 HUD（过场崩溃时可以试）。
fg_proxy|超分与帧生成|FSR 帧生成走 AMD 交换链|on = 更均匀；它原来的黑闪问题在 4.6.1 已修。
xess_fg|超分与帧生成|Intel XeSS 帧生成|用 XeSS 帧生成代替 F10 里那个。12 GB 以上显存的卡比较合适；首次会下载 Intel SDK（77 MB）。
game_taa|画面与输出|保留游戏自带 TAA|auto = 内核的超分器跑起来时关掉 TAA（更锐）；keep = 保留（细线更稳，但偏软）。
bindings_only|按键|只用 bindings.ini 的键|on = 只认 bindings.ini 里写的键；off = 另外带上 Darner 内置的额外键。
prompts|界面与语言|按键提示图标|auto = 键鼠时显示键帽、接 PS 手柄显示 PS 图标、否则显示 Xbox；也可以固定成 keys / playstation / xbox。
dsp_passthrough|兼容层|音频直通|让 DSP 算不了的音频块原样放出来，而不是静音。电话和电台的滤波已经算过了，这项覆盖其它情况。
owned|兼容层|已拥有的附加内容|填你自己 Xbox 账号上拥有的附加内容商店 ID（逗号分隔），游戏会当成有授权。9PN4LLBR8RCH = 终极版升级；9PLVSSH8849X = 复古罪恶都市包。
frame_generation_backend|超分与帧生成|帧生成后端|已不再使用：DLSS 帧生成一律走 NVIDIA Streamline。
dlss_mfg_unlock|超分与帧生成|DLSS 多帧生成解锁|RTX 40 系上让 F10 的帧生成能选 3x 及以上（只改内存里的模型版本）。bin\mfg 里有 MFG Unlocker 时不需要这项。
driving_camera|界面与语言|驾驶镜头回正|on = 游戏自己的（会甩回车后）；auto = 鼠标停了 1.5 秒后平滑回正；off = 从不回正。仅游戏版本 1.0.2.1。
perf_log|兼容层|性能报告|在 play.log 里记每帧时间花在哪：off / on / full（full 还会给显卡工作计时，略微变慢）。
anisotropy|画面与输出|各向异性过滤|各向异性过滤级别。
mouse_sensitivity|按键|鼠标灵敏度|鼠标灵敏度。
mouse_invert_y|按键|鼠标反转 Y|鼠标上下反转。
discord_presence|界面与语言|Discord 状态|在 Discord 上显示你正在玩什么。
skip_intro|启动|跳过开场动画|启动时跳过开场动画。
Enabled|按键|启用键鼠|这一整套键鼠绑定总开关。
MouseSensitivity|按键|鼠标灵敏度|鼠标灵敏度（jaxe 的写法）。
InvertY|按键|反转 Y|鼠标上下反转。
VehicleAutoCenter|按键|载具镜头自动回正|开车时镜头自动甩回车后。
MenuMouse|按键|菜单里用鼠标|打开菜单时鼠标可用。
Prompts|界面与语言|按键提示图标|按键提示显示成哪种图标。
Sensitivity|按键|手柄灵敏度|手柄摇杆灵敏度。
MoveUp|按键|向前移动|键盘上绑到「向前」的键。
MoveDown|按键|向后移动|键盘上绑到「向后」的键。
MoveLeft|按键|向左移动|键盘上绑到「向左」的键。
MoveRight|按键|向右移动|键盘上绑到「向右」的键。
LookUp|按键|视角向上|键盘上绑到「抬头」的键。
LookDown|按键|视角向下|键盘上绑到「低头」的键。
LookLeft|按键|视角向左|键盘上绑到「左转视角」的键。
LookRight|按键|视角向右|键盘上绑到「右转视角」的键。
Focus|按键|锁定目标|键盘上绑到「锁定/瞄准」的键。
Menu|按键|打开菜单|键盘上绑到「打开菜单」的键。
View|按键|切换视角|键盘上绑到「切换视角」的键。
Camera|按键|镜头|键盘上绑到「镜头」的键。
Handbrake|按键|手刹|键盘上绑到「手刹」的键。
RightStickMouse|按键|右摇杆当鼠标|把右摇杆当鼠标用。
DpadUp|按键|十字键上|手柄十字键上绑到哪个动作。
DpadDown|按键|十字键下|手柄十字键下绑到哪个动作。
DpadLeft|按键|十字键左|手柄十字键左绑到哪个动作。
DpadRight|按键|十字键右|手柄十字键右绑到哪个动作。
A|按键|手柄 A|手柄 A 键绑到哪个动作。
B|按键|手柄 B|手柄 B 键绑到哪个动作。
X|按键|手柄 X|手柄 X 键绑到哪个动作。
Y|按键|手柄 Y|手柄 Y 键绑到哪个动作。
LB|按键|手柄 LB|手柄 LB 键绑到哪个动作。
RB|按键|手柄 RB|手柄 RB 键绑到哪个动作。
LT|按键|手柄 LT|手柄 LT 键绑到哪个动作。
RT|按键|手柄 RT|手柄 RT 键绑到哪个动作。
LS|按键|手柄左摇杆按下|手柄左摇杆按下去绑到哪个动作。
RS|按键|手柄右摇杆按下|手柄右摇杆按下去绑到哪个动作。
pad_a|按键|手柄 A|手柄 A 键绑到哪个动作。
pad_b|按键|手柄 B|手柄 B 键绑到哪个动作。
pad_x|按键|手柄 X|手柄 X 键绑到哪个动作。
pad_y|按键|手柄 Y|手柄 Y 键绑到哪个动作。
pad_lb|按键|手柄 LB|手柄 LB 键绑到哪个动作。
pad_rb|按键|手柄 RB|手柄 RB 键绑到哪个动作。
pad_ls|按键|手柄 L3|手柄按下左摇杆绑到哪个动作。
pad_rs|按键|手柄 R3|手柄按下右摇杆绑到哪个动作。
pad_view|按键|手柄 View|手柄 View 键绑到哪个动作。
pad_menu|按键|手柄 Menu|手柄 Menu 键绑到哪个动作。
pad_up|按键|手柄十字键上|手柄十字键上绑到哪个动作。
pad_down|按键|手柄十字键下|手柄十字键下绑到哪个动作。
pad_left|按键|手柄十字键左|手柄十字键左绑到哪个动作。
pad_right|按键|手柄十字键右|手柄十字键右绑到哪个动作。
");

        // 配置文件注释里没写「Values:」的那些键（LARP 系的 options.ini 就是），候选值由启动器自己给。
        private static readonly Dictionary<string, string[]> KnownValues = ParseValues(@"
frame_rate|default, 30, 40, 60, 120, 240
stream_budget|default, 6236, 3977, 3000, 2000
card_budget|default, 1024, 2048
fsr_fg_version|default, 3.1, 4.0
menu_style|classic, new
wave_lanes|default, 32, 64
darner_mouse|default, on, off
gpu_debug|on, off
heap_first_lane|default, on, off
pipeline_wait|full, 16, 8, 4
cpu_cores|fast, free, title
compile_threads|max, default, 16, 8, 4
leave_out|none
fg_hudless|on, off
heap_nonuniform|default, off
no_live_quads|default, off, all
amd_leave_out|default, off, on
defer_discards|off, on
pipeline_hold|all, drawn
fg_proxy|off, on
antilag2|menu, on, off
xess_fg|off, 2, 3, 4
game_taa|auto, keep
bindings_only|off, on
prompts|auto, keys, playstation, xbox
dsp_passthrough|on, off
owned|
frame_generation_backend|streamline
precompile|auto, off
pipeline_preload|drawn, all, keep
dlss_mfg_unlock|off, on
driving_camera|on, auto, off
perf_log|off, on, full
picture_mode|default, series-s-fsr, series-s, 1080p-to-1440p, 1080p-fsr, native-1440p, series-x
display_mode|default, windowed, borderless, fullscreen
fsr_version|default, 3.1, 4
anisotropy|default, 1, 2, 4, 8, 16
mouse_sensitivity|default, 0.5, 1, 1.5, 2, 3
mouse_invert_y|default, on, off
discord_presence|default, on, off
skip_intro|default, on, off
Enabled|on, off
InvertY|on, off
VehicleAutoCenter|auto, on, off
MenuMouse|on, off
Prompts|auto, keys, playstation, xbox
");

        // 明确指定归哪一页的键（关键词分类器对下面这些会判错）。
        private static readonly Dictionary<string, string> KeyPages = ParsePages(@"
frame_rate|gfx
stream_budget|launch
card_budget|launch
fsr_fg_version|gfx
menu_style|menu
wave_lanes|launch
darner_mouse|input
gpu_debug|launch
heap_first_lane|launch
heap_nonuniform|launch
no_live_quads|launch
amd_leave_out|launch
defer_discards|launch
leave_out|launch
pipeline_wait|launch
pipeline_hold|launch
pipeline_preload|launch
compile_threads|launch
cpu_cores|launch
precompile|launch
fg_hudless|gfx
fg_proxy|gfx
antilag2|gfx
xess_fg|gfx
game_taa|gfx
bindings_only|input
prompts|menu
Prompts|menu
dsp_passthrough|launch
owned|launch
frame_generation_backend|gfx
dlss_mfg_unlock|gfx
driving_camera|menu
perf_log|launch
picture_mode|gfx
display_mode|gfx
skip_intro|launch
discord_presence|menu
Enabled|input
MouseSensitivity|input
InvertY|input
VehicleAutoCenter|input
MenuMouse|input
Sensitivity|input
");

        private static Dictionary<string, string[]> ParseValues(string text)
        {
            var map = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                int bar = line.IndexOf('|');
                if (bar <= 0) continue;
                string key = line.Substring(0, bar).Trim();
                var list = new List<string>();
                foreach (string v in line.Substring(bar + 1).Split(','))
                {
                    string t = v.Trim();
                    if (t.Length > 0) list.Add(t);
                }
                map[key] = list.ToArray();
            }
            return map;
        }

        private static Dictionary<string, string> ParsePages(string text)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                int bar = line.IndexOf('|');
                if (bar <= 0) continue;
                map[line.Substring(0, bar).Trim()] = line.Substring(bar + 1).Trim();
            }
            return map;
        }

        private static Dictionary<string, string[]> ParseLabels(string text)
        {
            var map = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                string[] parts = line.Split('|');
                if (parts.Length < 3) continue;
                map[parts[0].Trim()] = new[]
                {
                    parts[1].Trim(),
                    parts[2].Trim(),
                    parts.Length > 3 ? parts[3].Trim() : string.Empty
                };
            }
            return map;
        }
    }
}
