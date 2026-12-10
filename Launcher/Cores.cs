using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    // ====================================================================== 内核定义

    /// <summary>一个内核里启动器能替它改的一项设置。</summary>
    internal sealed class CoreOption
    {
        public string Key = string.Empty;
        public string Label = string.Empty;
        public string About = string.Empty;
        public string[] Values = new string[0];
        public string[] Labels = new string[0];

        /// <summary>true = 写环境变量；false = 写这个内核自己的 options.ini。</summary>
        public bool IsEnv;

        /// <summary>环境变量名（IsEnv 时用；为空则用 Key）。</summary>
        public string EnvName = string.Empty;

        /// <summary>布尔型环境变量：只有「开」才写，值固定。</summary>
        public string EnvOnValue = "1";

        /// <summary>值非空时还要额外加的命令行参数名（如 --stream-budget）。</summary>
        public string CliFlag = string.Empty;

        /// <summary>
        /// true = 这个 ini 选项由内核自己的翻译器按它自己的规则翻译（可能决定两个变量、也可能变成命令行开关），
        /// 通用路不要把键名当环境变量名写出去。Nerr v5 的 43 项就是这样。
        /// </summary>
        public bool TranslatedByCore;

        /// <summary>
        /// 这个选项归到哪一页：gfx = 画质与性能，menu = 游戏内菜单，input = 按键设置，launch = 启动参数。
        /// 留空就按变量名 / 键名里的关键词自动归类（见 EffectiveCategory）。
        /// </summary>
        public string Category = string.Empty;

        public const string CatGfx = "gfx";
        public const string CatMenu = "menu";
        public const string CatInput = "input";
        public const string CatLaunch = "launch";

        public string EnvKey { get { return string.IsNullOrEmpty(EnvName) ? Key : EnvName; } }

        /// <summary>显式指定的分类优先；没指定就按名字里的关键词归类。</summary>
        public string EffectiveCategory
        {
            get
            {
                if (!string.IsNullOrEmpty(Category)) return Category;
                return Classify(EnvKey.Length > 0 ? EnvKey : Key);
            }
        }

        private static bool HasWord(string[] tokens, params string[] keys)
        {
            foreach (string k in keys)
                foreach (string t in tokens)
                    if (string.Equals(t, k, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>
        /// 按名字里的词归类。名字都是「前缀_用途_细节」的写法，按下划线切开再比整词，
        /// 不用子串包含，免得 JAXE_ 这种前缀里的字母被误判成某个关键词。
        /// </summary>
        private static string Classify(string name)
        {
            string[] t = (name ?? string.Empty).ToUpperInvariant().Split('_', '-', ' ');

            if (HasWord(t, "BINDING", "BINDINGS", "PAD", "GAMEPAD", "INPUT", "XINPUT", "SDL",
                    "CONTROL", "CONTROLS", "RUMBLE", "VIBRATION", "DEADZONE", "KEY", "KEYS", "MNK"))
                return CatInput;

            if (HasWord(t, "LANG", "MENU", "HUD", "LOCALE", "UI", "OVERLAY"))
                return CatMenu;

            if (HasWord(t, "RESOLUTION", "FRAME", "UPSCALER", "UPSCALING", "SHARPEN", "SHARPENING",
                    "REFLEX", "TEXTURE", "BUDGET", "THREAD", "THREADS", "PRELOAD", "PIPELINE",
                    "COMPILER", "STREAM", "TAA", "AA", "FSR", "DLSS", "XESS", "RAY", "SHADOW",
                    "CONSOLE", "CORES", "PRIORITY", "LATENCY", "REBAR", "HDR", "VSYNC", "TILES",
                    "GUARD", "QUALITY", "DETAIL", "SCALE", "GENERATION"))
                return CatGfx;

            return CatLaunch;
        }
    }

    /// <summary>一个「内核」= 一套能在 Windows 上跑起 GTA VI 的运行时。</summary>
    internal sealed class CoreDef
    {
        public string Id = string.Empty;
        public string Title = string.Empty;
        public string Vendor = string.Empty;
        public string About = string.Empty;
        public string HomeUrl = string.Empty;
        public string License = string.Empty;

        /// <summary>预设更新链接：第一个是主链接，后面是不走代理也能连的备用链接。</summary>
        public string[] UpdateUrls = new string[0];

        public string EnvPrefix = "LARP_";

        /// <summary>运行时主程序相对内核根目录的路径。</summary>
        public string ProgramRel = string.Empty;

        /// <summary>识别用：这些相对路径里任意一个存在，就认为这个目录是这个内核。</summary>
        public string[] Fingerprints = new string[0];

        public string RootMarker = string.Empty;

        /// <summary>启动器能不能越过它自己的启动器、直接起游戏。</summary>
        public bool CanDirectLaunch;

        /// <summary>不能直接起时给用户看的说明。</summary>
        public string LaunchNote = string.Empty;

        public string[] ConfigFiles = new string[0];
        public string DataRel = "data";
        public string CacheRel = "cache";
        public string LogsRel = "logs";

        /// <summary>
        /// 这个内核自己的设置文件（相对内核根目录）。启动器直接读它来生成选项，
        /// 每个内核各读各的 —— 同是 LARP 系，官方 A 卡 / 社区分支 / N 卡 / Mousse / Nerr 的键都不一样，
        /// 切换内核时各读各的文件，互不串。
        /// 留空 = 这个内核没有启动器能替它改的配置文件（只能靠环境变量 / 命令行）。
        /// </summary>
        public string SettingsFile = string.Empty;

        /// <summary>设置文件注释里用来认出「哪个环境变量会盖掉这一项」的前缀。</summary>
        public string SettingsEnvPrefix = string.Empty;

        /// <summary>
        /// 整个设置文件都归到这一页（比如 jaxe 的 bindings.ini 里全是键位，别让分类器把它们撒得到处都是）。
        /// 留空 = 逐项按分类器判断。
        /// </summary>
        public string SettingsPage = string.Empty;

        /// <summary>
        /// 要不要把设置文件里的键自动解析成选项行。
        /// Nerr v5 关掉：它的 44 个键启动器已经有一份从内核界面反编译出来的权威表（带中文说明和取值），
        /// 再自动解析一遍只会在同一页上出现两套重复的项。
        /// </summary>
        public bool SettingsAutoRows = true;

        public List<CoreOption> Options = new List<CoreOption>();

        /// <summary>只能在内核自带菜单里改的项，启动器只做说明。</summary>
        public string[] MenuOnly = new string[0];

        /// <summary>运行时主程序的命令行形态。</summary>
        public string RunVerb = "run";

        /// <summary>run &lt;exe&gt; --execute 之后固定要跟的参数（VIctory Bogdy 是 --console series-x）。</summary>
        public string[] MidArgs = new string[0];

        /// <summary>参数收尾：LARP / jaxe 是「-- -skipToIIS」，ReVIctory 什么都不加。</summary>
        public string[] Tail = { "--", "-skipToIIS" };

        /// <summary>游戏目录 / 缓存 / 数据 / 日志这四个环境变量名。留空就用 EnvPrefix + GAME_DIR 之类。</summary>
        public string GameDirEnv = string.Empty;
        public string CacheDirEnv = string.Empty;
        public string DataDirEnv = string.Empty;
        public string LogsDirEnv = string.Empty;

        /// <summary>
        /// 工作目录（相对内核根）。留空 = 内核根。
        /// Nerr v5 的包整个在 runtime\ 里，它自己的启动器也把工作目录设成 runtime\；
        /// LARP 1.3.0 Mousse 把工作目录设成 bin\。
        /// </summary>
        public string WorkingDirRel = string.Empty;

        /// <summary>
        /// 缓存放在内核目录里的这个相对路径（留空 = 启动器统一的 &lt;启动器根&gt;\cache\&lt;内核ID&gt;\cache）。
        /// Nerr v5 用它：它的缓存目录名有硬性要求（自定义缓存必须叫 Nerr-v5-cache，且不能落在游戏目录里），
        /// 所以沿用它包里的 runtime\cache-v5。
        /// </summary>
        public string CacheDirRel = string.Empty;

        /// <summary>
        /// 不把内核目录里的 cache / logs 搬到启动器统一目录，日志也留在内核自己的 LogsRel 里。
        /// Nerr v5 会往 Root\logs\&lt;模式&gt;-&lt;时间&gt;-&lt;pid&gt; 写会话日志，搬走就没意义了。
        /// </summary>
        public bool KeepCoreDirs;

        /// <summary>
        /// 启动器「启动参数」页上那三个命令行开关（--console / --stream-budget / --card-budget）里，
        /// 哪些是这个内核的主程序真的认的。通用路会重建参数，不声明的话这几个开关对非内置内核就是死的；
        /// 声明了才按启动器自己的设置补回去。内核自己已经用同名开关声明过选项的不用写（不会重复加）。
        /// </summary>
        public string[] CatalogCliFlags = new string[0];
    }

    internal static class CoreRegistry
    {
        public static readonly CoreDef[] BuiltIn = Build();

        private static CoreDef[] Build()
        {
            var list = new List<CoreDef>();

            // ------------------------------------------------------------ LARP（启动器原生）
            var larp = new CoreDef
            {
                Id = "larp",
                Title = "LARP 官方 A 卡分支",
                Vendor = "larpcity/larp",
                About = "启动器自带的官方 A 卡运行时，目录是 core\\larp-amd。" +
                        "官方 N 卡分支、AMD 社区分支、Mousse 汉化版在列表里各占一项，切换内核即可换，不用重装。",
                HomeUrl = "https://github.com/larpcity/larp",
                License = "GPL-3.0-or-later",
                UpdateUrls = new[]
                {
                    "https://api.github.com/repos/larpcity/larp/releases",
                    "https://github.com/larpcity/larp/releases.atom",
                    "https://github.com/larpcity/larp/releases",
                    // 官方 larpcity/larp 在 git.gtahub.st 上没有镜像（查过了，404），所以这里不加备用链接
                    "https://api.github.com/repos/iceboerg00/larp-amd/releases",
                    "https://github.com/iceboerg00/larp-amd/releases.atom",
                    "https://git.gtahub.st/api/v1/repos/github/iceboerg00--larp-amd/releases",
                    "https://git.gtahub.st/github/iceboerg00--larp-amd/releases"
                },
                EnvPrefix = "LARP_",
                ProgramRel = "Larp/bin/larp.exe",
                Fingerprints = new[] { "Larp/bin/larp.exe", "bin/larp.exe", "larp.exe" },
                RootMarker = "Larp/larp-channel.txt",
                CanDirectLaunch = true,
                ConfigFiles = new[] { "Larp/options.ini", "Larp/controls.ini", "Larp/larp-channel.txt" },
                DataRel = "Larp/data",
                CacheRel = "Larp/cache",
                LogsRel = "Larp/logs"
            };
            larp.Options.Add(Env("LARP_FRAME_RATE", "帧率上限", "游戏瞄准的每秒帧数。游戏自己的是 30。",
                new[] { "", "30", "40", "60" }, new[] { "不设置（用游戏自己的）", "30", "40", "60" }));
            larp.Options.Add(Env("LARP_PRELOAD_THREADS", "着色器预载线程", "启动时后台编译着色器用几个线程。",
                new[] { "", "low", "medium", "high", "max" }, new[] { "不设置", "low", "medium", "high", "max" }));
            larp.Options.Add(Env("LARP_PIPELINE_PRELOAD", "启动时预建管线", "游戏拿到控制权之前先建哪些渲染管线。",
                new[] { "", "drawn", "all", "keep" },
                new[] { "不设置", "drawn（只建画过的）", "all（全部建一次，第一次要几分钟）", "keep（全建并常驻内存，10GB+）" }));
            larp.Options.Add(Env("LARP_OWNED", "已拥有的资料片", "商店 ID，逗号分隔。9PN4LLBR8RCH = 终极版升级；9PLVSSH8849X = 复古罪恶都市包。",
                new[] { "", "9PN4LLBR8RCH", "9PLVSSH8849X", "9PN4LLBR8RCH,9PLVSSH8849X" },
                new[] { "不设置", "终极版升级", "复古罪恶都市包", "两个都有" }));
            larp.Options.Add(Env("LARP_VEHICLE_AUTO_CENTER", "驾驶镜头自动回中", "开车时镜头会不会自己摆回车后。",
                new[] { "", "on", "auto", "off" },
                new[] { "不设置（游戏默认 on）", "on（游戏原生：会摆回去）", "auto（鼠标不动 1.5 秒后平滑回中）", "off（永不回中）" }));
            larp.Options.Add(Env("LARP_DSP_PASSTHROUGH", "音频直通", "兼容层算不出的音频变换改成放原声，而不是静音。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            larp.Options.Add(Env("LARP_LOG_DEBUG", "详细计时日志", "在 play.log 里定期写计时报告，用来找是什么拖慢帧率。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            larp.Options.Add(Env("LARP_CARD_TIMES", "显卡分项计时", "额外统计每类绘制花的显卡时间；开着会略慢。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            larp.Options.Add(Env("LARP_TRACY_FINE", "细粒度性能追踪", "给开发者用的更细的追踪输出。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            larp.Options.Add(Env("LARP_STREAMLINE", "DLSS 补帧走 Streamline", "用 NVIDIA Streamline 代替兼容层自己的补帧配速。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            larp.Options.Add(Env("LARP_DLSSG_UNLOCK", "DLSS 多帧生成解锁", "RTX 40 系上放开 3x 及以上的 DLSS 补帧。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            larp.MenuOnly = new[]
            {
                "超分器（DLSS / FSR）及其模式、锐化、补帧、Reflex —— 在游戏里按 F10 改，改了立刻生效并保留到下次",
                "纹理细节、光追质量、阴影质量 —— 同样在 F10",
                "MFG Unlocker 自己的开关 —— F10 > MFG Unlocker；它的菜单是 F6"
            };
            list.Add(larp);

            // ------------------------------------------------------------ LARP · AMD 社区分支（独立运行时）
            // 和内置的 larp 用同一套选项面，但运行时是单独一份，装在 cores\larp-amd-fork。
            // 这样「官方 A 卡 / AMD 社区 / 官方 N 卡」三套运行时可以并存，切换不用重装。
            var larpFork = CloneLarp(larp, "larp-amd-fork");
            larpFork.Title = "LARP · AMD 社区分支";
            larpFork.Vendor = "iceboerg00/larp-amd";
            larpFork.About = "AMD 社区分支的独立运行时（当前 amd-4.6.1）。比官方 A 卡多了 FSR/XeSS 补帧、" +
                             "game_taa、compile_threads、fg_hudless、wave_lanes、audio_reverb、LARP_COMPILER_GUARD、" +
                             "LARP_TILES_AFTER_COPIES。修掉了 FSR 补帧黑闪、页错误设备丢失竞态、超宽屏 Series S 崩溃。" +
                             "和内置的官方 A 卡运行时并存，切换内核即可换，不用重装。";
            larpFork.HomeUrl = "https://github.com/iceboerg00/larp-amd";
            larpFork.UpdateUrls = new[]
            {
                "https://api.github.com/repos/iceboerg00/larp-amd/releases",
                "https://github.com/iceboerg00/larp-amd/releases.atom",
                // git.gtahub.st 上的镜像，GitHub 抽风时用
                "https://git.gtahub.st/api/v1/repos/github/iceboerg00--larp-amd/releases",
                "https://git.gtahub.st/github/iceboerg00--larp-amd/releases",
                "https://github.com/iceboerg00/larp-amd/releases"
            };
            larpFork.ProgramRel = "bin/larp.exe";
            larpFork.Fingerprints = new[] { "bin/larp.exe" };
            larpFork.RootMarker = "BUILD.txt";
            larpFork.ConfigFiles = new[] { "options.ini", "controls.ini", "bindings.ini" };
            larpFork.DataRel = "data";
            larpFork.CacheRel = "cache";
            larpFork.LogsRel = "logs";
            larpFork.Tail = new[] { "--", "-skipToIIS" };
            larpFork.Options.Clear();
            larpFork.Options.AddRange(LarpCommonOptions());
            larpFork.Options.Add(Env("LARP_COMPILER_GUARD", "着色器编译器崩溃保护",
                "AMD 卡上驱动编译着色器崩了不再结束游戏，记日志后跳过那条管线。默认开。",
                new[] { "", "1", "0" }, new[] { "不设置（默认开）", "开", "关" }));
            larpFork.Options.Add(Env("LARP_TILES_AFTER_COPIES", "页错误竞态修复",
                "修页错误设备丢失背后的竞态：显卡队列改瓦片映射前先等拷贝队列。默认开。",
                new[] { "", "1", "0" }, new[] { "不设置（默认开）", "开", "关" }));
            larpFork.Options.Add(Ini("audio_reverb", "繁忙场景爆音", "忙的场景里声音噼啪响时设 off。",
                new[] { "", "on", "off" }, new[] { "不设置", "on", "off" }, null));
            larpFork.Options.Add(Ini("game_taa", "游戏自带抗锯齿", "超分时游戏自己的抗锯齿要不要一起开。",
                new[] { "", "auto", "on", "off" }, new[] { "不设置", "auto（超分时关掉）", "on（保留游戏自己的）", "off" }, null));
            larpFork.Options.Add(Ini("fg_proxy", "FSR 补帧配速", "补帧由谁配速。",
                new[] { "", "off", "on" }, new[] { "不设置（4.6.1 默认 off）", "off（larp 自己配速）", "on（走 AMD 交换链）" }, null));
            larpFork.Options.Add(Ini("xess_fg", "XeSS 补帧", "Intel XeSS 补帧。8 GB 显存卡上会大幅掉帧，默认关。",
                new[] { "", "off", "on" }, new[] { "不设置（默认 off）", "off", "on" }, null));
            larpFork.Options.Add(Ini("compile_threads", "着色器编译线程", "RX 9000 遇到 0x887A0020 时设 fewer。",
                new[] { "", "default", "fewer" }, new[] { "不设置", "default", "fewer（更少线程）" }, null));
            larpFork.Options.Add(Ini("no_live_quads", "Intel Arc 崩溃规避", "Intel Arc 卡上设 all。",
                new[] { "", "all", "off" }, new[] { "不设置", "all", "off" }, null));
            larpFork.MenuOnly = new[]
            {
                "超分器（FSR / XeSS / DLSS）及其模式、锐化、补帧 —— 游戏里按 F10 改",
                "F9 性能面板（含 Anti-Lag 2 状态）",
                "着色器编译线程、显卡等待策略 —— 启动器 → Problems"
            };
            list.Add(larpFork);

            // ------------------------------------------------------------ LARP · 官方 N 卡分支（独立运行时）
            var larpNv = CloneLarp(larp, "larp-nvidia");
            larpNv.Title = "LARP · 官方 N 卡分支";
            larpNv.Vendor = "larpcity/larp";
            larpNv.About = "官方 NVIDIA 分支的独立运行时（当前 v1.2.6-rc.1，基线 v1.2.4）。比 A 卡版多出 " +
                           "fg_backend（ngx / streamline）、reflex、cvv、nvidia_shadow_replace 这些 N 卡专属项。" +
                           "和内置的官方 A 卡运行时并存，切换内核即可换，不用重装。";
            larpNv.HomeUrl = "https://github.com/larpcity/larp/releases";
            larpNv.UpdateUrls = new[]
            {
                "https://api.github.com/repos/larpcity/larp/releases",
                "https://github.com/larpcity/larp/releases.atom",
                "https://github.com/larpcity/larp/releases",
                // 官方 larpcity/larp 在 git.gtahub.st 上没有镜像（查过了，404），所以这里不加备用链接
            };
            larpNv.ProgramRel = "bin/larp.exe";
            larpNv.Fingerprints = new[] { "bin/larp.exe" };
            larpNv.RootMarker = "BUILD.txt";
            larpNv.ConfigFiles = new[] { "options.ini", "controls.ini", "bindings.ini" };
            larpNv.DataRel = "data";
            larpNv.CacheRel = "cache";
            larpNv.LogsRel = "logs";
            larpNv.Tail = new[] { "--", "-skipToIIS" };
            larpNv.Options.Clear();
            larpNv.Options.AddRange(LarpCommonOptions());
            larpNv.Options.Add(Ini("fg_backend", "补帧后端", "N 卡上补帧走哪条路。",
                new[] { "", "ngx", "streamline" }, new[] { "不设置", "ngx（DLSS 官方）", "streamline" }, null));
            larpNv.Options.Add(Ini("reflex", "Reflex 低延迟", "NVIDIA Reflex。",
                new[] { "", "on", "off" }, new[] { "不设置", "on", "off" }, null));
            larpNv.Options.Add(Ini("cvv", "CVV", "N 卡专属项。",
                new[] { "", "on", "off" }, new[] { "不设置", "on", "off" }, null));
            larpNv.Options.Add(Ini("nvidia_shadow_replace", "N 卡阴影替换", "N 卡专属的阴影路径替换。",
                new[] { "", "on", "off" }, new[] { "不设置", "on", "off" }, null));
            larpNv.MenuOnly = new[]
            {
                "超分器（DLSS）及其模式、锐化、补帧、Reflex —— 游戏里按 F10 改",
                "F9 性能面板",
                "崩溃排查：日志里的 advisor 行会提示 larp.exe nv-profile --mb 2048"
            };
            list.Add(larpNv);

            // ------------------------------------------------------------ LARP · 官方 A 卡 Mousse 汉化版（独立运行时）
            // 「LARP+1.3.0+A卡【正式版】Mousse汉化」：包内 bin\larp.exe 是 1.3.0-amd（r2.46），
            // 自带 Menyoo 3.4.1（bin\dxgi.dll 代理 + bin\menyooStuff）、xemfg 多帧生成解锁、truekeys 键鼠配置。
            // 它和内置 larp 不是一回事：工作目录是 bin、options.ini 只认两个键、自带 Menyoo / xemfg / truekeys。
            // 启动仍然走启动器的通用接管（工作目录、参数、目录变量、四个设置页那套 LARP_* 都照旧生效），
            // LarpMousse130 只在里面补它自己那几处：默认模板、truekeys、Menyoo 代理的停放 / 放回。
            var larpMousse = CloneLarp(larp, "larp-amd-mousse");
            larpMousse.Title = "LARP · 官方 A 卡（Mousse 汉化）";
            larpMousse.Vendor = "larpcity/larp · Mousse 汉化 r2.46";
            larpMousse.About = "官方 AMD 分支 v1.3.0-amd 的 Mousse 简体中文整合版：自带 Menyoo 3.4.1、" +
                                "MFG Unlocker（bin\\xemfg）与键鼠 truekeys 配置。整合包原文件是单文件 exe，" +
                                "本启动器已把它内部的运行库解出来，直接调 bin\\larp.exe 起游戏，不需要用它自带的那个界面。";
            larpMousse.HomeUrl = "https://github.com/larpcity/larp/releases/tag/v1.3.0";
            larpMousse.UpdateUrls = new[]
            {
                "https://api.github.com/repos/larpcity/larp/releases",
                "https://github.com/larpcity/larp/releases.atom",
                "https://github.com/larpcity/larp/releases",
                // 官方 larpcity/larp 在 git.gtahub.st 上没有镜像（查过了，404），所以这里不加备用链接
            };
            larpMousse.ProgramRel = "bin/larp.exe";
            larpMousse.Fingerprints = new[] { "bin/larp.exe", "source/BUILD.txt" };
            larpMousse.RootMarker = "source/BUILD.txt";
            larpMousse.CanDirectLaunch = true;
            larpMousse.ConfigFiles = new[]
            {
                "options.ini", "controls.ini", "input-launcher.ini", "truekeys/truekeys.ini",
                "game-dir.txt", "pipeline-wait-amd.txt", "fsr-frame-generation-amd.txt",
                "bin/menyooStuff/menyooConfig.ini"
            };
            larpMousse.DataRel = "data";
            larpMousse.CacheRel = "cache";
            larpMousse.LogsRel = "logs";
            larpMousse.Tail = new[] { "--", "-skipToIIS" };
            // 1.3.0 的 Mousse 把工作目录设成 bin\（它自己的启动器就是这么起的）。
            larpMousse.WorkingDirRel = "bin";
            // options.ini 里只有它自己声明的那两个键，自动解析只会重复一遍（1.3.0 也不认别的键）。
            larpMousse.SettingsAutoRows = false;
            // 1.3.0 的 larp.exe run 认 --console / --stream-budget / --card-budget（对着它自己的 run --help 核过）。
            // stream_budget 上面已经声明成它自己的选项了；这里补的是启动器「启动参数」页上的主机档位和卡侧预算，
            // 不补的话通用路重建参数会把这两个开关丢掉。
            larpMousse.CatalogCliFlags = new[] { "--console", "--card-budget" };
            larpMousse.Options.Clear();
            // 启动器那套 LARP_* 开关照旧可用（EnvPrefix 是 LARP_，通用路不会清它们）。
            larpMousse.Options.AddRange(LarpCommonOptions());
            // 这四个变量 1.3.0 的 larp.exe 里根本没有（对着它自己的 exe 核过），留着只会在页面上摆几个没用的开关：
            // 管线预建它用 LARP_PIPELINE_WAIT_MS 那套，音频直通 / 详细计时日志是旧分支的，多帧生成解锁它自带 xemfg。
            larpMousse.Options.RemoveAll(o =>
                string.Equals(o.EnvKey, "LARP_PIPELINE_PRELOAD", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(o.EnvKey, "LARP_DSP_PASSTHROUGH", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(o.EnvKey, "LARP_LOG_DEBUG", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(o.EnvKey, "LARP_DLSSG_UNLOCK", StringComparison.OrdinalIgnoreCase));
            // 1.3.0 自己会读 options.ini，而且只认这两个键（wave_lanes 被忽略），写别的键内核会直接报错。
            // 通用路按 EnvName / CliFlag 直接翻译，不用补丁。
            larpMousse.Options.Add(Ini("frame_rate", "初始帧率上限（1.3.0）", "进游戏时的帧率上限（LARP_INITIAL_FRAME_RATE）。只能在 30 / 40 / 60 里选。",
                new[] { "30", "40", "60" }, new[] { "30", "40", "60" }, "LARP_INITIAL_FRAME_RATE"));
            larpMousse.Options.Add(Ini("stream_budget", "流送预算（1.3.0）", "限制纹理和几何资源占用的内存。default = 跟随游戏。",
                new[] { "default", "2048", "3072", "4096", "5120", "6144", "8192" },
                new[] { "default（跟随游戏）", "2048 MB", "3072 MB", "4096 MB", "5120 MB", "6144 MB", "8192 MB" },
                null, "--stream-budget"));
            // Mousse 自己的界面里每次启动都要重新勾的三个开关，这里勾一次就记住；
            // 补丁（LarpMousse130.PostPlan）负责把它们变成 truekeys 配置和 Menyoo 代理的停放 / 放回。
            larpMousse.Options.Add(Env("LARP_TRUEKEYS", "键鼠（Night truekeys）", "开：游戏按内核里 truekeys\\ 的键位走键盘鼠标；关：走手柄，键盘只保留布局转换。",
                new[] { "", "1" }, new[] { "手柄", "键鼠" }));
            larpMousse.Options.Add(Env("MENYOO_DX12", "挂内置 Menyoo 修改器", "开：启动时把 bin\\dxgi.dll 代理放回原位并写 MENYOO_DX12=1；关：把代理停放到 menyoo-parked\\，避免 larp.exe 加载到它。呼出键在 bin\\menyooStuff\\menyooConfig.ini 的 open_key。　注意：这份是内核自带的 3.4.1；模组库里的 mods\\MenyooDX12.dll 也在启用时，同一局会挂两份 Menyoo，想用自带的这份就到「模组」页把 Menyoo 停用。",
                new[] { "", "1" }, new[] { "不挂", "挂上" }));
            larpMousse.Options.Add(Env("LARP_PIPELINE_WAIT_MS", "管线等待", "8 ms 是实验值，可尝试缓解进入新区域时的编译卡顿；不设置就是默认等待。",
                new[] { "", "8" }, new[] { "默认等待", "8 ms（实验）" }));
            larpMousse.Options.Add(Env("LARP_FSR_FG_VERSION", "FSR 帧生成版本", "不设置就用驱动默认；3.1 强制用 FSR 3.1 帧生成。",
                new[] { "", "3.1" }, new[] { "自动（驱动默认）", "FSR 3.1" }));
            larpMousse.MenuOnly = new[]
            {
                "超分器（FSR / XeSS / DLSS）及其模式、锐化、补帧 —— 游戏里按 F10 改",
                "F9 性能监控；多帧生成解锁是它自带的那套（bin\\xemfg，菜单键在 bin\\RTX40MFG-UI.ini 的 ToggleKey）",
                "键鼠 truekeys 的逐项键位和鼠标灵敏度在内核的 truekeys\\truekeys.ini 里（按键设置页改的是 controls.ini 那份键盘布局转换）"
            };
            list.Add(larpMousse);

            // ------------------------------------------------------------ Nerr / larp-nerellic（v5 · Mousse 汉化）
            // 内置的 Nerr 一直是 Mousse 汉化版，不是原版：v5 的目录结构和启动方式都和 v3 不同
            //（runtime\ 包、runtime\options.ini 的 44 项要翻译成 LARP_* 环境变量、工作目录是 runtime\）。
            var nerr = new CoreDef
            {
                Id = "nerr",
                Title = "Nerr",
                Vendor = "CNF 的 larp + larp-nerellic · Mousse 汉化 v5（2026.12.09-r5）",
                About = "CNF 的 larp 分支，Mousse 简体中文版第 5 版：自带 Kerosene 改菜单、MFG Unlocker、" +
                        "原生键鼠（native-truekeys）、PS5 手柄震感、第一人称（F8）、HDR 调节菜单（RenoDX）、超宽屏。" +
                        "它的启动器会清掉所有继承来的 LARP_ 环境变量，所以启动器直接调 runtime\\bin\\larp.exe 越过它的界面，" +
                        "并把它 options.ini 里的每一项按它自己的规则翻译成环境变量。",
                HomeUrl = "https://bbs.3dmgame.com/thread-6726023-1-1.html",
                License = "GPL-3.0-or-later",
                // 内置 Nerr 只能是这个 Mousse 汉化版：git.gtahub.st 上那份是原版 v2.0 源码包，
                // 拿它「更新」会把汉化版换掉，所以这里不给任何自动更新源。
                UpdateUrls = new string[0],
                EnvPrefix = "LARP_",
                ProgramRel = "runtime/bin/larp.exe",
                Fingerprints = new[] { "runtime/bin/larp.exe", "runtime/options.ini", "Nerr r5.exe" },
                RootMarker = "runtime/options.ini",
                CanDirectLaunch = true,
                ConfigFiles = new[]
                {
                    "runtime/options.ini", "runtime/game-dir.txt", "runtime/controls.ini",
                    "runtime/data/7952987A/settings.ini", "runtime/bin/native-truekeys/truekeys.ini",
                    "runtime/bin/menyooStuff/menyooConfig.ini"
                },
                DataRel = "runtime/data",
                CacheRel = "runtime/cache-v5",
                LogsRel = "logs",
                // v5 的包整个在 runtime\ 里，它自己的启动器也把工作目录设成 runtime\；
                // 缓存沿用它包里的 runtime\cache-v5（它的缓存目录名有硬性要求，不能落在游戏目录里）；
                // 会话日志它自己写在 Root\logs\ 下，不搬走。
                WorkingDirRel = "runtime",
                CacheDirRel = "runtime/cache-v5",
                KeepCoreDirs = true,
                SettingsAutoRows = false,
                // v5 的 larp.exe run 认 --console / --stream-budget / --card-budget（对着它自己的 run --help 核过）。
                // 前两个由它自己的 console_model / stream_budget 翻译（见 NerrV5.PostPlan），这里只补卡侧预算。
                CatalogCliFlags = new[] { "--card-budget" }
            };
            // 43 项启动选项直接从反编译出来的权威表生成（带中文说明和取值）。
            // 不给 EnvName / CliFlag：v5 的翻译规则是复合的（一个选项可能决定两个变量、
            // 取值还要先过它自己的校验表），统一交给 NerrV5.PostPlan 按它自己的规则翻译。
            foreach (NerrLaunchOption option in NerrV5.LaunchOptions)
            {
                nerr.Options.Add(new CoreOption
                {
                    Key = option.Key,
                    Label = option.Label,
                    About = option.About,
                    Values = option.Values,
                    Labels = option.Labels,
                    IsEnv = false,
                    Category = option.Category,
                    TranslatedByCore = true
                });
            }
            nerr.MenuOnly = new[]
            {
                "超分器（DLSS / FSR）模式、锐化、补帧、Reflex、135 项引擎设置 —— 游戏里按 F10 改（启动器在「游戏内菜单」页也能改）",
                "Kerosene 改菜单 —— 默认关闭，在它自己的菜单里开",
                "F9 / F3 = 性能监控；F8 = 第一 / 第三人称；F5 = Menyoo；Home = HDR 调节菜单（要先开 Windows HDR）",
                "Shift + F10 = 临时切换 Night 键鼠接管；Z + Esc = 电影镜头",
                "多帧生成解锁要自己放 runtime\\bin\\mfg\\mfgunlocker.dll（包里没有），并保持 Streamline 完整"
            };
            list.Add(nerr);

            // ------------------------------------------------------------ Doomsday
            var doom = new CoreDef
            {
                Id = "doomsday",
                Title = "Doomsday",
                Vendor = "Doomsday（Rust 写的兼容层）",
                About = "和 LARP 完全不同的另一套运行时：它用 DOOMSDAY_ 前缀的环境变量，主程序是 bin\\doomsday.exe，" +
                        "参数是 run <游戏exe> --execute -- -skipToIIS，着色器编译是 pipelines compile。" +
                        "本启动器可以直接调它的主程序起游戏，不需要它自带的 doomsday-launcher.exe 和 launch.ps1。",
                HomeUrl = "",
                License = "见包内 licenses/",
                UpdateUrls = new string[0],
                EnvPrefix = "DOOMSDAY_",
                ProgramRel = "bin/doomsday.exe",
                Fingerprints = new[] { "bin/doomsday.exe", "doomsday-launcher.exe", "scripts/launch.ps1" },
                RootMarker = "doomsday-launcher.exe",
                CanDirectLaunch = true,
                ConfigFiles = new[] { "doomsday.toml", "bindings.ini" },
                DataRel = "data",
                CacheRel = "cache",
                LogsRel = "logs"
            };
            doom.Options.Add(Env("DOOMSDAY_RESOLUTION", "输出分辨率", "不设置就沿用游戏 settings.ini 里的分辨率。",
                new[] { "", "3840x2160", "2560x1440", "1920x1080", "1664x936", "1280x720" },
                new[] { "不设置（用游戏自己的）", "3840x2160", "2560x1440", "1920x1080", "1664x936", "1280x720" }));
            doom.Options.Add(Env("DOOMSDAY_OWNED", "已拥有的资料片", "商店 ID，逗号分隔。9PN4LLBR8RCH = 终极版升级；9PLVSSH8849X = 复古罪恶都市包。",
                new[] { "", "9PN4LLBR8RCH", "9PLVSSH8849X", "9PN4LLBR8RCH,9PLVSSH8849X" },
                new[] { "不设置", "终极版升级", "复古罪恶都市包", "两个都有" }));
            doom.Options.Add(Env("DOOMSDAY_MNK_BINDINGS", "键鼠绑定文件", "把键鼠当手柄用时读的绑定表；不给就用固定键盘表。",
                new[] { "", "{root}/bindings.ini" }, new[] { "不设置", "用内核目录里的 bindings.ini" }));
            doom.Options.Add(Env("DOOMSDAY_CAPTURE", "截图目录", "游戏会把 2 的幂次帧号的画面存进去（长会话约 20 张）。",
                new[] { "", "{logs}/captures" }, new[] { "不设置", "存到日志目录下的 captures/" }));
            doom.Options.Add(Env("DOOMSDAY_CAPTURE_WORLD", "连世界帧一起截", "额外保存世界最初几帧，之后每 N 帧一张（游戏停在菜单时会截几百张）。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            // 下面这些的取值、名称和说明都是从 bin\doomsday.exe 与 doomsday-launcher.exe 自己的选项表里读出来的，
            // 不是猜的：主程序里每个选项都带着「键名 + 标题 + 说明 + 取值表」，校验失败时还会打印合法取值。
            doom.Options.Add(Env("DOOMSDAY_FRAME_RATE", "帧率上限", "游戏瞄准的每秒帧数；不设置就用游戏自己的 30。",
                new[] { "", "30", "40", "60" }, new[] { "不设置（用游戏自己的）", "30", "40", "60" }));
            doom.Options.Add(Env("DOOMSDAY_UPSCALER", "超分器", "谁来放大画面：NVIDIA DLSS 或 AMD FSR（支持的 A 卡上用 FSR 4，否则 FSR 3.1）。不设置就用游戏自带的，画面按输出尺寸的三分之二渲染。",
                new[] { "", "dlss", "fsr" }, new[] { "不设置（用游戏自带的）", "DLSS", "FSR" }));
            doom.Options.Add(Env("DOOMSDAY_UPSCALER_SCALE", "超分档位", "超分时每边按输出尺寸的多少渲染：quality 0.667、balanced 0.58、performance 0.5、ultra performance 0.333。",
                new[] { "", "quality", "balanced", "performance", "ultra performance" },
                new[] { "不设置", "quality（0.667）", "balanced（0.58）", "performance（0.5）", "ultra performance（0.333）" }));
            doom.Options.Add(Env("DOOMSDAY_SHARPENING", "超分锐化", "放大后的画面锐化强度。FSR 用 FSR 自带的，DLSS 用 NVIDIA Image Scaling，游戏自带超分时没有锐化。",
                new[] { "", "0.1", "0.2", "0.3", "0.4", "0.6", "0.7", "0.8", "0.9", "1" },
                new[] { "不设置", "0.1", "0.2", "0.3", "0.4", "0.6", "0.7", "0.8", "0.9", "1" }));
            doom.Options.Add(Env("DOOMSDAY_FRAME_GENERATION", "补帧倍数", "每个游戏帧之间插几张：2x / 3x / 4x（FSR 只会插一张）。必须先选超分器。",
                new[] { "", "2x", "3x", "4x" }, new[] { "不设置", "2x", "3x", "4x" }));
            doom.Options.Add(Env("DOOMSDAY_REFLEX", "NVIDIA Reflex", "让驱动把每个游戏帧尽量晚地开始算，手柄操作更早出现在画面上。boost 还会把显卡钉在最高频率。只有 N 卡有效。",
                new[] { "", "on", "boost" }, new[] { "不设置", "on", "boost（同时钉最高频率）" }));
            doom.Options.Add(Env("DOOMSDAY_TEXTURE_DETAIL", "纹理细节", "流式纹理比游戏要求的粗一到两档，每降一档大约省掉最近处纹理四分之三的显存。显存吃紧（面板 VRAM 那一行）时用。",
                new[] { "", "1 level down", "2 levels down" },
                new[] { "不设置", "降一档", "降两档" }));
            doom.Options.Add(Env("DOOMSDAY_CORES", "线程摆位", "游戏线程绑到哪些 CPU 核：fast（最快的那些核）、title（按游戏自己的要求）、free（不绑）。",
                new[] { "", "fast", "title", "free" }, new[] { "不设置（等同 fast）", "fast（最快的核）", "title（按游戏要求）", "free（不绑）" }));
            doom.Options.Add(Env("DOOMSDAY_PRIORITY_BOOST", "进程优先级提升", "pass = 不提升；keep = 保持提升。",
                new[] { "", "pass", "keep" }, new[] { "不设置（等同 keep）", "pass（不提升）", "keep（保持提升）" }));
            doom.MenuOnly = new[]
            {
                "渲染比例（标题自带，1/1 到 29/30）—— 只能在游戏里按 F10 改",
                "补帧后端（DLSS / FSR）—— 包里查不到它接受的取值，只能在游戏里按 F10 改",
                "Streamline 2.14.16、Agility SDK（D3D12）—— 换成 bin\\D3D12 里的版本",
                "着色器编译 —— 启动器的「离线翻译」会调 pipelines compile；列出管线是 --list-pipelines"
            };
            list.Add(doom);

            // ------------------------------------------------------------ Doomsday · NVIDIA / AMD 两个构建
            // 用户手动提供的 doomsday-0.7.1-nvidia.zip / -amd.zip：两套运行时各自独立，装在
            // cores\doomsday-nvidia 与 cores\doomsday-amd，选项面和上面的 doomsday 完全一样。
            var doomNv = new CoreDef
            {
                Id = "doomsday-nvidia",
                Title = "Doomsday · NVIDIA 构建",
                Vendor = "Doomsday（Rust 写的兼容层）",
                About = "Doomsday 0.7.1 的 NVIDIA 构建。包内自带 bin\\dlss 与 bin\\streamline，" +
                        "本启动器直接调 bin\\doomsday.exe 起游戏，不需要它自带的 doomsday-launcher.exe 和 launch.ps1。",
                HomeUrl = "",
                License = "见包内 licenses/",
                UpdateUrls = new string[0],
                EnvPrefix = "DOOMSDAY_",
                ProgramRel = "bin/doomsday.exe",
                Fingerprints = new[] { "bin/doomsday.exe", "doomsday-launcher.exe", "scripts/launch.ps1" },
                RootMarker = "doomsday-launcher.exe",
                CanDirectLaunch = true,
                ConfigFiles = new[] { "doomsday.toml", "bindings.ini" },
                DataRel = "data",
                CacheRel = "cache",
                LogsRel = "logs"
            };
            doomNv.Options.AddRange(doom.Options);
            doomNv.MenuOnly = doom.MenuOnly;
            list.Add(doomNv);

            var doomAmd = new CoreDef
            {
                Id = "doomsday-amd",
                Title = "Doomsday · AMD 构建",
                Vendor = "Doomsday（Rust 写的兼容层）",
                About = "Doomsday 0.7.1 的 AMD 构建。包内自带 bin\\fsr，" +
                        "本启动器直接调 bin\\doomsday.exe 起游戏，不需要它自带的 doomsday-launcher.exe 和 launch.ps1。",
                HomeUrl = "",
                License = "见包内 licenses/",
                UpdateUrls = new string[0],
                EnvPrefix = "DOOMSDAY_",
                ProgramRel = "bin/doomsday.exe",
                Fingerprints = new[] { "bin/doomsday.exe", "doomsday-launcher.exe", "scripts/launch.ps1" },
                RootMarker = "doomsday-launcher.exe",
                CanDirectLaunch = true,
                ConfigFiles = new[] { "doomsday.toml", "bindings.ini" },
                DataRel = "data",
                CacheRel = "cache",
                LogsRel = "logs"
            };
            doomAmd.Options.AddRange(doom.Options);
            doomAmd.MenuOnly = doom.MenuOnly;
            list.Add(doomAmd);

            // ------------------------------------------------------------ jaxe
            var jaxe = new CoreDef
            {
                Id = "jaxe",
                Title = "jaxe",
                Vendor = "MrEikka",
                About = "带 AMD 和 NVIDIA 两种构建的 PC 运行时（2026-12 起官方已出 N 卡 build）。" +
                        "自带 Intel XeSS、AMD FidelityFX、OptiScaler、MFGUnlocker 和社区超宽 mod。" +
                        "它自己的 jaxe.ps1 启动器只是把设置翻译成 JAXE_* 环境变量，然后调 bin\\jaxe.exe，" +
                        "命令行和 LARP 完全一样（run <游戏exe> --execute … -- -skipToIIS），所以本启动器可以越过它直接起游戏。",
                HomeUrl = "https://git.gtahub.st/MrEikka/jaxe",
                License = "GPL-3.0-or-later（改动过的 GPL-3.0 代码；XeSS / FidelityFX / OptiScaler 各自保留原许可）",
                UpdateUrls = new[]
                {
                    "https://git.gtahub.st/api/v1/repos/MrEikka/jaxe/releases",
                    "https://git.gtahub.st/MrEikka/jaxe/releases"
                },
                EnvPrefix = "JAXE_",
                ProgramRel = "bin/jaxe.exe",
                Fingerprints = new[] { "bin/jaxe.exe", ".jaxe-root", "jaxe Launcher.cmd", "apps/jaxe", "bindings.ini" },
                RootMarker = ".jaxe-root",
                CanDirectLaunch = true,
                ConfigFiles = new[] { "jaxe.ini", "bindings.ini" },
                DataRel = "data",
                CacheRel = "cache",
                LogsRel = "logs"
            };
            jaxe.Options.Add(Env("JAXE_FRAME_RATE", "帧率上限", "0 = 不限。Low end 档会自动压到 40。",
                new[] { "", "0", "30", "40", "60" }, new[] { "不设置（用游戏自己的）", "不限", "30", "40", "60" }));
            jaxe.Options.Add(Env("JAXE_RESOLUTION", "输出分辨率", "渲染分辨率，超分之前的那个。",
                new[] { "", "1920x1080", "2560x1440", "1664x936", "1280x720", "3840x2160" },
                new[] { "不设置（用游戏自己的）", "1920x1080", "2560x1440", "1664x936", "1280x720", "3840x2160" }));
            jaxe.Options.Add(Env("JAXE_UPSCALER", "超分器", "fsr / xess / 关。",
                new[] { "", "fsr", "xess", "off" }, new[] { "不设置", "FSR", "XeSS", "关" }));
            jaxe.Options.Add(Env("JAXE_UPSCALER_SCALE", "超分比例", "1.0 = 原生，越小越快。",
                new[] { "", "1.0", "0.6667", "0.58", "0.5" },
                new[] { "不设置", "1.0 原生", "0.6667 Quality", "0.58 Balanced", "0.5 Performance" }));
            jaxe.Options.Add(Env("JAXE_FRAME_GENERATION", "补帧倍数", "2x / 3x / 4x。",
                new[] { "", "2x", "3x", "4x" }, new[] { "不设置", "2x", "3x", "4x" }));
            jaxe.Options.Add(Env("JAXE_FRAME_GENERATOR", "补帧后端", "fsr 或 dlss。",
                new[] { "", "fsr", "dlss" }, new[] { "不设置", "FSR", "DLSS" }));
            jaxe.Options.Add(Env("JAXE_FSR_FG_VERSION", "FSR 补帧版本", "RDNA4（RX 9000）才能用 4.x，其它卡强制 3.1。",
                new[] { "", "3.1", "4.x" }, new[] { "不设置", "3.1", "4.x（仅 RX 9000）" }));
            jaxe.Options.Add(Env("JAXE_DISPLAY_MODE", "显示模式", "无边框 / 窗口 / 全屏。",
                new[] { "", "borderless", "windowed", "fullscreen" },
                new[] { "不设置", "无边框", "窗口", "全屏" }));
            jaxe.Options.Add(Env("JAXE_PROMPTS", "按键提示图标", "和 LARP_PROMPTS 是同一个概念：键盘 ↔ 手柄图标。",
                new[] { "", "auto", "kbm", "pad" }, new[] { "不设置", "auto（启动时选一次）", "键鼠", "手柄" }));
            jaxe.Options.Add(Env("JAXE_HDR", "HDR", "打开 HDR 输出。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            jaxe.Options.Add(Env("JAXE_ANTILAG2", "Anti-Lag 2", "AMD Anti-Lag 2。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            jaxe.Options.Add(Env("JAXE_REFLEX", "Reflex", "N 卡低延迟。",
                new[] { "", "off" }, new[] { "不设置", "关" }));
            jaxe.Options.Add(Env("JAXE_DOF", "景深", "景深效果开关。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            jaxe.Options.Add(Env("JAXE_VIGNETTE", "暗角", "画面暗角开关。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            jaxe.Options.Add(Env("JAXE_PERF_OVERLAY", "性能叠层", "屏幕上显示帧时间等性能数据。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            jaxe.Options.Add(Env("JAXE_PRELOAD_THREADS", "着色器预载线程", "启动时后台编译着色器用几个线程。",
                new[] { "", "low", "medium", "high", "max" }, new[] { "不设置", "low", "medium", "high", "max" }));
            jaxe.MenuOnly = new[]
            {
                "jaxe.ini 里的 15 项 D_* 画质细节（纹理 / LOD / 草地 / 阴影 / 反射 / 全局光照 / 体积光 / 粒子 / 头发显存 / 光追阴影 / 运动模糊 / 锐化）—— 在它自己的启动器里改",
                "社区超宽 mod（从 VI-Ultrawide 拉 dxgi.dll）—— 在它自己的启动器里勾",
                "硬件分档（显存 <12GB 或内存 <24GB 或笔记本卡 → Low end + 40fps 上限）—— 它自动判断",
                "改菜单 —— 它自带"
            };
            list.Add(jaxe);

            // ------------------------------------------------------------ ReVIctory
            var rev = new CoreDef
            {
                Id = "revictory",
                Title = "ReVIctory / ReVIctory-ZH",
                Vendor = "ReTerryDavis（Marvisak/VIctory 的分支）",
                About = "VIctory 的 Windows 分支，面向 AMD RDNA 4（RX 9070 XT），加 VICTORY_NVIDIA=1 也能在 N 卡上跑。" +
                        "单文件 victory.exe + 无边框 GUI 启动器，内置 FidelityFX 2.4.0（FSR 4.1.2/3.1）和无 HUD 补帧 4.0.2、Streamline 2.14.1，" +
                        "手柄 LB + 十字键右开 Tactical Slate 菜单，F5 实时切换 DXR 1.1。" +
                        "它自带的 scripts\\play.ps1 最后也是调 victory run <游戏exe> --execute，所以本启动器可以越过它直接起游戏。\r\n" +
                        "注意：它的目标卡是 RDNA 4，你的 RX 6900 XT 是 RDNA 2，可能不在最佳范围。",
                HomeUrl = "https://github.com/ReTerryDavis/ReVIctory",
                License = "GPL-3.0-or-later",
                UpdateUrls = new[]
                {
                    "https://api.github.com/repos/ReTerryDavis/ReVIctory/releases",
                    "https://github.com/ReTerryDavis/ReVIctory/releases.atom",
                    // git.gtahub.st 上的镜像，GitHub 抽风时用
                    "https://git.gtahub.st/api/v1/repos/github/ReTerryDavis--ReVIctory/releases",
                    "https://git.gtahub.st/github/ReTerryDavis--ReVIctory/releases",
                    "https://github.com/ReTerryDavis/ReVIctory/releases"
                },
                EnvPrefix = "VICTORY_",
                ProgramRel = "victory.exe",
                Fingerprints = new[] { "victory.exe", "ReVIctory.exe" },
                RootMarker = ".victory-root",
                CanDirectLaunch = true,
                // victory run <exe> --execute 后面不加任何收尾参数
                Tail = new string[0],
                ConfigFiles = new[] { "victory.toml" },
                DataRel = "data",
                CacheRel = "cache",
                LogsRel = "logs"
            };
            rev.Options.Add(Env("VICTORY_NVIDIA", "按 N 卡方式运行", "在 NVIDIA 显卡上跑时打开（Wave32 路径）。你是 A 卡，保持不设置。",
                new[] { "", "1" }, new[] { "不设置（A 卡默认）", "开（N 卡）" }));
            rev.Options.Add(Env("VICTORY_FSR_VERSION", "FSR 版本", "内置 FidelityFX 2.4.0。",
                new[] { "", "3.1", "4.1.2" }, new[] { "不设置", "3.1", "4.1.2" }));
            rev.Options.Add(Env("VICTORY_FRAMEGEN_VERSION", "补帧版本", "无 HUD 补帧。",
                new[] { "", "4.0.2" }, new[] { "不设置", "4.0.2" }));
            rev.Options.Add(Env("VICTORY_FSR_FRAMEGEN", "FSR 补帧", "打开 FSR 补帧。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            rev.Options.Add(Env("VICTORY_DLSS", "DLSS", "打开 DLSS 超分。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            rev.Options.Add(Env("VICTORY_DLSS_FRAMEGEN", "DLSS 补帧", "打开 DLSS 补帧。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            rev.Options.Add(Env("VICTORY_HW_RT", "硬件光追", "DXR 1.1（游戏里也可以按 F5 实时切）。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            rev.Options.Add(Env("VICTORY_RT_PRESET", "光追预设", "光追画质档。",
                new[] { "", "low", "medium", "high", "ultra" },
                new[] { "不设置", "low", "medium", "high", "ultra" }));
            rev.Options.Add(Env("VICTORY_BORDERLESS", "无边框窗口", "无边框全屏。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            rev.Options.Add(Env("VICTORY_SKIP_BINK", "跳过开场动画", "跳过 Bink 动画，直接进游戏。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            rev.Options.Add(Env("VICTORY_DUALSENSE", "DualSense 手柄", "用 PS5 手柄的原生输入。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            rev.Options.Add(Env("VICTORY_DUALSHOCK", "DualShock 手柄", "用 PS4 手柄的原生输入。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            rev.Options.Add(Env("VICTORY_LOD_SCALE", "LOD 缩放", "模型细节距离倍数，越大越费显卡。",
                new[] { "", "0.5", "0.75", "1.0", "1.25", "1.5" },
                new[] { "不设置", "0.5", "0.75", "1.0", "1.25", "1.5" }));
            rev.Options.Add(Env("VICTORY_TITLE_QUALITY", "标题画面画质", "标题画面的渲染档。",
                new[] { "", "low", "medium", "high" }, new[] { "不设置", "low", "medium", "high" }));
            rev.Options.Add(Env("VICTORY_FRAME_INTERVAL_MS", "帧间隔（毫秒）", "强制帧间隔，0 = 不干预。",
                new[] { "", "0", "8.33", "16.67", "33.33" },
                new[] { "不设置", "0（不干预）", "8.33（120fps）", "16.67（60fps）", "33.33（30fps）" }));
            rev.MenuOnly = new[]
            {
                "着色器包预热（victory warm / warm --used）—— 它自己的 play.ps1 默认会先跑一次，本启动器直接起时不跑",
                "Tactical Slate 改菜单 —— 手柄 LB + 十字键右",
                "DXR 1.1 实时开关 —— F5",
                "退出码诊断（0xC0000409 fast fail / 0x887A0005 设备丢失 等）—— 看它的日志",
                "路径必须在仓库外，否则它会拒绝运行 —— 本启动器把缓存/数据目录指到内核目录下了"
            };
            list.Add(rev);

            // ------------------------------------------------------------ ReVIctory-ZH（remembering7896 的汉化分支）
            var revzh = new CoreDef
            {
                Id = "revictory-zh",
                Title = "ReVIctory-ZH（汉化版）",
                Vendor = "remembering7896（ReTerryDavis/ReVIctory 的汉化分支）",
                About = "ReVIctory 的中文版，界面和提示都汉化了。作者更新比原版慢一点，所以两个都装上、原版有新版就先用原版更稳。" +
                        "启动方式和原版完全一样：victory run <游戏exe> --execute，本启动器同样可以越过它自带的启动器直接起游戏。",
                HomeUrl = "https://github.com/remembering7896/ReVIctory-ZH",
                License = "GPL-3.0-or-later",
                UpdateUrls = new[]
                {
                    "https://api.github.com/repos/remembering7896/ReVIctory-ZH/releases",
                    "https://github.com/remembering7896/ReVIctory-ZH/releases.atom",
                    "https://github.com/remembering7896/ReVIctory-ZH/releases",
                    // 这个汉化仓库在 git.gtahub.st 上没有镜像（查过了，404），所以这里不加备用链接
                },
                EnvPrefix = "VICTORY_",
                ProgramRel = "victory.exe",
                Fingerprints = new[] { "victory.exe", "ReVIctory.exe" },
                RootMarker = ".victory-root",
                CanDirectLaunch = true,
                Tail = new string[0],
                ConfigFiles = new[] { "victory.toml" },
                DataRel = "data",
                CacheRel = "cache",
                LogsRel = "logs"
            };
            foreach (CoreOption o in rev.Options) revzh.Options.Add(o);
            revzh.MenuOnly = rev.MenuOnly;
            list.Add(revzh);

            // ------------------------------------------------------------ victory-bogdy（ByBogdy）
            var bogdy = new CoreDef
            {
                Id = "victory-bogdy",
                Title = "victory-bogdy（BY BOGDY 6 PC EDITION）",
                Vendor = "ByBogdy",
                About = "把开源的 VIctory 控制台运行时移植到 Windows x64、专门针对 AMD Ryzen + Radeon 的实验性兼容层。" +
                        "引擎级环境变量是 BOGDY_*，游戏级是 VICTORY_*。命令行是 " +
                        "victory-amd.exe run <游戏exe> --execute --console series-x -- -skipToIIS。" +
                        "包内自带 scripts\\PLAY_AMD.ps1 / PREPARE_AMD.ps1 / INSTALL_AMD_FSR.ps1 和 build-info.json，" +
                        "启动器直接调 victory-amd.exe，不需要它自带的 VIctory-Bogdy-Launcher.exe。",
                HomeUrl = "https://github.com/ByBogdy/victory-bogdy",
                License = "GPL-3.0-or-later",
                UpdateUrls = new[]
                {
                    "https://api.github.com/repos/ByBogdy/victory-bogdy/releases",
                    "https://github.com/ByBogdy/victory-bogdy/releases.atom",
                    // git.gtahub.st 上的镜像，GitHub 抽风时用
                    "https://git.gtahub.st/api/v1/repos/github/ByBogdy--victory-bogdy/releases",
                    "https://git.gtahub.st/github/ByBogdy--victory-bogdy/releases",
                    "https://github.com/ByBogdy/victory-bogdy/releases"
                },
                EnvPrefix = "BOGDY_",
                ProgramRel = "victory-amd.exe",
                Fingerprints = new[]
                {
                    "victory-amd.exe", "build-info.json", "scripts/PLAY_AMD.ps1",
                    "scripts/PREPARE_AMD.ps1", "PLAY_AMD.cmd"
                },
                RootMarker = "build-info.json",
                CanDirectLaunch = true,
                MidArgs = new[] { "--console", "series-x" },
                Tail = new[] { "--", "-skipToIIS" },
                ConfigFiles = new[] { "build-info.json", "scripts/default-settings.ini" },
                DataRel = "data",
                CacheRel = "cache",
                LogsRel = "logs",
                GameDirEnv = "VICTORY_GAME_DIR",
                CacheDirEnv = "BOGDY_CACHE_DIR",
                DataDirEnv = "BOGDY_DATA_DIR"
            };
            bogdy.Options.Add(Env("BOGDY_PRELOAD_THREADS", "着色器预载线程", "启动时后台建管线用几个线程。AMD 上官方脚本默认 max。",
                new[] { "", "low", "medium", "high", "max" }, new[] { "不设置（用官方脚本的 max）", "low", "medium", "high", "max" }));
            bogdy.Options.Add(Env("BOGDY_HOST_MAX_WAVE", "AMD 波宽", "AMD 上用 32-lane 波（官方脚本默认），驱动编译长计算管线能省一半时间。",
                new[] { "", "32", "64" }, new[] { "不设置（用官方脚本的 32）", "32（AMD）", "64（N 卡）" }));
            bogdy.Options.Add(Env("BOGDY_PROMPTS", "按键提示图标", "和 LARP_PROMPTS 同一个概念：键盘 ↔ 手柄图标。",
                new[] { "", "auto", "kbm", "pad" }, new[] { "不设置", "auto", "键鼠", "手柄" }));
            bogdy.Options.Add(Env("BOGDY_WAIT_SPIN_US", "等待自旋（微秒）", "显卡队列忙等时自旋多久。官方脚本默认 50。",
                new[] { "", "50", "0", "100" }, new[] { "不设置（官方 50）", "50", "0（不自旋）", "100" }));
            bogdy.Options.Add(Env("VICTORY_STREAM_BUDGET_MB", "流式资源预算（MB）", "8 GB 以下卡官方会自动压到 2500，6 GB 以下 2000；设 0 就用游戏自己的。",
                new[] { "", "0", "2000", "2500", "3000", "4000", "5000" },
                new[] { "不设置（按显存自动）", "0（用游戏自己的）", "2000 MB", "2500 MB", "3000 MB", "4000 MB", "5000 MB" }));
            bogdy.Options.Add(Env("VICTORY_DISCORD_PRESENCE", "Discord 状态显示", "游戏运行时在 Discord 上显示项目名。",
                new[] { "", "1", "0" }, new[] { "不设置（开）", "开", "关" }));
            bogdy.MenuOnly = new[]
            {
                "画面 / 补帧 / 视野 / 细节距离 —— 游戏里按 F1；Bogdy Menu 是 F2",
                "VICTORY_BCPACK_TABLES（你自己那份授权的 BCPack 纹理表）—— 启动器管不了，要在它自己的启动器 Settings 里选",
                "AMD FidelityFX SDK v2.4.0 DLL —— 包内 scripts\\INSTALL_AMD_FSR.ps1 会装",
                "显卡要 RX 6000（RDNA 2）或更新；RX 5000 不支持"
            };
            list.Add(bogdy);

            // 每个内核自己的设置文件：启动器直接读它生成选项，同系分支也各读各的，
            // 所以官方 A 卡 / 社区分支 / N 卡 / Mousse / Nerr 在四个设置页上除了共用的那套之外，
            // 还各自多出自己 options.ini 里才有的那些键。
            var settings = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                { "larp",            new[] { "options.ini", "LARP_", "" } },
                { "larp-nvidia",     new[] { "options.ini", "LARP_", "" } },
                { "larp-amd-fork",   new[] { "options.ini", "LARP_", "" } },
                { "larp-amd-mousse", new[] { "options.ini", "LARP_", "" } },
                { "nerr",            new[] { "runtime/options.ini", "LARP_", "" } },
                { "victory-bogdy",   new[] { "scripts/default-settings.ini", "BOGDY_", "" } },
                // jaxe 的 bindings.ini 里除了几个设置项全是键位，整份都归「按键设置」，别撒到别的页去。
                { "jaxe",            new[] { "bin/bindings.ini", "JAXE_", CoreOption.CatInput } },
            };
            foreach (CoreDef d in list)
            {
                string[] row;
                if (!settings.TryGetValue(d.Id, out row)) continue;
                d.SettingsFile = row[0];
                d.SettingsEnvPrefix = row[1];
                d.SettingsPage = row[2];
            }

            return list.ToArray();
        }

        private static CoreOption Env(string name, string label, string about, string[] values, string[] labels)
        {
            return new CoreOption { Key = name, Label = label, About = about, Values = values, Labels = labels, IsEnv = true, EnvName = name };
        }

        private static CoreOption Ini(string key, string label, string about, string[] values, string[] labels,
                                      string envName, string cliFlag = null)
        {
            return new CoreOption
            {
                Key = key,
                Label = label,
                About = about,
                Values = values,
                Labels = labels,
                IsEnv = false,
                EnvName = envName ?? string.Empty,
                CliFlag = cliFlag ?? string.Empty
            };
        }

        /// <summary>复制一份 LARP 定义（换 Id），用于「同一套选项面、不同运行时」的内核。</summary>
        private static CoreDef CloneLarp(CoreDef src, string id)
        {
            var d = new CoreDef
            {
                Id = id,
                Title = src.Title,
                Vendor = src.Vendor,
                About = src.About,
                HomeUrl = src.HomeUrl,
                License = src.License,
                UpdateUrls = src.UpdateUrls,
                EnvPrefix = src.EnvPrefix,
                ProgramRel = src.ProgramRel,
                Fingerprints = src.Fingerprints,
                RootMarker = src.RootMarker,
                CanDirectLaunch = src.CanDirectLaunch,
                ConfigFiles = src.ConfigFiles,
                DataRel = src.DataRel,
                CacheRel = src.CacheRel,
                LogsRel = src.LogsRel,
                RunVerb = src.RunVerb,
                Tail = src.Tail,
                MenuOnly = src.MenuOnly
            };
            return d;
        }

        /// <summary>三个 LARP 运行时都有的公共选项。</summary>
        private static List<CoreOption> LarpCommonOptions()
        {
            var list = new List<CoreOption>();
            list.Add(Env("LARP_FRAME_RATE", "帧率上限", "游戏瞄准的每秒帧数。游戏自己的是 30。",
                new[] { "", "30", "40", "60" }, new[] { "不设置（用游戏自己的）", "30", "40", "60" }));
            list.Add(Env("LARP_PRELOAD_THREADS", "着色器预载线程", "启动时后台编译着色器用几个线程。",
                new[] { "", "low", "medium", "high", "max" }, new[] { "不设置", "low", "medium", "high", "max" }));
            list.Add(Env("LARP_PIPELINE_PRELOAD", "启动时预建管线", "游戏拿到控制权之前先建哪些渲染管线。",
                new[] { "", "drawn", "all", "keep" },
                new[] { "不设置", "drawn（只建画过的）", "all（全部建一次，第一次要几分钟）", "keep（全建并常驻内存，10GB+）" }));
            list.Add(Env("LARP_OWNED", "已拥有的资料片", "商店 ID，逗号分隔。9PN4LLBR8RCH = 终极版升级；9PLVSSH8849X = 复古罪恶都市包。",
                new[] { "", "9PN4LLBR8RCH", "9PLVSSH8849X", "9PN4LLBR8RCH,9PLVSSH8849X" },
                new[] { "不设置", "终极版升级", "复古罪恶都市包", "两个都有" }));
            list.Add(Env("LARP_VEHICLE_AUTO_CENTER", "驾驶镜头自动回中", "开车时镜头会不会自己摆回车后。",
                new[] { "", "on", "auto", "off" },
                new[] { "不设置（游戏默认 on）", "on（游戏原生：会摆回去）", "auto（鼠标不动 1.5 秒后平滑回中）", "off（永不回中）" }));
            list.Add(Env("LARP_DSP_PASSTHROUGH", "音频直通", "兼容层算不出的音频变换改成放原声，而不是静音。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            list.Add(Env("LARP_LOG_DEBUG", "详细计时日志", "在 play.log 里定期写计时报告，用来找是什么拖慢帧率。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            list.Add(Env("LARP_CARD_TIMES", "显卡分项计时", "额外统计每类绘制花的显卡时间；开着会略慢。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            list.Add(Env("LARP_STREAMLINE", "DLSS 补帧走 Streamline", "用 NVIDIA Streamline 代替兼容层自己的补帧配速。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            list.Add(Env("LARP_DLSSG_UNLOCK", "DLSS 多帧生成解锁", "RTX 40 系上放开 3x 及以上的 DLSS 补帧。",
                new[] { "", "1" }, new[] { "不设置", "开" }));
            return list;
        }

        public static CoreDef Find(string id)
        {
            foreach (CoreDef c in BuiltIn)
                if (string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }
    }

    // ====================================================================== 已装内核

    internal sealed class InstalledCore
    {
        public CoreDef Def;
        public string Root = string.Empty;
        public bool BuiltIn;          // LARP 用启动器自己的 Larp 目录，不在 cores 下
        public string Version = string.Empty;
        public bool Ready;

        /// <summary>用户自己加进来的内核（null = 内置登记的）。</summary>
        public CustomCore Custom;

        public string ProgramPath
        {
            get { return string.IsNullOrEmpty(Root) || string.IsNullOrEmpty(Def.ProgramRel) ? null : Path.Combine(Root, Def.ProgramRel.Replace('/', '\\')); }
        }

        /// <summary>自定义内核还没做过识别 / 解析。</summary>
        public bool Unanalyzed { get { return Custom != null && !Custom.Analyzed; } }
    }

    internal sealed class CoreManager
    {
        private readonly AppPaths _paths;

        public CoreManager(AppPaths paths)
        {
            _paths = paths;
        }

        public string Root
        {
            get { return _paths.CoresRoot; }
        }

        /// <summary>
        /// 把每个内核的 mods 换成指向 mods\ 的目录联接。
        /// 内核目录里不留任何模组文件，但所有内核读到的都是同一份。
        /// </summary>
        public int SyncModLibrary()
        {
            try { return ModSync.LinkCores(_paths.ModLibraryRoot, _paths.CoresRoot); }
            catch { return 0; }
        }

        /// <summary>内核侧已经是联接，不需要逐个同步；保留接口以免调用点改动。</summary>
        public int SyncModLibraryTo(string id)
        {
            return 0;
        }

        public string DirOf(string id)
        {
            // 用户在「内核管理」里把它移到别处了
            string moved = CoreCatalog.GetDirOverride(_paths, id);
            if (!string.IsNullOrEmpty(moved)) return moved;
            CustomCore custom = CoreCatalog.Find(_paths, id);
            if (custom != null && !string.IsNullOrEmpty(custom.InstallDir)) return custom.InstallDir;
            // 内置内核的目录名是 larp-amd（跟分支命名一致），但它的 ID 还是 larp。
            if (string.Equals(id, "larp", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(_paths.LarpRoot))
                return _paths.LarpRoot;
            return Path.Combine(Root, Fs.SafeName(id));
        }

        private static bool IsSameDir(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try
            {
                return string.Equals(
                    Path.GetFullPath(a).TrimEnd('\\', '/'),
                    Path.GetFullPath(b).TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        private string ActiveFile
        {
            get { return Path.Combine(Root, "_active.txt"); }
        }

        public string ActiveId
        {
            get
            {
                try
                {
                    if (File.Exists(ActiveFile))
                    {
                        string v = File.ReadAllText(ActiveFile).Trim();
                        if (v.Length > 0) return v;
                    }
                }
                catch (Exception) { }
                return "larp";
            }
        }

        public void SetActive(string id)
        {
            Fs.EnsureDir(Root);
            Fs.WriteAllTextAtomic(ActiveFile, id ?? "larp");
        }

        /// <summary>列出所有已装内核：内置 LARP + cores 目录下被认出来的目录 + 用户自己加进来的。</summary>
        public List<InstalledCore> List()
        {
            var list = new List<InstalledCore>();

            CoreDef larp = CoreRegistry.Find("larp");
            if (larp != null && File.Exists(_paths.LarpExe))
            {
                list.Add(new InstalledCore
                {
                    Def = larp,
                    Root = _paths.LarpRoot ?? string.Empty,
                    BuiltIn = true,
                    Ready = true,
                    Version = ReadLarpVersion()
                });
            }

            var custom = CoreCatalog.Load(_paths);
            var customIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CustomCore c in custom) customIds.Add(c.Id);

            try
            {
                if (Directory.Exists(Root))
                {
                    foreach (string dir in Directory.GetDirectories(Root))
                    {
                        string id = Path.GetFileName(dir);
                        if (id.StartsWith("_", StringComparison.Ordinal)) continue;
                        // 内置内核的目录现在也在 内核\ 下面（和后装的内核平级），
                        // 但它已经在上面按内置身份加进列表了，这里跳过，否则会重复出现一次。
                        if (IsSameDir(dir, _paths.LarpRoot)) continue;
                        // 用户自己加的内核有自己的登记，下面单独处理
                        if (customIds.Contains(id)) continue;
                        CoreDef def = CoreRegistry.Find(id);
                        if (def == null) continue;
                        if (!Matches(def, dir)) continue;
                        list.Add(new InstalledCore
                        {
                            Def = def,
                            Root = dir,
                            BuiltIn = false,
                            Ready = File.Exists(Path.Combine(dir, def.ProgramRel.Replace('/', '\\'))),
                            Version = ReadVersion(dir, def)
                        });
                    }
                }
            }
            catch (Exception) { }

            // ---- 用户自己加进来的内核（可能装在 core\ 外面）
            foreach (CustomCore c in custom)
            {
                string dir = string.IsNullOrEmpty(c.InstallDir) ? Path.Combine(Root, Fs.SafeName(c.Id)) : c.InstallDir;
                bool exists = Directory.Exists(dir);
                CoreDef def = c.ToDef();
                list.Add(new InstalledCore
                {
                    Def = def,
                    Root = exists ? dir : string.Empty,
                    BuiltIn = false,
                    Ready = exists && !string.IsNullOrEmpty(c.ProgramRel) &&
                            File.Exists(Path.Combine(dir, c.ProgramRel.Replace('/', '\\'))),
                    Version = exists ? (string.IsNullOrEmpty(c.Version) ? ReadVersion(dir, def) : c.Version) : "未安装",
                    Custom = c
                });
            }

            return list;
        }

        public InstalledCore Find(string id)
        {
            foreach (InstalledCore c in List())
                if (string.Equals(c.Def.Id, id, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }

        private static bool Matches(CoreDef def, string dir)
        {
            foreach (string rel in def.Fingerprints)
            {
                try
                {
                    string p = Path.Combine(dir, rel.Replace('/', '\\'));
                    if (File.Exists(p) || Directory.Exists(p)) return true;
                }
                catch (Exception) { }
            }
            return false;
        }

        private string ReadLarpVersion()
        {
            try
            {
                string marker = _paths.ChannelMarker;
                if (!string.IsNullOrEmpty(marker) && File.Exists(marker))
                {
                    IniFile ini = IniFile.Load(marker);
                    string tag = ini.Get("build", "tag", string.Empty);
                    if (!string.IsNullOrEmpty(tag)) return tag;
                }
            }
            catch (Exception) { }
            return "已装版本";
        }

        private static string ReadVersion(string dir, CoreDef def)
        {
            try
            {
                foreach (string name in new[]
                {
                    "BUILD.txt", "UPSTREAM-BUILD.txt", "VERSION", "version.txt",
                    "source/BUILD.txt", "source/RELEASE.txt"
                })
                {
                    string p = Path.Combine(dir, name.Replace('/', '\\'));
                    if (!File.Exists(p)) continue;
                    string first = string.Empty;
                    foreach (string line in File.ReadAllLines(p))
                    {
                        string t = line.Trim();
                        if (t.Length == 0) continue;
                        first = t;
                        break;
                    }
                    if (first.Length > 0) return first.Length > 80 ? first.Substring(0, 80) : first;
                }

                // 包里没有版本说明文件时，退回读主程序的文件版本。
                if (def != null && !string.IsNullOrEmpty(def.ProgramRel))
                {
                    string exe = Path.Combine(dir, def.ProgramRel.Replace('/', '\\'));
                    if (File.Exists(exe))
                    {
                        System.Diagnostics.FileVersionInfo fv =
                            System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
                        if (!string.IsNullOrEmpty(fv.ProductVersion)) return "v" + fv.ProductVersion;
                        if (!string.IsNullOrEmpty(fv.FileVersion)) return "v" + fv.FileVersion;
                    }
                }
            }
            catch (Exception) { }
            return "未知版本";
        }

        // ------------------------------------------------------------------ 载入 / 删除 / 备份

        /// <summary>把一个本地目录登记成某个内核（复制进来）。</summary>
        public InstalledCore AddFromFolder(string id, string sourceDir)
        {
            CoreDef def = CoreRegistry.Find(id);
            if (def == null) return null;
            if (!Directory.Exists(sourceDir)) return null;
            if (!Matches(def, sourceDir)) return null;

            string target = DirOf(id);
            if (Directory.Exists(target)) Fs.DeleteDirectory(target);
            Fs.EnsureDir(target);
            Fs.CopyDirectory(sourceDir, target, true);
            return new InstalledCore
            {
                Def = def,
                Root = target,
                BuiltIn = false,
                Ready = File.Exists(Path.Combine(target, def.ProgramRel.Replace('/', '\\'))),
                Version = ReadVersion(target, def)
            };
        }

        public void Delete(string id)
        {
            if (string.Equals(id, "larp", StringComparison.OrdinalIgnoreCase)) return; // 内置的不能删
            // 不跟联接：data\ / mods\ 指着共用的游戏数据和模组库，跟着删会全没
            CoreData.SafeDeleteDirectory(DirOf(id));
            CoreCatalog.Remove(_paths, id);
            if (string.Equals(ActiveId, id, StringComparison.OrdinalIgnoreCase)) SetActive("larp");
        }

        public string Backup(string id)
        {
            InstalledCore core = Find(id);
            if (core == null) return null;
            return CoreData.BackupCoreDir(_paths, id, core.Root);
        }

        public string BackupAll()
        {
            string dir = Path.Combine(_paths.BackupsRoot, "cores");
            Fs.EnsureDir(dir);
            string zip = Path.Combine(dir, "all-cores-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip");
            if (!Directory.Exists(Root)) Fs.EnsureDir(Root);
            using (var fs = new FileStream(zip, FileMode.Create, FileAccess.Write))
            using (var za = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
            {
                foreach (string sub in Directory.GetDirectories(Root))
                {
                    // _active.txt 这类文件在根上，各内核目录逐个打
                    if (CoreData.IsJunction(sub)) continue;
                    CoreData.AddTreePublic(za, sub, Path.GetFileName(sub));
                }
                foreach (string f in Directory.GetFiles(Root))
                {
                    try { za.CreateEntryFromFile(f, Path.GetFileName(f)); } catch (Exception) { }
                }
            }
            return zip;
        }

        // ------------------------------------------------------------------ 联网更新

        /// <summary>
        /// 从链接下载一个 zip 并解到内核目录（先备份）。链接可以是预设的、备用的、也可以是手填的。
        /// </summary>
        public string UpdateFromUrl(string id, string url, out string error)
        {
            error = null;
            InstalledCore core = Find(id);
            CoreDef def = core != null ? core.Def : CoreRegistry.Find(id);
            if (def == null) { error = "不认识这个内核。"; return null; }
            if (string.IsNullOrEmpty(url)) { error = "没有给链接。"; return null; }

            string temp = Path.Combine(Path.GetTempPath(), "larp-core-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var client = new WebClient())
                {
                    client.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) DoujieHub");
                    client.DownloadFile(url, temp);
                }

                string extract = Path.Combine(Path.GetTempPath(), "larp-core-" + Guid.NewGuid().ToString("N"));
                Fs.EnsureDir(extract);
                ZipFile.ExtractToDirectory(temp, extract);

                // 包里常常还有一层目录：找到真正含指纹的那一层
                string real = extract;
                if (!Matches(def, real))
                {
                    string[] subs = Directory.GetDirectories(extract);
                    if (subs.Length == 1 && Matches(def, subs[0])) real = subs[0];
                    else
                    {
                        foreach (string sub in subs)
                            if (Matches(def, sub)) { real = sub; break; }
                    }
                }
                if (!Matches(def, real))
                {
                    error = "下载到的包里没找到「" + def.Title + "」的特征文件，可能下错了包。";
                    Fs.TryDeleteDirectory(extract);
                    return null;
                }

                string backup = null;
                if (Directory.Exists(DirOf(id)))
                {
                    try { backup = Backup(id); } catch (Exception) { }
                    Fs.DeleteDirectory(DirOf(id));
                }
                Fs.EnsureDir(DirOf(id));
                Fs.CopyDirectory(real, DirOf(id), true);
                Fs.TryDeleteDirectory(extract);
                return backup;
            }
            catch (Exception ex)
            {
                error = "下载或解压失败：" + ex.Message;
                return null;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { }
            }
        }

        // ------------------------------------------------------------------ 接管启动

        /// <summary>
        /// 把启动计划改成用当前内核来跑。LARP 内核什么都不改（启动器原本就是为它写的）。
        /// 其它内核会换掉主程序、参数和工作目录，并按内核前缀注入环境变量。
        /// </summary>
        public void ApplyToPlan(LaunchPlan plan, LauncherSettings settings, bool warm = false)
        {
            if (plan == null) return;
            string id = ActiveId;
            SyncModLibraryTo(id);
            if (string.Equals(id, "larp", StringComparison.OrdinalIgnoreCase)) return;

            InstalledCore core = Find(id);
            if (core == null || !core.Ready) return;
            CoreDef def = core.Def;
            if (!def.CanDirectLaunch) return;

            string gameDir = settings != null ? settings.GameDir : null;
            if (string.IsNullOrEmpty(gameDir)) return;
            string title = Path.Combine(gameDir, "game_scarlett_master.exe");
            if (!File.Exists(title)) return;

            string program = core.ProgramPath;
            if (string.IsNullOrEmpty(program) || !File.Exists(program)) return;

            plan.FileName = program;
            plan.WorkingDir = string.IsNullOrEmpty(def.WorkingDirRel)
                ? core.Root
                : Path.Combine(core.Root, def.WorkingDirRel.Replace('/', '\\'));

            var args = new List<string>();
            args.Add(def.RunVerb);
            args.Add(title);
            args.Add("--execute");
            foreach (string mid in def.MidArgs) args.Add(mid);

            // 内核自己的 options.ini / 环境变量
            var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // 收编之后读共用目录里那一份（它和内核目录里那份是同一个文件），路径跟四个设置页统一。
            string iniPath = CoreSettings.EffectivePath(_paths, _prefs, core, def);
            IniFile ini = !string.IsNullOrEmpty(iniPath) && File.Exists(iniPath) ? IniFile.Load(iniPath) : null;

            foreach (CoreOption option in def.Options)
            {
                string value = option.IsEnv ? null : (ini != null ? ini.Get(null, option.Key, string.Empty) : string.Empty);
                if (option.IsEnv)
                {
                    string pref = "core_" + def.Id + "_" + option.EnvKey;
                    value = _prefs == null ? string.Empty : _prefs.Get(pref);
                }
                if (string.IsNullOrEmpty(value)) continue;
                // 由内核自己的翻译器负责的选项（TranslatedByCore）在这里什么都不写：
                // 它的规则可能是「一个选项 → 两个变量」或「变成命令行开关」，键名当变量名写出去只会是噪音。
                if (option.TranslatedByCore) continue;

                if (!string.IsNullOrEmpty(option.EnvKey))
                {
                    if (option.EnvKey.EndsWith("_PASSTHROUGH", StringComparison.OrdinalIgnoreCase) ||
                        option.EnvKey.EndsWith("_LOG_DEBUG", StringComparison.OrdinalIgnoreCase) ||
                        option.EnvKey.EndsWith("_CARD_TIMES", StringComparison.OrdinalIgnoreCase) ||
                        option.EnvKey.EndsWith("_TRACY_FINE", StringComparison.OrdinalIgnoreCase) ||
                        option.EnvKey.EndsWith("_STREAMLINE", StringComparison.OrdinalIgnoreCase) ||
                        option.EnvKey.EndsWith("_DLSSG_UNLOCK", StringComparison.OrdinalIgnoreCase) ||
                        option.EnvKey.EndsWith("_CAPTURE_WORLD", StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.Equals(value, "1", StringComparison.Ordinal) ||
                            string.Equals(value, "on", StringComparison.OrdinalIgnoreCase))
                            env[option.EnvKey] = option.EnvOnValue;
                    }
                    else
                    {
                        env[option.EnvKey] = value;
                    }
                }

                if (!string.IsNullOrEmpty(option.CliFlag) && !string.Equals(value, "default", StringComparison.OrdinalIgnoreCase))
                {
                    args.Add(option.CliFlag);
                    args.Add(value);
                }
            }

            // 启动器「启动参数」页上的主机档位 / 流送预算 / 卡侧预算是命令行开关（--console / --stream-budget /
            // --card-budget），通用路重建参数时会把它们丢掉。EnvPrefix 是 LARP_ 的内核读的就是启动器这套设置，
            // 所以按 def.CatalogCliFlags 声明把主程序真的认的那几个补回去；内核自己已经用同名开关声明过选项的
            // （1.3.0 Mousse 的 stream_budget）不重复加。
            if (def.CatalogCliFlags != null && def.CatalogCliFlags.Length > 0 &&
                string.Equals(def.EnvPrefix, "LARP_", StringComparison.OrdinalIgnoreCase))
            {
                foreach (OptionDef catalogOption in Catalog.All)
                {
                    if (string.IsNullOrEmpty(catalogOption.CliFlag)) continue;
                    if (Array.IndexOf(def.CatalogCliFlags, catalogOption.CliFlag) < 0) continue;

                    bool own = false;
                    foreach (CoreOption mine in def.Options)
                        if (string.Equals(mine.CliFlag, catalogOption.CliFlag, StringComparison.OrdinalIgnoreCase)) { own = true; break; }
                    if (own) continue;

                    string value = settings != null ? settings.Get(catalogOption.Key) : null;
                    if (string.IsNullOrEmpty(value)) continue;
                    args.Add(catalogOption.CliFlag);
                    args.Add(value);
                }
            }

            // 内核固定的目录与驱动路径
            // 游戏目录必须给：jaxe / ReVIctory / doomsday 都靠它找游戏本体，
            // 不注入的话换一台电脑（游戏装在别的盘）就直接起不来。
            string gameDirEnv = string.IsNullOrEmpty(def.GameDirEnv) ? def.EnvPrefix + "GAME_DIR" : def.GameDirEnv;
            string cacheDirEnv = string.IsNullOrEmpty(def.CacheDirEnv) ? def.EnvPrefix + "CACHE_DIR" : def.CacheDirEnv;
            string logsDirEnv = string.IsNullOrEmpty(def.LogsDirEnv) ? def.EnvPrefix + "LOGS_DIR" : def.LogsDirEnv;
            string dataDirEnv = string.IsNullOrEmpty(def.DataDirEnv) ? def.EnvPrefix + "DATA_DIR" : def.DataDirEnv;

            env[gameDirEnv] = gameDir;
            // 缓存和日志统一放启动器根的 cache\<内核ID>\，不占内核目录。
            // 启动前顺手把内核目录里遗留的 cache / logs 挪过去，规则对所有内核一致。
            // 例外：声明了 CacheDirRel / KeepCoreDirs 的内核（Nerr v5）沿用它自己包里的位置。
            if (!string.IsNullOrEmpty(def.CacheDirRel))
            {
                env[cacheDirEnv] = Path.Combine(core.Root, def.CacheDirRel.Replace('/', '\\'));
            }
            else
            {
                try { AppPaths.RelocateCoreCache(_paths.ExeDir, id); } catch (Exception) { }
                env[cacheDirEnv] = Path.Combine(_paths.CacheDirFor(id), "cache");
            }
            if (!string.IsNullOrEmpty(logsDirEnv))
            {
                env[logsDirEnv] = def.KeepCoreDirs && !string.IsNullOrEmpty(def.LogsRel)
                    ? Path.Combine(core.Root, def.LogsRel.Replace('/', '\\'))
                    : _paths.LogsDirFor(id);
            }
            // 存档 + 游戏设置：所有内核共用一个目录（<启动器根>\gamedata\）。
            // 内核目录里的 data\ 是指向它的联接，这里再显式注入一次，双保险：
            // 即使用户绕开启动器直接跑内核自带的脚本，data\ 联接也能让它读到同一份。
            env[dataDirEnv] = CoreData.GameDataRoot(_paths);
            try { CoreData.LinkGameData(_paths, core.Root, def.DataRel); } catch (Exception) { }
            string bin = Path.GetDirectoryName(program) ?? core.Root;
            string fsr = Path.Combine(bin, "fsr");
            string dlss = Path.Combine(bin, "dlss");
            if (Directory.Exists(fsr)) env[def.EnvPrefix + "FSR_PATH"] = fsr;
            if (Directory.Exists(dlss)) env[def.EnvPrefix + "DLSS_PATH"] = dlss;
            // ReVIctory 的 FidelityFX 装在 bin\fidelityfx-<版本>，不叫 fsr
            try
            {
                foreach (string dir in Directory.GetDirectories(bin, "fidelityfx*"))
                {
                    env[def.EnvPrefix + "FIDELITYFX_DIR"] = dir;
                    break;
                }
            }
            catch (Exception) { }
            string bindings = Path.Combine(core.Root, "bindings.ini");
            if (File.Exists(bindings)) env[def.EnvPrefix + "MNK_BINDINGS"] = bindings;
            if (Directory.Exists(Path.Combine(bin, "streamline")))
            {
                env[def.EnvPrefix + "STREAMLINE"] = "1";
                env[def.EnvPrefix + "STREAMLINE_DIR"] = Path.Combine(bin, "streamline");
            }

            // 这个内核自己的附加命令行参数（在「启动参数」页按内核分别填）
            if (_prefs != null)
            {
                string extra = _prefs.Get("extra_args_" + def.Id);
                if (!string.IsNullOrEmpty(extra))
                {
                    foreach (string token in PlanTweaks.SplitArguments(extra)) args.Add(token);
                }
            }

            foreach (string t in def.Tail) args.Add(t);

            plan.Args.Clear();
            foreach (string a in args) plan.Args.Add(a);

            // 清掉为 LARP 准备的环境变量，换成这个内核的。
            // 例外：LARP 系分支（larp-amd-fork / larp-nvidia / larp-amd-mousse / nerr）的 EnvPrefix 就是 LARP_，
            // 它们读的就是同一套 LARP_* 变量，所以不能清 —— 清了「画质与性能」等页上那套开关就全废了。
            bool keepLarp = string.Equals(def.EnvPrefix, "LARP_", StringComparison.OrdinalIgnoreCase);
            var stale = new List<string>();
            foreach (string key in plan.Env.Keys)
            {
                if (keepLarp && key.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase)) continue;
                if (key.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("DOOMSDAY_", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("BOGDY_", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("DARNER_", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("JAXE_", StringComparison.OrdinalIgnoreCase))
                    stale.Add(key);
            }
            foreach (string key in stale) plan.Env.Remove(key);
            foreach (KeyValuePair<string, string> item in env) plan.Env[item.Key] = item.Value;

            // ---- 版本补丁：通用路表达不了的那几处，交给各自的补丁（不改主程序、不重建参数）
            try
            {
                if (NerrV5.IsV5(core.Root)) NerrV5.PostPlan(plan, core, _paths, settings, _prefs, warm);
                else if (LarpMousse130.Is130(core.Root)) LarpMousse130.PostPlan(plan, core, _paths, settings, _prefs, warm);
            }
            catch (Exception ex)
            {
                plan.Notes.Add("这个内核的版本补丁没跑成（" + ex.Message + "），其余按通用规则启动。");
            }
        }

        private LauncherPrefs _prefs;
        public void Bind(LauncherPrefs prefs) { _prefs = prefs; }
    }

    /// <summary>启动计划建好之后调用：当前内核不是 LARP 时，把主程序、参数和环境变量换成那个内核的。</summary>
    internal static class CoreTweaks
    {
        public static void Apply(LaunchPlan plan, AppPaths paths, LauncherSettings settings, LauncherPrefs prefs, bool warm = false)
        {
            string activeId = null;
            try
            {
                var cores = new CoreManager(paths);
                cores.Bind(prefs);
                activeId = cores.ActiveId;
                cores.ApplyToPlan(plan, settings, warm);
            }
            catch (Exception)
            {
                // 内核接管失败时保持原计划（按 LARP 启动），不要因为它起不了游戏。
            }

            // XeSS 外挂解锁器放在最后注入：ApplyToPlan 会把非内置 larp 内核的 LARP_* 变量整段清掉，
            // 放在它前面写的话，除了内置 larp 之外的所有内核都收不到这个开关。
            //
            // 例外：Nerr v5 和 LARP 1.3.0 Mousse 自己在翻译器里处理多帧生成解锁
            //（Nerr 只认 runtime\bin\mfg\mfgunlocker.dll 且不写 LARP_MFG_UNLOCKER；
            //  Mousse 包自带 xemfg，界面完全不写 MFG 相关变量），通用注入对它们必须让位，
            //  否则会把它们不认的变量塞进去。
            try
            {
                if (plan == null || paths == null || prefs == null) return;
                if (string.IsNullOrEmpty(activeId)) activeId = new CoreManager(paths).ActiveId;
                InstalledCore active = new CoreManager(paths).Find(activeId);
                if (active != null && (NerrV5.IsV5(active.Root) || LarpMousse130.Is130(active.Root))) return;

                MfgUnlocker.Mount mount = MfgUnlocker.Probe(paths, activeId);

                // 解锁器退出时会把它自己面板里的菜单键写回 RTX40MFG-UI.ini，
                // 所以启动前按启动器记住的键再写一遍 —— 否则在游戏运行中改的键会被它覆盖掉。
                string savedKey = prefs.Get(UpscalePage.PrefMfgToggleKey);
                int savedVk;
                if (mount != null && mount.HasUnlocker && !string.IsNullOrEmpty(mount.IniPath) &&
                    int.TryParse(savedKey, NumberStyles.Integer, CultureInfo.InvariantCulture, out savedVk) &&
                    savedVk > 0 && savedVk < 0xFF)
                {
                    MfgUnlocker.WriteToggleKey(mount.IniPath, savedVk);
                }

                MfgUnlocker.Inject(plan, mount, prefs.Get(UpscalePage.PrefEnvMfgUnlocker),
                    MfgUnlocker.MenuKeyClashes, plan.Notes);
            }
            catch (Exception)
            {
                // 纯附加项，失败就不注入
            }
        }
    }
}
