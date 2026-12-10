using System;
using System.Collections.Generic;
using System.Linq;

namespace DoujieHub.Core;

public static class Catalog
{
	public const string PageDisplay = "display";

	public const string PageQuality = "quality";

	public const string PageEngine = "engine";

	public const string PageGame = "game";

	public static readonly string[] PageOrder = new string[4] { "display", "quality", "engine", "game" };

	private static readonly string[] Unset = new string[1] { "" };

	private static readonly string[] UnsetLabel = new string[1] { "不设置（跟随 LARP 默认）" };

	public static readonly List<OptionDef> All = Build();

	private static Dictionary<string, OptionDef> _byKey;

	public static readonly Dictionary<string, Dictionary<string, string>> Presets = new Dictionary<string, Dictionary<string, string>>
	{
		["fast"] = new Dictionary<string, string>
		{
			["preload_threads"] = "high",
			["pipeline_wait_ms"] = "8",
			["keep_drawn_pipelines"] = "1",
			["audio_lock"] = "1",
			["host_ram_floor_mb"] = "512"
		},
		["safe"] = new Dictionary<string, string>
		{
			["preload_threads"] = "low",
			["pipeline_wait_ms"] = "0",
			["keep_drawn_pipelines"] = "0",
			["keep_graphics_pipelines"] = "0",
			["fast_heap_tables"] = "0",
			["opt_copy_batch"] = "0",
			["opt_view_mirror"] = "0",
			["opt_list_reuse"] = "0",
			["opt_release_held"] = "0",
			["byte_views"] = "0",
			["memory_orphans"] = "0"
		},
		["default"] = new Dictionary<string, string>()
	};

	public static IReadOnlyDictionary<string, OptionDef> ByKey
	{
		get
		{
			if (_byKey == null)
			{
				_byKey = All.ToDictionary<OptionDef, string>((OptionDef o) => o.Key, StringComparer.OrdinalIgnoreCase);
			}
			return _byKey;
		}
	}

	public static string PageTitle(string page)
	{
		return page switch
		{
			"display" => "显示与输出", 
			"quality" => "超分与画质", 
			"engine" => "引擎与内存", 
			"game" => "游戏与缓存", 
			_ => page, 
		};
	}

	private static OptionDef Choice(string key, string page, string group, string label, string about, string env, string[] values, string[] labels, string def = "", GpuScope scope = GpuScope.Any, bool advanced = false, string warn = null)
	{
		return new OptionDef
		{
			Key = key,
			Page = page,
			Group = group,
			Label = label,
			About = about,
			Env = env,
			Kind = OptionKind.Choice,
			Values = values,
			Labels = labels,
			Default = def,
			Scope = scope,
			Advanced = advanced,
			Warn = warn
		};
	}

	private static OptionDef Tri(string key, string page, string group, string label, string about, string env, GpuScope scope = GpuScope.Any, bool advanced = false, string warn = null)
	{
		return Choice(key, page, group, label, about, env, new string[3] { "", "1", "0" }, new string[3] { "不设置（跟随 LARP 默认）", "开", "关" }, "", scope, advanced, warn);
	}

	private static OptionDef Number(string key, string page, string group, string label, string about, string env, double min, double max, string unit, GpuScope scope = GpuScope.Any, bool advanced = false, string warn = null)
	{
		return new OptionDef
		{
			Key = key,
			Page = page,
			Group = group,
			Label = label,
			About = about,
			Env = env,
			Kind = OptionKind.Number,
			Min = min,
			Max = max,
			Unit = unit,
			Scope = scope,
			Advanced = advanced,
			Warn = warn,
			Default = ""
		};
	}

	private static OptionDef Text(string key, string page, string group, string label, string about, string env, GpuScope scope = GpuScope.Any, bool advanced = false, string warn = null, OptionKind kind = OptionKind.Text)
	{
		return new OptionDef
		{
			Key = key,
			Page = page,
			Group = group,
			Label = label,
			About = about,
			Env = env,
			Kind = kind,
			Scope = scope,
			Advanced = advanced,
			Warn = warn,
			Default = ""
		};
	}

	private static List<OptionDef> Build()
	{
		List<OptionDef> list = new List<OptionDef>();
		OptionDef optionDef = Choice("console", "display", "主机档位", "主机预设（显存档位）", "以哪台主机的身份运行：Series X 画质与显存预算更高，Series S 更省显存。显存不足 8GB 建议 Series S。", null, new string[2] { "series-x", "series-s" }, new string[2] { "Xbox Series X（默认）", "Xbox Series S（省显存）" }, "series-x");
		optionDef.CliFlag = "--console";
		list.Add(optionDef);
		OptionDef optionDef2 = Number("stream_budget", "display", "主机档位", "流送预算", "游戏给流式纹理与几何体的显存预算（MB）。默认不传，等于游戏自身（Series X 约 6236、Series S 约 3977）。显存吃紧时调低。", null, 500.0, 65536.0, "MB");
		optionDef2.CliFlag = "--stream-budget";
		list.Add(optionDef2);
		OptionDef optionDef3 = Number("card_budget", "display", "主机档位", "卡侧预算", "卡侧显存预算（MB）。默认不传，由 LARP 按显卡决定。", null, 500.0, 65536.0, "MB");
		optionDef3.CliFlag = "--card-budget";
		optionDef3.Advanced = true;
		list.Add(optionDef3);
		list.Add(Choice("resolution", "display", "画面", "输出分辨率", "启动时的输出尺寸。Series S 最高 1080p。超宽 3440x1440 / 5120x1440 为原生超宽输出。", "LARP_RESOLUTION", new string[8] { "", "3840x2160", "2560x1440", "1920x1080", "1664x936", "1280x720", "3440x1440", "5120x1440" }, new string[8] { "不设置（游戏默认）", "3840x2160（4K）", "2560x1440（2K）", "1920x1080（1080p）", "1664x936（936p）", "1280x720（720p）", "3440x1440（超宽）", "5120x1440（带鱼屏）" }));
		list.Add(Choice("display_mode", "display", "画面", "窗口模式", "无边框会铺满当前显示器；窗口化带标题栏。独占全屏在 LARP 里等同于无边框。", "LARP_DISPLAY_MODE", new string[3] { "", "borderless", "windowed" }, new string[3] { "不设置（默认窗口化）", "无边框全屏", "窗口化" }));
		list.Add(Choice("frame_rate", "display", "画面", "帧率上限", "游戏目标帧率，同时决定游戏时钟的最小步长。官方启动脚本默认 60。", "LARP_FRAME_RATE", new string[4] { "", "30", "40", "60" }, new string[4] { "不设置（游戏自身 30）", "30", "40", "60" }, "60"));
		OptionDef optionDef4 = Choice("skip_intro", "display", "画面", "跳过开场动画", "跳过开场的 4K 影片直接进菜单（等价于官方脚本的 -skipToIIS）。", null, new string[2] { "1", "0" }, new string[2] { "跳过", "播放" }, "1");
		optionDef4.IsTitleArg = true;
		list.Add(optionDef4);
		list.Add(Choice("stretch", "display", "画面", "拉伸铺满窗口", "非 16:9 窗口下拉伸画面，而不是保留黑边。", "LARP_STRETCH", new string[3] { "", "1", "0" }, new string[3] { "不设置（保留黑边）", "拉伸", "保留黑边" }));
		list.Add(Choice("hud_placement", "display", "画面", "HUD 位置（超宽）", "原生超宽输出下雷达的摆放位置，实验性。", "LARP_HUD_PLACEMENT", new string[3] { "", "centered", "screen edges" }, new string[3] { "不设置（居中）", "居中", "屏幕边缘" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("hud_scale", "display", "画面", "HUD 缩放（超宽）", "雷达大小，实验性。", "LARP_HUD_SCALE", new string[6] { "", "50%", "75%", "100%", "125%", "150%" }, new string[6] { "不设置（100%）", "50%", "75%", "100%", "125%", "150%" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("dark_title", "display", "画面", "深色标题栏", "窗口标题栏跟随系统深色主题。", "LARP_DARK_TITLE", new string[4] { "", "auto", "1", "0" }, new string[4] { "不设置（自动）", "跟随系统", "强制深色", "强制浅色" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("hdr", "display", "HDR", "HDR10 输出", "需要 Windows 已开启 HDR。", "LARP_HDR", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }));
		list.Add(Number("hdr_max_nits", "display", "HDR", "HDR 峰值亮度", "覆盖显示器上报的峰值亮度。", "LARP_HDR_MAX_NITS", 200.0, 10000.0, "nits", GpuScope.Any, advanced: true));
		list.Add(Number("hdr_paper_white", "display", "HDR", "HDR 界面亮度", "HDR 下 SDR 界面/字幕亮度。", "LARP_HDR_PAPER_WHITE", 80.0, 500.0, "nits", GpuScope.Any, advanced: true));
		list.Add(Number("exposure", "display", "HDR", "曝光偏移", "实时亮度偏移（EV），游戏内 F10 也可调。", "LARP_EXPOSURE", -2.0, 2.0, "EV"));
		list.Add(Choice("perf_overlay", "display", "叠加层", "性能面板", "启动即显示性能面板（游戏内 F9 切换）。", "LARP_PERF_OVERLAY", new string[2] { "", "1" }, new string[2] { "不设置（关）", "开" }));
		list.Add(Choice("panel_corner", "display", "叠加层", "面板角落", "LARP 自身面板的位置。", "LARP_PANEL_CORNER", new string[5] { "", "top-left", "top-right", "bottom-left", "bottom-right" }, new string[5] { "不设置", "左上", "右上", "左下", "右下" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("panel_opacity", "display", "叠加层", "面板不透明度", "LARP 面板的不透明度。", "LARP_PANEL_OPACITY", new string[5] { "", "0", "25", "75", "100" }, new string[5] { "不设置", "0%", "25%", "75%", "100%" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("panel_scale", "display", "叠加层", "面板缩放", "LARP 面板的缩放比例。", "LARP_PANEL_SCALE", new string[11]
		{
			"", "50", "60", "70", "80", "90", "110", "120", "130", "140",
			"150"
		}, new string[11]
		{
			"不设置", "50%", "60%", "70%", "80%", "90%", "110%", "120%", "130%", "140%",
			"150%"
		}, "", GpuScope.Any, advanced: true));
		list.Add(Choice("upscaler", "quality", "超分", "超分器", "接管游戏自带超分。DLSS 仅 NVIDIA 显卡可用；FSR 4 需要支持的 AMD 显卡，否则回退 FSR 3.1；DittoSR 需要 bin\\dittosr 目录。", "LARP_UPSCALER", new string[5] { "", "off", "dlss", "fsr", "dittosr" }, new string[5] { "不设置（自动：能用 DLSS 就 DLSS，否则 FSR）", "关闭（用游戏自带超分）", "DLSS", "FSR", "DittoSR" }));
		list.Add(Choice("upscaler_scale", "quality", "超分", "渲染比例", "超分时的渲染分辨率占输出分辨率的比例。", "LARP_UPSCALER_SCALE", new string[7] { "", "1", "0.77", "0.667", "0.58", "0.5", "0.333" }, new string[7] { "不设置（performance 0.5）", "1（原生，仅抗锯齿）", "0.77（ultra quality）", "0.667（quality）", "0.58（balanced）", "0.5（performance）", "0.333（ultra performance）" }));
		list.Add(Choice("sharpening", "quality", "超分", "锐化", "超分后的画面锐化：FSR 用 FSR 的，DLSS 用 NIS 的。", "LARP_SHARPENING", new string[12]
		{
			"", "off", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8",
			"0.9", "1"
		}, new string[12]
		{
			"不设置（关）", "关闭", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8",
			"0.9", "1（最强）"
		}));
		list.Add(Choice("frame_generation", "quality", "帧生成", "帧生成倍数", "在游戏帧之间插入的生成帧数，需要先启用 DLSS / FSR / DittoSR 超分。", "LARP_FRAME_GENERATION", new string[7] { "", "off", "2x", "3x", "4x", "5x", "6x" }, new string[7] { "不设置（关）", "关闭", "2x", "3x", "4x", "5x", "6x" }));
		list.Add(Choice("frame_generator", "quality", "帧生成", "帧生成器", "由谁生成帧：DLSS（NVIDIA）、FSR（AMD）、MVFG（LARP 自带，任何显卡）、DittoSR。", "LARP_FRAME_GENERATOR", new string[5] { "", "dlss", "fsr", "mvfg", "ditto" }, new string[5] { "不设置（自动）", "DLSS", "FSR", "MVFG（LARP 自带）", "DittoSR" }));
		list.Add(Choice("fg_backend", "quality", "帧生成", "DLSS 帧生成后端", "ngx 是 LARP 自带路径；streamline 需要 bin\\streamline 或 bin\\dlss 里有 Streamline 文件。", "LARP_FG_BACKEND", new string[3] { "", "ngx", "streamline" }, new string[3] { "不设置（ngx）", "ngx（LARP 自带）", "streamline（NVIDIA Streamline）" }, "", GpuScope.NvidiaOnly, advanced: true));
		list.Add(Choice("mfg_unlocker", "quality", "帧生成", "MFG 解锁器", "启用内置多帧生成解锁（RTX 40 Ada / RTX 50 Blackwell），并可加载外部 winmm.dll / MFGUnlocker.dll。", "LARP_MFG_UNLOCKER", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }, "", GpuScope.NvidiaOnly, advanced: true));
		list.Add(Choice("reflex", "quality", "低延迟", "NVIDIA Reflex", "驱动层低延迟模式；boost 会让显卡保持最高频率。", "LARP_REFLEX", new string[4] { "", "on", "boost", "off" }, new string[4] { "不设置（开）", "开", "开 + boost", "关" }, "", GpuScope.NvidiaOnly));
		list.Add(Choice("cvv", "quality", "低延迟", "NVAPI CVV（CPU 可见显存）", "RTX 20 或 Windows 10 / 24H2 之前的 30/40/50 系，在 D3D12 GPU_UPLOAD 不可用时用 CPU 可见显存。", "LARP_CVV", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }, "", GpuScope.NvidiaOnly, advanced: true));
		list.Add(Choice("texture_detail", "quality", "画质", "纹理细节", "显存吃紧时把流式纹理降一到两级。", "LARP_TEXTURE_DETAIL", new string[4] { "", "full", "1 level down", "2 levels down" }, new string[4] { "不设置（完整）", "完整", "降 1 级", "降 2 级" }));
		list.Add(Choice("keep_game_taa", "quality", "画质", "保留游戏自带 TAA", "启用 DLSS/FSR/DittoSR 时仍保留游戏自带 TAA（默认会被绕过以避免双重时间滤波）。", "LARP_KEEP_GAME_TAA", new string[3] { "", "1", "0" }, new string[3] { "不设置（绕过）", "保留", "绕过" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("first_person", "quality", "画质", "第一人称视角", "游戏自带的第一人称视角（游戏内 F7 也可切换）。仅游戏版本 1.0.2.1。", "LARP_FIRST_PERSON", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }));
		list.Add(Choice("nvidia_shadow_replace", "quality", "画质", "阴影着色器替换", "控制 191ecaed66eea3b1 阴影着色器的替换方式；Blackwell 驱动 616–620 建议 od 以避免 ptxas 内存溢出。", "LARP_NVIDIA_SHADOW_REPLACE", new string[5] { "", "auto", "1", "od", "0" }, new string[5] { "不设置（auto）", "auto（按架构自动）", "强制 -O3", "强制 -Od", "不替换" }, "", GpuScope.NvidiaOnly, advanced: true));
		list.Add(Choice("fsr_auto_exposure", "quality", "画质", "FSR 自动曝光", "实验性：创建 FSR 上下文时清除自动曝光标志。仅 FSR 生效。", "LARP_FSR_AUTO_EXPOSURE", new string[3] { "", "0", "1" }, new string[3] { "不设置", "关闭自动曝光", "保持默认" }, "", GpuScope.Any, advanced: true));
		list.Add(Number("fsr_pre_exposure", "quality", "画质", "FSR 预曝光", "实验性：覆盖 FSR 的 pre_exposure。仅 FSR 生效。", "LARP_FSR_PRE_EXPOSURE", 0.01, 10.0, "", GpuScope.Any, advanced: true));
		list.Add(Choice("amd_glass_prepass", "quality", "画质", "保留玻璃预通道着色器", "AMD 显卡默认跳过该着色器以避免 amdxc64 崩溃；开启后保留（可能崩溃）。", "LARP_AMD_GLASS_PREPASS", new string[3] { "", "1", "0" }, new string[3] { "不设置（AMD 默认跳过）", "保留（可能崩溃）", "跳过" }, "", GpuScope.AmdOnly, advanced: true, "AMD 专用：开启后可能触发 amdxc64 崩溃"));
		list.Add(Choice("preload_threads", "engine", "着色器编译", "后台编译线程", "后台着色器/管线编译线程数。留空时 LARP 按处理器与内存自动决定。", "LARP_PRELOAD_THREADS", new string[5] { "", "low", "medium", "high", "max" }, new string[5] { "不设置（自动）", "low（1/4 线程）", "medium（1/2 线程）", "high（3/4 线程）", "max（全部线程）" }));
		list.Add(Choice("pipeline_hold_priority", "engine", "着色器编译", "菜单编译优先级", "首次编译时编译线程的优先级；normal 约快 3% 但会抢占其他程序。", "LARP_PIPELINE_HOLD_PRIORITY", new string[3] { "", "below", "normal" }, new string[3] { "不设置（below）", "below（低于正常）", "normal（正常）" }, "", GpuScope.Any, advanced: true));
		list.Add(Number("pipeline_wait_ms", "engine", "着色器编译", "每帧管线等待预算", "每帧为非常驻图形管线等待的毫秒数，用来消除开车时的编译卡顿。0 为关闭。", "LARP_PIPELINE_WAIT_MS", 0.0, 100.0, "ms"));
		list.Add(Choice("keep_drawn_pipelines", "engine", "着色器编译", "保留已绘制管线", "启动时把以前实际用到过的图形管线常驻内存，消除首次使用卡顿（不需要 64GB）。", "LARP_KEEP_DRAWN_PIPELINES", new string[3] { "", "1", "0" }, new string[3] { "不设置（开）", "开", "关" }));
		list.Add(Choice("keep_graphics_pipelines", "engine", "着色器编译", "保留全部图形管线", "把预热过的图形管线常驻系统内存。只有 64GB 及以上内存、且页面文件余量充足时才建议开启。", "LARP_KEEP_GRAPHICS_PIPELINES", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开（需 64GB+ 内存）", "关" }, "", GpuScope.Any, advanced: false, "需要 64GB 及以上系统内存与足够的页面文件余量"));
		list.Add(Choice("pipeline_blobs", "engine", "着色器编译", "保存管线缓存文件", "关闭后每次运行都重新编译所有管线（用于排查缓存损坏）。", "LARP_PIPELINE_BLOBS", new string[3] { "", "1", "0" }, new string[3] { "不设置（开）", "开", "关（每次重新编译）" }, "", GpuScope.Any, advanced: true));
		list.Add(Text("pipeline_cache_dir", "engine", "着色器编译", "管线缓存目录", "把编译好的管线缓存单独放到别的盘；其余缓存仍在缓存目录。移动目录不会移动已有文件。", "LARP_PIPELINE_CACHE_DIR", GpuScope.Any, advanced: true, null, OptionKind.Path));
		list.Add(Number("host_ram_floor_mb", "engine", "内存", "主机内存下限", "可用物理内存低于该值时不再新建卡侧影子副本。0 为关闭。", "LARP_HOST_RAM_FLOOR_MB", 0.0, 65536.0, "MiB", GpuScope.Any, advanced: true));
		list.Add(Number("kept_mips_mb", "engine", "内存", "闲置 mip 缓存上限", "覆盖闲置 mip 纹理缓存上限。0 关闭缓存。", "LARP_KEPT_MIPS_MB", 0.0, 8192.0, "MiB", GpuScope.Any, advanced: true));
		list.Add(Choice("audio_lock", "engine", "内存", "锁定音频内存", "把音频堆锁定在工作集（最多 1GiB），长时间运行后避免新语音因换页错过混音截止时间。", "LARP_AUDIO_LOCK", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("texture_at_cache", "engine", "内存", "纹理查找缓存", "每线程缓存（上限 16384 项）以降低 PLACED_TEXTURES 锁竞争；仅在 Linux/Proton + RTX 5090 上测过。", "LARP_TEXTURE_AT_CACHE", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }, "", GpuScope.Any, advanced: true));
		list.Add(Number("dstorage_workers", "engine", "存储", "DirectStorage 线程数", "解压线程数，默认等于逻辑处理器数。", "LARP_DSTORAGE_WORKERS", 1.0, 64.0, "", GpuScope.Any, advanced: true));
		list.Add(Number("dstorage_staging_mb", "engine", "存储", "DirectStorage 缓冲", "暂存缓冲大小，快速 NVMe 可调大。", "LARP_DSTORAGE_STAGING_MB", 16.0, 512.0, "MiB", GpuScope.Any, advanced: true));
		list.Add(Choice("agility", "engine", "引擎开关", "使用 Windows 自带 D3D12", "关闭 LARP 自带的 Agility SDK 1.620，改用系统 D3D12 运行时（用于排查 0x887A0005）。", "LARP_AGILITY", new string[3] { "", "0", "1" }, new string[3] { "不设置（用自带 Agility SDK）", "用系统 D3D12", "用自带 Agility SDK" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("fast_heap_tables", "engine", "引擎开关", "堆表快速路径", "draw::State::heap_buffers / view_shifts 的快速路径缓存。", "LARP_FAST_HEAP_TABLES", new string[3] { "", "1", "0" }, new string[3] { "不设置（开）", "开", "关（重启生效）" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("opt_copy_batch", "engine", "引擎开关", "批量合并拷贝", "把分散的拷贝合并成一次 copy_send 并排序去重。", "LARP_OPT_COPY_BATCH", new string[3] { "", "1", "0" }, new string[3] { "不设置（开）", "开", "关（重启生效）" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("opt_view_mirror", "engine", "引擎开关", "视图镜像优化", "跳过冗余的 null_for 调用并减少无效的 WC 刷新。", "LARP_OPT_VIEW_MIRROR", new string[3] { "", "1", "0" }, new string[3] { "不设置（开）", "开", "关（重启生效）" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("opt_list_reuse", "engine", "引擎开关", "命令列表复用", "跳过已释放列表的冗余 clear。", "LARP_OPT_LIST_REUSE", new string[3] { "", "1", "0" }, new string[3] { "不设置（开）", "开", "关（重启生效）" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("opt_release_held", "engine", "引擎开关", "延迟释放优化", "减少 RELEASING 竞争并用低优先级线程回收已完成的释放。", "LARP_OPT_RELEASE_HELD", new string[3] { "", "1", "0" }, new string[3] { "不设置（开）", "开", "关（重启生效）" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("title_watchdog", "engine", "引擎开关", "关闭游戏 30 秒看门狗", "告诉游戏的 30 秒看门狗退出，长时间卡顿不会被当作崩溃结束（仅 1.0.2.1）。真卡死会一直是卡死。", "LARP_TITLE_WATCHDOG", new string[3] { "", "0", "1" }, new string[3] { "不设置（不干预）", "关闭看门狗", "保持看门狗" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("memory_orphans", "engine", "引擎开关", "释放孤儿缓冲", "实验性：提前释放只被内存读取着色器地址表持有的宿主副本。", "LARP_MEMORY_ORPHANS", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开（实验性）", "关" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("byte_views", "engine", "引擎开关", "字节偏移视图", "关闭后所有缓冲视图按元素而非字节偏移创建（排查 0x887A0005）。", "LARP_BYTE_VIEWS", new string[3] { "", "0", "1" }, new string[3] { "不设置（按支持情况）", "按元素", "按字节偏移" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("no_advisor", "engine", "诊断", "关闭启动提示", "静音启动时的 NVIDIA 着色器堆与 XMP/EXPO 内存速度警告。", "LARP_NO_ADVISOR", new string[3] { "", "1", "0" }, new string[3] { "不设置（开）", "静音", "显示" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("d3d12_dred", "engine", "诊断", "D3D12 DRED", "设备移除时在日志里写明每个列表停在哪条命令；略有 CPU 开销。", "LARP_D3D12_DRED", new string[2] { "", "1" }, new string[2] { "不设置（关）", "开" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("stacks_at_kill", "engine", "诊断", "看门狗结束时打印线程栈", "被 30 秒看门狗结束时打印所有线程栈，便于定位卡在哪里。", "LARP_STACKS_AT_KILL", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }, "", GpuScope.Any, advanced: true));
		list.Add(Text("leave_out", "engine", "诊断", "跳过指定着色器", "逗号分隔的 16 位十六进制着色器哈希，其管线会被跳过。", "LARP_LEAVE_OUT", GpuScope.Any, advanced: true));
		list.Add(Text("custom_env", "engine", "自定义", "自定义 LARP_* 覆盖", "每行一条 KEY=VALUE，只接受 LARP_ 开头的变量；留空表示不设置。", null, GpuScope.Any, advanced: true));
		list.Add(Choice("controls", "game", "输入", "输入模式", "auto：键鼠优先，用了手柄就切手柄；mnk 强制键鼠；pad 关闭原始输入鼠标捕获。", "LARP_CONTROLS", new string[4] { "", "auto", "mnk", "pad" }, new string[4] { "不设置（auto）", "auto（自动）", "mnk（键鼠）", "pad（手柄）" }));
		list.Add(Choice("prompts", "game", "输入", "按键图标风格", "auto：键鼠显示键帽，接了 DualSense 显示 PS 图标，否则 Xbox。", "LARP_PROMPTS", new string[5] { "", "auto", "keys", "xbox", "playstation" }, new string[5] { "不设置（auto）", "auto（自动）", "键帽", "Xbox", "PlayStation" }));
		list.Add(Choice("mouse_camera", "game", "输入", "鼠标视角", "direct 为 1:1 直连鼠标视角；stick 恢复右摇杆模拟。", "LARP_MOUSE_CAMERA", new string[3] { "", "direct", "stick" }, new string[3] { "不设置（direct）", "direct（1:1 直连）", "stick（摇杆模拟）" }));
		list.Add(Number("mouse_sens", "game", "输入", "鼠标灵敏度", "鼠标视角灵敏度倍率。", "LARP_MOUSE_SENS", 0.1, 10.0, "倍", GpuScope.Any, advanced: true));
		list.Add(Number("ads_sens", "game", "输入", "瞄准灵敏度", "开镜瞄准时的灵敏度倍率。", "LARP_ADS_SENS", 0.1, 2.0, "倍", GpuScope.Any, advanced: true));
		list.Add(Choice("mouse_invert_y", "game", "输入", "反转鼠标 Y 轴", "反转垂直鼠标视角。", "LARP_MOUSE_INVERT_Y", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("wheel_scroll_invert", "game", "输入", "反转滚轮切枪", "反转滚轮切换武器/电台的方向。", "LARP_WHEEL_SCROLL_INVERT", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("keyboard_driving", "game", "输入", "键盘驾驶", "W/S 为油门刹车，Shift/Ctrl 倾斜，鼠标左右键为 LB/RB。", "LARP_KEYBOARD_DRIVING", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }));
		list.Add(Choice("vehicle_auto_center", "game", "输入", "载具视角自动回正", "关闭后载具视角停在你松手的位置。", "LARP_VEHICLE_AUTO_CENTER", new string[4] { "", "1", "auto", "0" }, new string[4] { "不设置（开）", "开", "auto（鼠标移动后 1.5 秒再回正）", "关" }));
		list.Add(Choice("ds_triggers", "game", "手柄", "DualSense 自适应扳机", "1 启用自适应扳机；2 固定强反馈测试；3 游戏自带预设演示。", "LARP_DS_TRIGGERS", new string[5] { "", "0", "1", "2", "3" }, new string[5] { "不设置（官方脚本为 1）", "0（关）", "1（自适应扳机）", "2（固定强反馈）", "3（预设演示）" }, "1"));
		list.Add(Text("ds_lightbar", "game", "手柄", "DualSense 灯条颜色", "十六进制 RRGGBB 或 red / amber / magenta / white；留空不覆盖。", "LARP_DS_LIGHTBAR", GpuScope.Any, advanced: true));
		list.Add(Choice("lmb_melee", "game", "输入", "左键近战", "徒步且未持武器时，左键同时按下 X（近战）。", "LARP_LMB_MELEE", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("map_mouse", "game", "输入", "大地图鼠标操作", "点击设路点、拖动平移、滚轮缩放、右键返回。", "LARP_MAP_MOUSE", new string[3] { "", "1", "0" }, new string[3] { "不设置（开）", "开", "关" }, "", GpuScope.Any, advanced: true));
		list.Add(Choice("language", "game", "界面", "界面语言", "LARP 菜单、叠加层与命令行语言。", "LARP_LANGUAGE", new string[11]
		{
			"", "auto", "zh-CN", "zh-TW", "en", "de", "fr", "es", "pl", "pt-BR",
			"tr"
		}, new string[11]
		{
			"不设置（跟随系统）", "自动", "简体中文", "繁体中文", "English", "Deutsch", "Français", "Español", "Polski", "Português (BR)",
			"Türkçe"
		}, "zh-CN"));
		list.Add(Choice("no_mods", "game", "模组", "禁用 mods 目录", "不加载 Larp\\mods 里的 .dll / .asi。", "LARP_NO_MODS", new string[3] { "", "1", "0" }, new string[3] { "不设置（加载）", "不加载 mods", "加载 mods" }));
		list.Add(Choice("trainer_page", "game", "模组", "Z-ROX 共享页", "映射 Z-ROX 修改器用的共享页（与本启动器内置的 Menyoo 无关）。", "LARP_TRAINER", new string[3] { "", "1", "0" }, new string[3] { "不设置（关）", "开", "关" }, "", GpuScope.Any, advanced: true));
		list.Add(Text("host_name", "game", "模组", "宿主文件名", "启动初期让进程主模块以该文件名出现，供只认特定宿主名的 mod 使用。", "LARP_HOST_NAME", GpuScope.Any, advanced: true));
		list.Add(Choice("skip_bink", "game", "画面", "跳过 Bink 影片", "1 跳过只播一次的影片；all 连循环的背景也跳过（菜单背景会变黑）。", "LARP_SKIP_BINK", new string[4] { "", "1", "all", "0" }, new string[4] { "不设置（不跳过）", "跳过一次性影片", "全部跳过", "不跳过" }, "", GpuScope.Any, advanced: true));
		return list;
	}

	public static OptionDef Find(string key)
	{
		if (key == null || !ByKey.TryGetValue(key, out var value))
		{
			return null;
		}
		return value;
	}

	public static IEnumerable<OptionDef> ForPage(string page)
	{
		return All.Where((OptionDef o) => string.Equals(o.Page, page, StringComparison.OrdinalIgnoreCase));
	}

	public static IEnumerable<string> GroupsForPage(string page)
	{
		List<string> list = new List<string>();
		foreach (OptionDef item in ForPage(page))
		{
			if (!list.Contains(item.Group))
			{
				list.Add(item.Group);
			}
		}
		return list;
	}

	public static string PresetTitle(string key)
	{
		if (!(key == "fast"))
		{
			if (key == "safe")
			{
				return "稳妥（关闭实验性优化）";
			}
			return "默认（全部交给 LARP 自动）";
		}
		return "快速（编译更快、消除卡顿）";
	}
}
