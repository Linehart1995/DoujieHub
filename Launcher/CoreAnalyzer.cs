using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 「分析这个内核怎么用」。
    ///
    /// 三层结论，从便宜到贵：
    ///   ① 内置经验 —— 已知内核（larp / jaxe / ReVIctory / ReVIctory-ZH / doomsday / Nerr / Menyoo）
    ///      的启动命令、配置文件、环境变量、更新方式都写死在这里，直接给答案。
    ///   ② 离线分析 —— 未知内核 / 单文件整合包：解析 PE、找内嵌 zip 并解包、抽字符串、
    ///      猜命令行子命令、猜环境变量名、猜配置文件名。全部由启动器自己完成，不需要任何外部工具。
    ///   ③ 联网分析 —— 把项目主页 / README 抓下来，从中提取用法段落，和 ①② 的结论合并。
    ///
    /// 结论会明确标出「这条是内置经验 / 这条是分析出来的 / 这条是联网看到的」。
    /// </summary>
    internal static class CoreAnalyzer
    {
        // ================================================================ 结论模型

        public sealed class Finding
        {
            public string Topic;      // 启动 / 配置 / 环境变量 / 更新 / 解包
            public string Text;
            public string Source;     // 内置经验 / 离线分析 / 联网
            public bool Confirmed;

            public Finding(string topic, string text, string source, bool confirmed)
            {
                Topic = topic; Text = text; Source = source; Confirmed = confirmed;
            }
        }

        public sealed class Report
        {
            public string Title = string.Empty;
            public string Path = string.Empty;
            public bool IsPe;
            public bool IsDotNet;
            public bool HasEmbeddedZip;
            public long FileSize;
            public string Sha = string.Empty;

            public List<Finding> Findings = new List<Finding>();
            public List<string> ExtractedFiles = new List<string>();
            public List<string> Warnings = new List<string>();

            public string ToText()
            {
                var t = new StringBuilder();
                t.AppendLine("文件：" + Path);
                t.AppendLine("大小：" + CoreVault.Fmt(FileSize) + "　SHA " + (Sha.Length > 16 ? Sha.Substring(0, 16) + "…" : Sha));
                t.AppendLine("类型：" + (IsDotNet ? ".NET 程序集" : IsPe ? "原生 PE" : "非 PE（可能是脚本 / 压缩包 / 数据）"));
                if (HasEmbeddedZip) t.AppendLine("内嵌压缩包：是（可以解包）");
                t.AppendLine();

                string last = null;
                foreach (Finding f in Findings)
                {
                    if (f.Topic != last)
                    {
                        if (last != null) t.AppendLine();
                        t.AppendLine("【" + f.Topic + "】");
                        last = f.Topic;
                    }
                    t.AppendLine("  " + (f.Confirmed ? "✔" : "?") + " " + f.Text + "　〔" + f.Source + "〕");
                }

                if (ExtractedFiles.Count > 0)
                {
                    t.AppendLine();
                    t.AppendLine("【解包出来的文件】（前 40 个）");
                    int n = 0;
                    foreach (string s in ExtractedFiles)
                    {
                        if (n++ >= 40) { t.AppendLine("  … 共 " + ExtractedFiles.Count + " 个"); break; }
                        t.AppendLine("  · " + s);
                    }
                }

                if (Warnings.Count > 0)
                {
                    t.AppendLine();
                    t.AppendLine("【需要你注意】");
                    foreach (string w in Warnings) t.AppendLine("  · " + w);
                }
                return t.ToString().TrimEnd();
            }
        }

        // ================================================================ 内置经验

        public sealed class KnowHow
        {
            public string Id;
            public string Title;
            public string Launch;
            public string Config;
            public string Env;
            public string Update;
            public string Notes;
        }

        public static readonly KnowHow[] BuiltIn =
        {
            new KnowHow
            {
                Id = "larp",
                Title = "LARP 官方 A 卡分支",
                Launch = "bin\\larp.exe run <游戏exe> --execute [附加参数] -- -skipToIIS",
                Config = "options.ini（只有 4 个键：frame_rate / stream_budget / fsr_fg_version / menu_style）；controls.ini；larp-channel.txt；game-dir.txt",
                Env = "LARP_* 系列（帧率、预载线程、管线预建、补帧后端等）",
                Update = "GitHub Releases：larpcity/larp",
                Notes = "启动器原生支持，分支切换在「配置档」页。options.ini 可收编进 coresettings\\larp\\。"
            },
            new KnowHow
            {
                Id = "larp-amd-fork",
                Title = "LARP · AMD 社区分支",
                Launch = "bin\\larp.exe run <游戏exe> --execute [附加参数] -- -skipToIIS",
                Config = "options.ini（23 个键，含 darner_mouse / bindings_only / prompts 这类菜单和输入项）；controls.ini；game-dir.txt",
                Env = "LARP_*（和官方同一套前缀，但认的键比官方多）",
                Update = "GitHub Releases：iceboerg00/larp-amd；镜像在 git.gtahub.st/github/iceboerg00--larp-amd",
                Notes = "同是 LARP 系但 options.ini 和官方完全不同，启动器各读各的，不共用。"
            },
            new KnowHow
            {
                Id = "larp-nvidia",
                Title = "LARP · 官方 N 卡分支",
                Launch = "bin\\larp.exe run <游戏exe> --execute [附加参数] -- -skipToIIS",
                Config = "options.ini（只有 frame_rate / stream_budget 两个键）；controls.ini；game-dir.txt",
                Env = "LARP_*",
                Update = "GitHub Releases：larpcity/larp",
                Notes = "options.ini 比 A 卡分支还少，Catalog 里大部分项它不认。"
            },
            new KnowHow
            {
                Id = "larp-amd-mousse",
                Title = "LARP · 官方 A 卡 1.3.0（Mousse 汉化）",
                Launch = "bin\\larp.exe run <游戏exe> --console <series-x|series-s> --execute [--stream-budget N] -- -skipToIIS（工作目录 bin\\）",
                Config = "options.ini（1.3.0 只认 frame_rate / stream_budget，wave_lanes 被忽略，写别的键内核会报错）；controls.ini；truekeys\\truekeys.ini；game-dir.txt",
                Env = "LARP_*（1.3.0 认 LARP_INITIAL_FRAME_RATE / LARP_TRUEKEYS / LARP_PIPELINE_WAIT_MS / LARP_FSR_FG_VERSION / LARP_CONTROLS_INI；没有 LARP_PIPELINE_PRELOAD / LARP_DSP_PASSTHROUGH / LARP_LOG_DEBUG / LARP_DLSSG_UNLOCK）",
                Update = "GitHub Releases：larpcity/larp（1.3.0-amd r2.46）",
                Notes = "自带 Menyoo 3.4.1（bin\\dxgi.dll 代理）和 xemfg 多帧生成解锁（菜单键在 bin\\RTX40MFG-UI.ini）；options.ini 现在可以收编进 coresettings\\larp-amd-mousse\\。"
            },
            new KnowHow
            {
                Id = "nerr",
                Title = "Nerr v5 · Mousse 汉化",
                Launch = "runtime\\bin\\larp.exe run <游戏exe> --execute --console <series-x|series-s> [--stream-budget N] -- -skipToIIS（工作目录 runtime\\）",
                Config = "runtime\\options.ini（44 项：console_model / stream_budget / frame_rate / pipeline_preload / native_truekeys / hdr_larp / mfg_unlocker …）；runtime\\controls.ini；runtime\\game-dir.txt；runtime\\cache-dir-v5.txt",
                Env = "LARP_*（启动器按 v5 的规则把 options.ini 翻译成环境变量；MENYOO_ / RESHADE_ 归 v5 自己管）",
                Update = "单文件整合包，没有公开发布页；启动器不给更新地址，免得把汉化版换成原版",
                Notes = "自带独立缓存 runtime\\cache-v5（Series S 用 cache-v5\\profiles\\series-s）、内置 Menyoo 3.4.1、HDR 插件，" +
                        "多帧生成解锁要自己放 runtime\\bin\\mfg\\mfgunlocker.dll。options.ini 可收编进 coresettings\\nerr\\。"
            },
            new KnowHow
            {
                Id = "jaxe",
                Title = "jaxe",
                Launch = "bin\\jaxe.exe run <游戏exe> --execute [附加参数] -- -skipToIIS（和 LARP 完全同构）",
                Config = "bin\\bindings.ini（35 项：7 个设置 + 28 个键位，全归「按键设置」页）；它还会写游戏自己的 settings.ini",
                Env = "JAXE_* 共 43 个（帧率、分辨率、超分、补帧、显示模式、提示图标等）",
                Update = "Gitea：git.gtahub.st/MrEikka/jaxe",
                Notes = "自带的 jaxe.ps1 只是把设置翻译成环境变量，启动器可以越过它直接起游戏。"
            },
            new KnowHow
            {
                Id = "revictory",
                Title = "ReVIctory",
                Launch = "victory.exe run <游戏exe> --execute [--console <串口>]（注意：末尾没有 -- -skipToIIS）",
                Config = "没有可管的配置文件：victory.example.toml 只有 [paths] 段，选项全走命令行（-Fsr3 / -Fsr4K / -FrameGen / -Dlss / -DlssFrameGen）",
                Env = "VICTORY_* 约 700 个，绝大多数是内部调优/调试旋钮；VICTORY_CONFIG 可指定别的配置文件",
                Update = "GitHub Releases：ReTerryDavis/ReVIctory；镜像在 git.gtahub.st/github/ReTerryDavis--ReVIctory",
                Notes = "面向 RDNA 4；play.ps1 默认会先 victory warm --used 预热管线，启动器直接起时不跑这一步。收编不适用。"
            },
            new KnowHow
            {
                Id = "revictory-zh",
                Title = "ReVIctory-ZH（汉化版）",
                Launch = "和原版完全一样：victory.exe run <游戏exe> --execute",
                Config = "没有可管的配置文件（和原版一致）",
                Env = "VICTORY_*（和原版一致）",
                Update = "GitHub Releases：remembering7896/ReVIctory-ZH（比原版慢）",
                Notes = "两个都装上，原版有新版就先用原版更稳。收编不适用。"
            },
            new KnowHow
            {
                Id = "doomsday",
                Title = "Doomsday",
                Launch = "bin\\doomsday.exe run <游戏exe> --execute [--list-pipelines] [--console <串口>] [--stream-budget N] -- -skipToIIS",
                Config = "没有可管的配置文件：目录里只有 licenses\\，选项只能靠环境变量和命令行",
                Env = "DOOMSDAY_*（缓存、数据、FSR/DLSS 路径、分辨率、输入脚本等）",
                Update = "见包内说明；git.gtahub.st 上没有这个项目",
                Notes = "拒绝在含 .doomsday-root 的目录运行。收编不适用。"
            },
            new KnowHow
            {
                Id = "victory-bogdy",
                Title = "BY BOGDY 6 PC EDITION",
                Launch = "victory-amd.exe（它自己带启动器，启动器这边直接调主程序）",
                Config = "scripts\\default-settings.ini（123 项：picture 28 / untested 81 / controls 14，每项注释里都写了 Values 和生效时机）",
                Env = "BOGDY_*",
                Update = "GitHub Releases：ByBogdy/victory-bogdy；镜像在 git.gtahub.st/github/ByBogdy--victory-bogdy",
                Notes = "它自己的游戏内菜单不是 LARP 的 F10；settings.ini 是游戏自己的设置，所有内核共用。"
            }
        };

        public static KnowHow Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (KnowHow k in BuiltIn)
                if (string.Equals(k.Id, id, StringComparison.OrdinalIgnoreCase)) return k;
            // doomsday 装出来是 doomsday-amd / doomsday-nvidia 两份，经验只有一条 doomsday。
            foreach (KnowHow k in BuiltIn)
                if (id.StartsWith(k.Id + "-", StringComparison.OrdinalIgnoreCase)) return k;
            return null;
        }

        // ================================================================ 主入口

        /// <summary>分析一个已装内核。</summary>
        public static Report AnalyzeCore(AppPaths paths, InstalledCore core)
        {
            var r = new Report();
            if (core == null) return r;
            r.Title = core.Def.Title;
            r.Path = core.ProgramPath ?? core.Root;

            KnowHow k = Find(core.Def.Id);
            if (k != null)
            {
                r.Findings.Add(new Finding("启动", k.Launch, "内置经验", true));
                r.Findings.Add(new Finding("配置", k.Config, "内置经验", true));
                r.Findings.Add(new Finding("环境变量", k.Env, "内置经验", true));
                r.Findings.Add(new Finding("更新", k.Update, "内置经验", true));
                if (!string.IsNullOrEmpty(k.Notes))
                    r.Findings.Add(new Finding("备注", k.Notes, "内置经验", true));
            }
            else
            {
                r.Findings.Add(new Finding("启动", "未知内核，没有内置经验。请用下面的「分析文件」按钮做离线分析。", "内置经验", false));
            }

            string program = core.ProgramPath;
            if (!string.IsNullOrEmpty(program) && File.Exists(program))
                AnalyzeFileInto(r, program, false);

            return r;
        }

        /// <summary>分析任意一个文件（单文件整合包、未知 exe、压缩包都可以）。</summary>
        public static Report AnalyzeFile(string path, string extractTo)
        {
            var r = new Report();
            r.Path = path;
            r.Title = Path.GetFileName(path);
            if (!File.Exists(path))
            {
                r.Warnings.Add("文件不存在：" + path);
                return r;
            }
            AnalyzeFileInto(r, path, true, extractTo);
            return r;
        }

        private static void AnalyzeFileInto(Report r, string path, bool deep, string extractTo = null)
        {
            byte[] data;
            try { data = File.ReadAllBytes(path); }
            catch (Exception ex) { r.Warnings.Add("读不了文件：" + ex.Message); return; }

            r.FileSize = data.LongLength;
            r.Sha = Sha256(data);

            // ---- PE?
            if (data.Length > 0x40 && data[0] == 'M' && data[1] == 'Z')
            {
                r.IsPe = true;
                r.IsDotNet = IsDotNet(data);
                r.Findings.Add(new Finding("文件类型",
                    r.IsDotNet ? "这是 .NET 程序集，可以用反射读出全部类型和方法名（相当于轻度反编译）"
                               : "这是原生 PE 程序，只能读节表、导入表和字符串",
                    "离线分析", true));
                DumpPe(r, data);
            }
            else
            {
                r.Findings.Add(new Finding("文件类型", "不是 PE，可能是脚本 / 压缩包 / 数据文件", "离线分析", false));
            }

            // ---- 内嵌 zip（单文件整合包 / SFX）
            int zipAt = FindZip(data);
            if (zipAt >= 0)
            {
                r.HasEmbeddedZip = true;
                r.Findings.Add(new Finding("解包",
                    "在偏移 0x" + zipAt.ToString("X") + " 找到内嵌的 zip（单文件整合包）", "离线分析", true));
                if (deep) Extract(r, data, zipAt, extractTo);
            }

            // ---- 字符串分析
            AnalyzeStrings(r, data, deep);
        }

        // ================================================================ PE

        private static bool IsDotNet(byte[] d)
        {
            try
            {
                int pe = BitConverter.ToInt32(d, 0x3C);
                if (pe < 0 || pe + 0x100 > d.Length) return false;
                int opt = pe + 24;
                if (opt + 0x70 > d.Length) return false;
                // DataDirectory[14] = CLR header
                int clrRva = BitConverter.ToInt32(d, opt + 0xE8);
                return clrRva != 0;
            }
            catch (Exception) { return false; }
        }

        private static void DumpPe(Report r, byte[] d)
        {
            try
            {
                int pe = BitConverter.ToInt32(d, 0x3C);
                int numSec = BitConverter.ToUInt16(d, pe + 6);
                int optSize = BitConverter.ToUInt16(d, pe + 20);
                int secBase = pe + 24 + optSize;

                var names = new List<string>();
                for (int i = 0; i < numSec; i++)
                {
                    int o = secBase + i * 40;
                    if (o + 40 > d.Length) break;
                    string n = Encoding.ASCII.GetString(d, o, 8).TrimEnd('\0', ' ');
                    int vsize = BitConverter.ToInt32(d, o + 8);
                    int rsize = BitConverter.ToInt32(d, o + 16);
                    names.Add(n + "（" + CoreVault.Fmt(vsize) + "）");
                }
                r.Findings.Add(new Finding("文件类型", "节表：" + string.Join("、", names.ToArray()), "离线分析", true));
            }
            catch (Exception) { }
        }

        // ================================================================ zip

        private static int FindZip(byte[] d)
        {
            // 找第一个本地文件头 PK\x03\x04
            for (int i = 0; i + 4 < d.Length; i++)
            {
                if (d[i] == 'P' && d[i + 1] == 'K' && d[i + 2] == 3 && d[i + 3] == 4)
                {
                    // 后面得跟着像样的文件名长度
                    if (i + 30 > d.Length) return -1;
                    int nameLen = BitConverter.ToUInt16(d, i + 26);
                    if (nameLen <= 0 || nameLen > 512) continue;
                    return i;
                }
            }
            return -1;
        }

        private static void Extract(Report r, byte[] d, int zipAt, string extractTo)
        {
            try
            {
                if (string.IsNullOrEmpty(extractTo))
                    extractTo = Path.Combine(Path.GetTempPath(), "doujie-unpack", Path.GetFileNameWithoutExtension(r.Path));

                Directory.CreateDirectory(extractTo);

                using (var ms = new MemoryStream(d, zipAt, d.Length - zipAt))
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(e.Name)) continue;   // 目录项
                        string target = Path.Combine(extractTo, e.FullName.Replace('/', '\\'));
                        string full = Path.GetFullPath(target);
                        if (!full.StartsWith(Path.GetFullPath(extractTo), StringComparison.OrdinalIgnoreCase))
                        {
                            r.Warnings.Add("跳过越界路径：" + e.FullName);
                            continue;
                        }
                        Directory.CreateDirectory(Path.GetDirectoryName(full));
                        e.ExtractToFile(full, true);
                        r.ExtractedFiles.Add(e.FullName + "　" + CoreVault.Fmt(e.Length));
                    }
                }

                r.Findings.Add(new Finding("解包", "已解出 " + r.ExtractedFiles.Count + " 个文件到：" + extractTo, "离线分析", true));

                // 解出来后如果有 exe / 配置模板，追加分析
                try
                {
                    foreach (string f in Directory.GetFiles(extractTo, "*.exe", SearchOption.AllDirectories))
                    {
                        r.Findings.Add(new Finding("解包", "包里有个可执行文件：" + Path.GetFileName(f), "离线分析", true));
                        break;
                    }
                    foreach (string f in Directory.GetFiles(extractTo, "*.toml", SearchOption.AllDirectories))
                        r.Findings.Add(new Finding("配置", "包里带了配置模板：" + Path.GetFileName(f), "离线分析", true));
                    foreach (string f in Directory.GetFiles(extractTo, "*.ini", SearchOption.AllDirectories))
                        r.Findings.Add(new Finding("配置", "包里带了 ini：" + Path.GetFileName(f), "离线分析", true));
                }
                catch (Exception) { }
            }
            catch (Exception ex)
            {
                r.Warnings.Add("解包失败：" + ex.Message);
            }
        }

        // ================================================================ 字符串

        private static void AnalyzeStrings(Report r, byte[] d, bool deep)
        {
            // 抽 ASCII 字符串
            var ascii = new List<string>();
            var sb = new StringBuilder();
            for (int i = 0; i < d.Length; i++)
            {
                byte b = d[i];
                if (b >= 0x20 && b < 0x7F) { sb.Append((char)b); continue; }
                if (sb.Length >= 5) ascii.Add(sb.ToString());
                sb.Length = 0;
                if (ascii.Count > 200000) break;
            }
            if (sb.Length >= 5) ascii.Add(sb.ToString());

            // ---- 环境变量：全大写下划线、长度 6~40
            var envs = new List<string>();
            var envRe = new Regex(@"^[A-Z][A-Z0-9_]{5,39}$", RegexOptions.Compiled);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string s in ascii)
            {
                if (!envRe.IsMatch(s)) continue;
                if (s.StartsWith("IMAGE_", StringComparison.Ordinal) ||
                    s.StartsWith("RSDS", StringComparison.Ordinal)) continue;
                if (seen.Add(s)) envs.Add(s);
            }
            if (envs.Count > 0)
            {
                int n = Math.Min(envs.Count, 60);
                var pick = new List<string>();
                for (int i = 0; i < n; i++) pick.Add(envs[i]);
                r.Findings.Add(new Finding("环境变量",
                    "扫到 " + envs.Count + " 个像环境变量的名字：" + string.Join("、", pick.ToArray()) +
                    (envs.Count > n ? " …" : ""),
                    "离线分析", false));
            }

            // ---- 命令行子命令 / 参数
            var flags = new List<string>();
            var flagRe = new Regex(@"^--?[a-z][a-z0-9\-]{2,24}$", RegexOptions.Compiled);
            var fseen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string s in ascii)
            {
                if (!flagRe.IsMatch(s)) continue;
                if (fseen.Add(s)) flags.Add(s);
            }
            if (flags.Count > 0)
                r.Findings.Add(new Finding("启动",
                    "扫到这些命令行参数：" + string.Join(" ", flags.ToArray()), "离线分析", false));

            // ---- 配置文件名
            var cfgRe = new Regex(@"^[A-Za-z0-9_\-\.]{2,40}\.(ini|toml|cfg|json|yaml|yml|xml)$", RegexOptions.Compiled);
            var cfgs = new List<string>();
            var cseen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string s in ascii)
            {
                if (!cfgRe.IsMatch(s)) continue;
                if (cseen.Add(s)) cfgs.Add(s);
            }
            if (cfgs.Count > 0)
            {
                int n = Math.Min(cfgs.Count, 30);
                var pick = new List<string>();
                for (int i = 0; i < n; i++) pick.Add(cfgs[i]);
                r.Findings.Add(new Finding("配置",
                    "扫到这些配置文件名：" + string.Join("、", pick.ToArray()) + (cfgs.Count > n ? " …" : ""),
                    "离线分析", false));
            }

            // ---- 用法关键词
            if (deep)
            {
                foreach (string s in ascii)
                {
                    if (s.Length < 20 || s.Length > 200) continue;
                    string low = s.ToLowerInvariant();
                    if (low.Contains("usage") || low.Contains("用法") || low.Contains("--help"))
                    {
                        r.Findings.Add(new Finding("启动", "程序里带了一段用法说明：" + s, "离线分析", false));
                        break;
                    }
                }
            }
        }

        // ================================================================ .NET 反射（轻度反编译）

        /// <summary>如果是 .NET 程序集，列出类型和方法名。</summary>
        public static List<string> ReflectDotNet(string path)
        {
            var list = new List<string>();
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.ReflectionOnlyLoadFrom(path);
                foreach (Type t in asm.GetTypes())
                {
                    list.Add(t.FullName);
                    try
                    {
                        foreach (System.Reflection.MethodInfo m in t.GetMethods(
                            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static |
                            System.Reflection.BindingFlags.DeclaredOnly))
                        {
                            list.Add("    " + m.Name);
                        }
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception ex)
            {
                list.Add("反射失败：" + ex.Message);
            }
            return list;
        }

        // ================================================================ 联网

        /// <summary>抓项目主页 / README，把用法段落提出来。</summary>
        public static List<Finding> Online(string url, Action<string> log)
        {
            var list = new List<Finding>();
            if (string.IsNullOrEmpty(url)) return list;
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "DoujieGTA6Launcher/1.0";
                req.Timeout = 15000;
                req.ReadWriteTimeout = 15000;
                string html;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    html = sr.ReadToEnd();

                string text = StripHtml(html);
                if (text.Length > 20000) text = text.Substring(0, 20000);

                foreach (string line in text.Split('\n'))
                {
                    string t = line.Trim();
                    if (t.Length < 12 || t.Length > 260) continue;
                    string low = t.ToLowerInvariant();
                    if (low.Contains("usage") || low.Contains("how to") || low.Contains("launch") ||
                        low.Contains("run ") || low.Contains("config") || low.Contains("用法") ||
                        low.Contains("启动") || low.Contains("配置") || low.Contains("环境变量"))
                    {
                        list.Add(new Finding("联网", t, "联网", false));
                        if (list.Count >= 25) break;
                    }
                }

                if (list.Count == 0)
                    list.Add(new Finding("联网", "抓到了页面，但没找到明显的用法段落（" + text.Length + " 字符）", "联网", false));

                if (log != null) log("联网分析完成：" + url + "，" + list.Count + " 条");
            }
            catch (Exception ex)
            {
                list.Add(new Finding("联网", "抓取失败：" + ex.Message + "（可能需要代理，或者站点拒绝自动访问）", "联网", false));
            }
            return list;
        }

        private static string StripHtml(string html)
        {
            string s = Regex.Replace(html, @"(?is)<(script|style)[^>]*>.*?</\1>", " ");
            s = Regex.Replace(s, @"(?s)<[^>]+>", "\n");
            s = s.Replace("&nbsp;", " ").Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"");
            s = Regex.Replace(s, @"[ \t]+", " ");
            s = Regex.Replace(s, @"\n\s*\n+", "\n");
            return s;
        }

        // ================================================================ 工具

        private static string Sha256(byte[] data)
        {
            try
            {
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", string.Empty);
            }
            catch (Exception) { return string.Empty; }
        }
    }
}
