using System;
using System.Collections.Generic;

namespace DoujieHub
{
    /// <summary>
    /// 内置经验库里的一条「内核家族」。
    ///
    /// 这里是启动器自己的知识，跟 LARP 项目没有任何依赖关系：哪怕本机一个 LARP 内核都没装、
    /// 也没有联网，启动器也能靠这些特征认出「这是个什么东西、怎么起它、文件该放哪」。
    /// 识别引擎（CoreIdentify）按 Markers / ProgramNames / PeStrings 三类特征打分，
    /// 分数够高就认定是这个家族；不够就走离线启发式推断。
    /// </summary>
    internal sealed class CoreFamily
    {
        /// <summary>家族 ID，和 CoreRegistry 的内置 ID 对应（可能为空：只认得出、不提供安装）。</summary>
        public string Id = string.Empty;

        /// <summary>
        /// 如果这个家族是另一个家族的变体（Nerr 就是 LARP 的变体），填上那个家族的 ID。
        /// 目录里一旦出现只属于这个变体的文件，就说明它是变体而不是母家族。
        /// </summary>
        public string BaseFamilyId = string.Empty;

        /// <summary>这个家族对应启动器里哪个内置内核（用于判断「这是内置内核的另一个版本」）。</summary>
        public string BuiltInId = string.Empty;

        public string Title = string.Empty;
        public string Vendor = string.Empty;
        public string About = string.Empty;
        public string License = string.Empty;

        /// <summary>项目主页（第一个是主主页）。</summary>
        public string[] HomeUrls = new string[0];

        /// <summary>更新链接：第一个是主链接，后面是不走代理也能连的备用链接。</summary>
        public string[] UpdateUrls = new string[0];

        /// <summary>运行时主程序相对内核根目录的候选路径，越靠前越优先。</summary>
        public string[] ProgramRels = new string[0];

        /// <summary>环境变量前缀，引擎级在前、游戏级在后。</summary>
        public string[] EnvPrefixes = new string[0];

        public string RunVerb = "run";

        /// <summary>run &lt;exe&gt; --execute 之后固定要跟的参数（不含 --）。</summary>
        public string[] MidArgs = new string[0];

        /// <summary>收尾参数。LARP / jaxe 是 -- -skipToIIS；ReVIctory 没有。</summary>
        public string[] Tail = { "--", "-skipToIIS" };

        public string[] ConfigNames = new string[0];
        public string DataRel = "data";
        public string CacheRel = "cache";
        public string LogsRel = "logs";

        /// <summary>目录 / 文件名特征：相对路径，命中一个加一次分。</summary>
        public string[] Markers = new string[0];

        /// <summary>
        /// 「身份证」文件：只有这个家族才有的、命中即认定身份的文件。
        /// 变体家族（BaseFamilyId 非空）只有命中了这里面的文件才算它是变体，
        /// 否则会跟母家族抢票（官方 LARP 包里也带 bin\mfg\MFGUnlocker.dll，不能拿它当 Nerr 的身份证）。
        /// </summary>
        public string[] IdMarkers = new string[0];

        /// <summary>主程序 PE 里能扫到的特征字符串（大小写不敏感）。</summary>
        public string[] PeStrings = new string[0];

        /// <summary>游戏内菜单呼出键。</summary>
        public string MenuKey = string.Empty;

        /// <summary>跑它需要的外部条件（只做提示，启动器不替用户装）。</summary>
        public string[] Needs = new string[0];

        public bool CanDirectLaunch = true;
        public string LaunchNote = string.Empty;
    }

    /// <summary>
    /// 启动器自带的「内核知识库」。
    ///
    /// 用法：
    ///   · CoreIdentify 拿它给未知目录 / 压缩包 / 单文件打分，认出是哪个家族；
    ///   · 装完之后用它决定主程序、环境变量前缀、配置、缓存 / 数据 / 日志该放哪；
    ///   · 完全离线可用，不访问网络。
    /// </summary>
    internal static class CoreKnowledge
    {
        public static readonly CoreFamily[] All = Build();

        // ---------------------------------------------------------------- 通用经验（不属于任何家族）

        /// <summary>常见的环境变量后缀：PE 里出现 XXX_GAME_DIR 之类，就能反推出前缀。</summary>
        public static readonly string[] EnvSuffixHints =
        {
            "GAME_DIR", "CACHE_DIR", "DATA_DIR", "LOGS_DIR", "LOG_DIR", "FRAME_RATE",
            "PRELOAD_THREADS", "PIPELINE_PRELOAD", "UPSCALER", "FRAME_GENERATION",
            "FRAME_GENERATOR", "RESOLUTION", "DISPLAY_MODE", "PROMPTS", "HDR",
            "FSR_PATH", "DLSS_PATH", "STREAMLINE_DIR", "OPTISCALER_DIR", "MNK_BINDINGS",
            "TITLE_ID", "CONFIG", "OWNED", "FSR_VERSION", "FRAMEGEN_VERSION"
        };

        /// <summary>已知的前缀。扫到别的全大写前缀也能用，这张表只是让置信度更高。</summary>
        public static readonly string[] KnownPrefixes =
        {
            "LARP_", "JAXE_", "VICTORY_", "BOGDY_", "DOOMSDAY_", "NERR_", "KERSENE_",
            "VI_", "GTA6_", "SCARLETT_"
        };

        /// <summary>命令行动词候选：主程序里出现哪个，就用哪个当 run verb。</summary>
        public static readonly string[] RunVerbs = { "run", "play", "start", "launch", "exec", "boot" };

        /// <summary>收尾参数候选：主程序里出现 -skipToIIS 就带上。</summary>
        public static readonly string[] TailHints = { "-skipToIIS", "-skipBink", "-noSplash" };

        /// <summary>版本说明文件候选（相对内核根目录）。</summary>
        public static readonly string[] VersionFiles =
        {
            "build-info.json", "BUILD.txt", "UPSTREAM-BUILD.txt", "VERSION", "version.txt",
            "RELEASE.txt", "CHANGELOG.md", "source/BUILD.txt", "source/RELEASE.txt",
            "bin/VERSION", "info.json", "manifest.json"
        };

        /// <summary>一个内核目录里「一定会有」的启动器目录结构。</summary>
        public static readonly string[] RequiredDirs = { "data", "mods" };

        /// <summary>装完内核后启动器会统一外迁的目录。</summary>
        public static readonly string[] RelocatedDirs = { "cache", "logs" };

        // ---------------------------------------------------------------- 家族

        private static CoreFamily[] Build()
        {
            var list = new List<CoreFamily>();

            // ---------------- LARP 家族（官方 / AMD 社区 / N 卡 / Mousse 汉化 / Nerr 都是它）
            list.Add(new CoreFamily
            {
                Id = "larp",
                BuiltInId = "larp",
                Title = "LARP（官方 / AMD 社区 / N 卡）",
                Vendor = "larpcity/larp · iceboerg00/larp-amd",
                About = "LARP 家族：官方 Windows NVIDIA 版、官方 AMD 版、AMD 社区分支，以及基于它的汉化整合版。" +
                        "命令行完全同构：larp.exe run <游戏exe> --execute … -- -skipToIIS。",
                License = "GPL-3.0-or-later",
                HomeUrls = new[] { "https://github.com/larpcity/larp", "https://github.com/iceboerg00/larp-amd" },
                UpdateUrls = new[]
                {
                    "https://api.github.com/repos/larpcity/larp/releases",
                    "https://github.com/larpcity/larp/releases.atom",
                    "https://api.github.com/repos/iceboerg00/larp-amd/releases",
                    "https://github.com/iceboerg00/larp-amd/releases.atom",
                    "https://git.gtahub.st/api/v1/repos/github/iceboerg00--larp-amd/releases",
                    "https://git.gtahub.st/github/iceboerg00--larp-amd/releases"
                },
                ProgramRels = new[] { "bin/larp.exe", "Larp/bin/larp.exe", "larp.exe" },
                EnvPrefixes = new[] { "LARP_" },
                RunVerb = "run",
                Tail = new[] { "--", "-skipToIIS" },
                ConfigNames = new[] { "options.ini", "controls.ini", "bindings.ini", "larp-channel.txt", "game-dir.txt" },
                Markers = new[]
                {
                    "bin/larp.exe", "Larp/bin/larp.exe", "larp.exe", "BUILD.txt", "larp-channel.txt",
                    "bin/launch.ps1", "configure.cmd", "update-from-old-folder.cmd", "series-x.cmd", "series-s.cmd"
                },
                PeStrings = new[] { "LARP_FRAME_RATE", "LARP_PRELOAD_THREADS", "skipToIIS", "larp-channel" },
                MenuKey = "F10",
                Needs = new string[0]
            });

            // ---------------- LARP · AMD 社区分支（独立运行时）
            list.Add(new CoreFamily
            {
                Id = "larp-amd-fork",
                BuiltInId = "larp-amd-fork",
                Title = "LARP · AMD 社区分支",
                Vendor = "iceboerg00/larp-amd",
                About = "AMD 社区分支的独立运行时。命令同 LARP，额外多了 FSR/XeSS 补帧、game_taa、" +
                        "compile_threads、fg_proxy、audio_reverb、LARP_COMPILER_GUARD 这些项。",
                License = "GPL-3.0-or-later",
                HomeUrls = new[] { "https://github.com/iceboerg00/larp-amd" },
                UpdateUrls = new[]
                {
                    "https://api.github.com/repos/iceboerg00/larp-amd/releases",
                    "https://github.com/iceboerg00/larp-amd/releases.atom"
                },
                ProgramRels = new[] { "bin/larp.exe" },
                EnvPrefixes = new[] { "LARP_" },
                Tail = new[] { "--", "-skipToIIS" },
                ConfigNames = new[] { "options.ini", "controls.ini", "bindings.ini" },
                Markers = new[] { "bin/larp.exe", "BUILD.txt", "bin/dlss", "bin/fsr" },
                PeStrings = new[] { "LARP_COMPILER_GUARD", "LARP_TILES_AFTER_COPIES", "fg_proxy", "xess_fg" },
                MenuKey = "F10"
            });

            // ---------------- LARP · 官方 A 卡 1.3.0 Mousse 汉化版
            list.Add(new CoreFamily
            {
                Id = "larp-amd-mousse",
                BaseFamilyId = "larp",
                BuiltInId = "larp-amd-mousse",
                Title = "LARP · 官方 A 卡 1.3.0（Mousse 汉化）",
                Vendor = "larpcity/larp · Mousse 汉化 r2.46",
                About = "官方 AMD 分支 1.3.0-amd 的 Mousse 简体中文整合版：工作目录 bin\\，options.ini 只认 frame_rate / stream_budget，" +
                        "自带 Menyoo 3.4.1（bin\\dxgi.dll 代理）、xemfg 多帧生成解锁和 truekeys 键鼠配置。",
                License = "GPL-3.0-or-later",
                HomeUrls = new[] { "https://github.com/larpcity/larp/releases/tag/v1.3.0" },
                UpdateUrls = new[]
                {
                    "https://api.github.com/repos/larpcity/larp/releases",
                    "https://github.com/larpcity/larp/releases.atom"
                },
                ProgramRels = new[] { "bin/larp.exe" },
                EnvPrefixes = new[] { "LARP_" },
                Tail = new[] { "--", "-skipToIIS" },
                ConfigNames = new[] { "options.ini", "controls.ini", "truekeys/truekeys.ini", "game-dir.txt" },
                Markers = new[] { "bin/larp.exe", "source/BUILD.txt", "bin/xemfg", "bin/RTX40MFG-UI.ini", "bin/controls.example.ini" },
                IdMarkers = new[] { "source/BUILD.txt", "bin/RTX40MFG-UI.ini" },
                PeStrings = new[] { "LARP_INITIAL_FRAME_RATE", "LARP_TRUEKEYS", "LARP_PIPELINE_WAIT_MS" },
                MenuKey = "F10"
            });

            // ---------------- Nerr
            list.Add(new CoreFamily
            {
                Id = "nerr",
                BaseFamilyId = "larp",
                BuiltInId = "nerr",
                Title = "Nerr v5（NerrBellic · Mousse 汉化）",
                Vendor = "CNF 的 larp + NerrBellic 启动器 · Mousse 汉化",
                About = "CNF 的 larp 分支。v5 起整个运行库包在 runtime\\ 里：主程序 runtime\\bin\\larp.exe、工作目录 runtime\\，" +
                        "runtime\\options.ini 的 44 项由启动器翻译成 LARP_* 环境变量和 --console / --stream-budget。" +
                        "自带独立缓存 runtime\\cache-v5、内置 Menyoo 3.4.1（dxgi.dll 代理）、HDR 插件和 TrueKeys 键鼠。",
                License = "GPL-3.0-or-later",
                HomeUrls = new[]
                {
                    "https://bbs.3dmgame.com/thread-6726023-1-1.html"
                },
                // v5 是单文件整合包，没有可用的公开发布页；启动器不给更新地址，免得把汉化版换成原版
                UpdateUrls = new string[0],
                ProgramRels = new[] { "runtime/bin/larp.exe", "bin/larp.exe" },
                EnvPrefixes = new[] { "LARP_" },
                Tail = new[] { "--", "-skipToIIS" },
                ConfigNames = new[] { "runtime/options.ini", "runtime/controls.ini", "runtime/game-dir.txt", "options.ini", "bindings.ini" },
                Markers = new[]
                {
                    "runtime/bin/larp.exe", "Nerr r5.exe", "runtime/options.ini", "runtime/bin/mfg/mfgunlocker.dll",
                    "Nerr-v3-Mousse.exe", "larp-nerellic.exe"
                },
                IdMarkers = new[] { "Nerr r5.exe", "runtime/options.ini", "Nerr-v3-Mousse.exe", "larp-nerellic.exe" },
                PeStrings = new[] { "prepare-pipelines", "stream_budget", "card_budget", "series-x" },
                MenuKey = "F10"
            });

            // ---------------- Doomsday
            list.Add(new CoreFamily
            {
                Id = "doomsday",
                BuiltInId = "doomsday",
                Title = "Doomsday",
                Vendor = "Doomsday（Rust 写的兼容层）",
                About = "和 LARP 完全不同的另一套运行时：DOOMSDAY_ 前缀的环境变量，主程序 bin\\doomsday.exe，" +
                        "参数 run <游戏exe> --execute -- -skipToIIS，着色器编译是 pipelines compile。",
                License = "见包内 licenses/",
                HomeUrls = new string[0],
                UpdateUrls = new string[0],
                ProgramRels = new[] { "bin/doomsday.exe", "doomsday.exe" },
                EnvPrefixes = new[] { "DOOMSDAY_" },
                Tail = new[] { "--", "-skipToIIS" },
                ConfigNames = new[] { "doomsday.toml", "bindings.ini" },
                Markers = new[] { "bin/doomsday.exe", "doomsday-launcher.exe", "scripts/launch.ps1", ".doomsday-root" },
                PeStrings = new[] { "DOOMSDAY_RESOLUTION", "DOOMSDAY_OWNED", "doomsday.toml", "list-pipelines" },
                MenuKey = ""
            });

            // ---------------- jaxe
            list.Add(new CoreFamily
            {
                Id = "jaxe",
                BuiltInId = "jaxe",
                Title = "jaxe",
                Vendor = "MrEikka",
                About = "带 AMD 和 NVIDIA 两种构建的 PC 运行时。自带 Intel XeSS、AMD FidelityFX、OptiScaler、" +
                        "MFGUnlocker 和社区超宽 mod。它自己的 jaxe.ps1 只是把设置翻译成 JAXE_* 环境变量，" +
                        "命令行和 LARP 完全一样，所以启动器可以越过它直接起游戏。",
                License = "GPL-3.0-or-later（改动过的 GPL-3.0 代码；XeSS / FidelityFX / OptiScaler 各自保留原许可）",
                HomeUrls = new[] { "https://git.gtahub.st/MrEikka/jaxe" },
                UpdateUrls = new[]
                {
                    "https://git.gtahub.st/api/v1/repos/MrEikka/jaxe/releases",
                    "https://git.gtahub.st/MrEikka/jaxe/releases"
                },
                ProgramRels = new[] { "bin/jaxe.exe", "jaxe.exe" },
                EnvPrefixes = new[] { "JAXE_" },
                Tail = new[] { "--", "-skipToIIS" },
                ConfigNames = new[] { "jaxe.ini", "bindings.ini" },
                Markers = new[] { "bin/jaxe.exe", ".jaxe-root", "jaxe Launcher.cmd", "apps/jaxe", "bindings.ini", "jaxe.ps1" },
                PeStrings = new[] { "JAXE_FRAME_RATE", "JAXE_UPSCALER", "JAXE_DISPLAY_MODE", "jaxe.ini" },
                MenuKey = ""
            });

            // ---------------- ReVIctory（原生 + 汉化）
            list.Add(new CoreFamily
            {
                Id = "revictory",
                BuiltInId = "revictory",
                Title = "ReVIctory / ReVIctory-ZH",
                Vendor = "ReTerryDavis（Marvisak/VIctory 的分支）",
                About = "VIctory 的 Windows 分支，面向 AMD RDNA 4，加 VICTORY_NVIDIA=1 也能在 N 卡上跑。" +
                        "单文件 victory.exe，命令是 run <游戏exe> --execute，末尾没有 -- -skipToIIS。",
                License = "GPL-3.0-or-later",
                HomeUrls = new[] { "https://github.com/ReTerryDavis/ReVIctory" },
                UpdateUrls = new[]
                {
                    "https://api.github.com/repos/ReTerryDavis/ReVIctory/releases",
                    "https://github.com/ReTerryDavis/ReVIctory/releases.atom",
                    "https://git.gtahub.st/api/v1/repos/github/ReTerryDavis--ReVIctory/releases",
                    "https://git.gtahub.st/github/ReTerryDavis--ReVIctory/releases"
                },
                ProgramRels = new[] { "victory.exe", "ReVIctory.exe" },
                EnvPrefixes = new[] { "VICTORY_" },
                Tail = new string[0],
                ConfigNames = new[] { "victory.toml" },
                Markers = new[] { "victory.exe", "ReVIctory.exe", ".victory-root", "victory.toml", "scripts/play.ps1" },
                PeStrings = new[] { "VICTORY_NVIDIA", "VICTORY_FSR_VERSION", "VICTORY_HW_RT", "victory.toml" },
                MenuKey = "手柄 LB + 十字键右",
                Needs = new[] { "路径必须在仓库外，否则它会拒绝运行" }
            });

            // ---------------- ReVIctory-ZH（remembering7896 的汉化精简包）
            list.Add(new CoreFamily
            {
                Id = "revictory-zh",
                BaseFamilyId = "revictory",
                BuiltInId = "revictory-zh",
                Title = "ReVIctory-ZH（汉化版）",
                Vendor = "remembering7896",
                About = "ReVIctory 的汉化精简包：只留 bin、mods、victory.exe 和汉化说明，" +
                        "没有源码目录。运行方式和 ReVIctory 完全一样。",
                License = "GPL-3.0-or-later",
                HomeUrls = new[] { "https://github.com/remembering7896/ReVIctory-ZH" },
                UpdateUrls = new[]
                {
                    "https://api.github.com/repos/remembering7896/ReVIctory-ZH/releases",
                    "https://github.com/remembering7896/ReVIctory-ZH/releases.atom"
                },
                ProgramRels = new[] { "victory.exe" },
                EnvPrefixes = new[] { "VICTORY_" },
                Tail = new string[0],
                ConfigNames = new[] { "victory.toml" },
                Markers = new[] { "victory.exe", "bin", "mods", "汉化说明.md", "编译信息.txt" },
                IdMarkers = new[] { "汉化说明.md", "编译信息.txt" },
                PeStrings = new[] { "VICTORY_NVIDIA", "victory.toml" },
                MenuKey = "手柄 LB + 十字键右",
                Needs = new[] { "路径必须在仓库外，否则它会拒绝运行" }
            });

            // ---------------- VIctory Bogdy（ByBogdy）
            list.Add(new CoreFamily
            {
                Id = "victory-bogdy",
                BuiltInId = "victory-bogdy",
                Title = "victory-bogdy（BY BOGDY 6 PC EDITION）",
                Vendor = "ByBogdy",
                About = "把开源的 VIctory 控制台运行时移植到 Windows x64、专门针对 AMD Ryzen + Radeon 的实验性兼容层。" +
                        "引擎级环境变量是 BOGDY_*，游戏级是 VICTORY_*。命令行是 " +
                        "victory-amd.exe run <游戏exe> --execute --console series-x [--stream-budget N] -- -skipToIIS。",
                License = "GPL-3.0-or-later",
                HomeUrls = new[] { "https://github.com/ByBogdy/victory-bogdy", "https://bybogdy.github.io/victory-bogdy/" },
                UpdateUrls = new[]
                {
                    "https://api.github.com/repos/ByBogdy/victory-bogdy/releases",
                    "https://github.com/ByBogdy/victory-bogdy/releases.atom",
                    "https://git.gtahub.st/api/v1/repos/github/ByBogdy--victory-bogdy/releases",
                    "https://git.gtahub.st/github/ByBogdy--victory-bogdy/releases"
                },
                ProgramRels = new[] { "victory-amd.exe", "bin/victory-amd.exe" },
                EnvPrefixes = new[] { "BOGDY_", "VICTORY_" },
                RunVerb = "run",
                MidArgs = new[] { "--console", "series-x" },
                Tail = new[] { "--", "-skipToIIS" },
                ConfigNames = new[] { "build-info.json", "scripts/default-settings.ini" },
                Markers = new[]
                {
                    "victory-amd.exe", "build-info.json", "scripts/PLAY_AMD.ps1",
                    "scripts/PREPARE_AMD.ps1", "scripts/INSTALL_AMD_FSR.ps1", "PLAY_AMD.cmd"
                },
                PeStrings = new[] { "BOGDY_CACHE_DIR", "BOGDY_DATA_DIR", "BOGDY_PRELOAD_THREADS", "VICTORY_BCPACK_TABLES" },
                MenuKey = "F1（画面 / 补帧）· F2（Bogdy Menu）",
                Needs = new[]
                {
                    "PowerShell 7（不是 Windows 自带的 5.1）",
                    "你自己那份授权的 BCPack 纹理表文件（VICTORY_BCPACK_TABLES 指向它）",
                    "AMD FidelityFX SDK v2.4.0 DLL（包内 scripts\\INSTALL_AMD_FSR.ps1 会装）",
                    "显卡要 RX 6000（RDNA 2）或更新；RX 5000 不支持"
                }
            });

            // ---------------- Darner（原 VIctory-NVIDIA，2026-12 被下架后改名换托管）
            list.Add(new CoreFamily
            {
                Id = "darner",
                BuiltInId = "",
                Title = "Darner（原 VIctory-NVIDIA）",
                Vendor = "Darner 团队",
                About = "VIctory-NVIDIA 兼容层在 2026-12 被下架后改名成 Darner，主程序是一个单文件 darner.exe，" +
                        "没有安装器也没有服务。它自己带 get-d3d12 子命令去取 Direct3D 12 运行时。",
                License = "见项目页",
                HomeUrls = new[] { "https://darner.app/", "https://github.com/tyr0nsur/Darner" },
                UpdateUrls = new[]
                {
                    "https://api.github.com/repos/tyr0nsur/Darner/releases",
                    "https://github.com/tyr0nsur/Darner/releases.atom"
                },
                ProgramRels = new[] { "darner.exe", "bin/darner.exe" },
                EnvPrefixes = new[] { "DARNER_", "VICTORY_" },
                Tail = new string[0],
                ConfigNames = new[] { "darner.toml", "victory.toml" },
                Markers = new[] { "darner.exe", "darner.toml", "scripts/play.ps1" },
                PeStrings = new[] { "DARNER_", "get-d3d12", "darner" },
                MenuKey = "F1",
                Needs = new[]
                {
                    "RTX 20 系及以上；RTX 50 可到 6× 补帧，RTX 40 上限 2×",
                    "内存建议 32 GB 起，并调大页面文件",
                    "Windows 10 上要 Direct3D 12 的 Shader Model 6.6（首次启动会自动取）"
                }
            });

            // ---------------- VIctory（原始项目，Marvisak）
            list.Add(new CoreFamily
            {
                Id = "victory",
                BuiltInId = "",
                Title = "VIctory（原始项目）",
                Vendor = "Marvisak",
                About = "ReVIctory / ReVIctory-ZH / Darner / VIctory Bogdy 都是从它分出去的。命令行是 " +
                        "victory.exe run <游戏exe> --execute，末尾不加收尾参数。",
                License = "GPL-3.0-or-later",
                HomeUrls = new string[0],
                UpdateUrls = new string[0],
                ProgramRels = new[] { "victory.exe" },
                EnvPrefixes = new[] { "VICTORY_" },
                Tail = new string[0],
                ConfigNames = new[] { "victory.toml" },
                Markers = new[] { "victory.exe", "victory.toml", ".victory-root" },
                PeStrings = new[] { "VICTORY_NVIDIA", "victory.toml" },
                MenuKey = "手柄 LB + 十字键右"
            });

            return list.ToArray();
        }
        public static CoreFamily Find(string id)
        {
            foreach (CoreFamily f in All)
                if (string.Equals(f.Id, id, StringComparison.OrdinalIgnoreCase)) return f;
            return null;
        }

        /// <summary>按内置内核 ID 找家族（bogdy / larp-amd-mousse 之类没有单独家族时回落到 larp）。</summary>
        public static CoreFamily FindByBuiltIn(string builtInId)
        {
            foreach (CoreFamily f in All)
                if (string.Equals(f.BuiltInId, builtInId, StringComparison.OrdinalIgnoreCase)) return f;
            if (builtInId != null && builtInId.StartsWith("larp", StringComparison.OrdinalIgnoreCase)) return Find("larp");
            if (builtInId != null && builtInId.StartsWith("doomsday", StringComparison.OrdinalIgnoreCase)) return Find("doomsday");
            if (builtInId != null && builtInId.StartsWith("revictory", StringComparison.OrdinalIgnoreCase)) return Find("revictory");
            return null;
        }

        /// <summary>把家族经验变成一个 CoreDef（给未知内核当模板用）。</summary>
        public static CoreDef ToDef(CoreFamily f, string id)
        {
            if (f == null) return null;
            var d = new CoreDef
            {
                Id = string.IsNullOrEmpty(id) ? f.Id : id,
                Title = f.Title,
                Vendor = f.Vendor,
                About = f.About,
                License = f.License,
                HomeUrl = f.HomeUrls.Length > 0 ? f.HomeUrls[0] : string.Empty,
                UpdateUrls = (string[])f.UpdateUrls.Clone(),
                EnvPrefix = f.EnvPrefixes.Length > 0 ? f.EnvPrefixes[0] : "LARP_",
                ProgramRel = f.ProgramRels.Length > 0 ? f.ProgramRels[0] : string.Empty,
                Fingerprints = (string[])f.Markers.Clone(),
                CanDirectLaunch = f.CanDirectLaunch,
                LaunchNote = f.LaunchNote,
                ConfigFiles = (string[])f.ConfigNames.Clone(),
                DataRel = f.DataRel,
                CacheRel = f.CacheRel,
                LogsRel = f.LogsRel,
                RunVerb = f.RunVerb,
                Tail = (string[])f.Tail.Clone(),
                MenuOnly = f.Needs
            };
            return d;
        }
    }
}
