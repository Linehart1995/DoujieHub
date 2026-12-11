using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            // 命令行自检：--identify <路径> [--out <文件>] 会把识别结果写出来再退出，不开界面。
            // 给「手动检测」和排错用。
            if (args != null && args.Length >= 2 && args[0] == "--identify")
            {
                RunIdentify(args);
                return;
            }

            // 命令行安装：--install <内核ID> <包路径> [--out <文件>]
            // 走的是和界面里「安装此更新 / 添加内核」完全相同的安装流程（含目录结构规范化）。
            if (args != null && args.Length >= 3 && args[0] == "--install")
            {
                RunInstall(args);
                return;
            }

            // 命令行列版本：--releases <内核ID> [链接序号] [--out <文件>]
            // 走的是界面里「检查更新」同一个解析器，用来验证每个内核的预置链接真的能列出版本。
            if (args != null && args.Length >= 2 && args[0] == "--releases")
            {
                RunReleases(args);
                return;
            }

            // 命令行把各内核的 data\ 接到共用的 gamedata\：--link-data [--out <文件>]
            // 走的是和界面里「接到共用游戏数据」完全相同的流程。
            if (args != null && args.Length >= 1 && args[0] == "--link-data")
            {
                RunLinkData(args);
                return;
            }

            // 命令行预览 / 套用推荐预设：--preset <预设ID|list> [内核ID] [--apply] [--out <文件>]
            // 走的是和使用引导里「看会改哪些项 / 套用这一档」完全相同的解析与写盘路径。
            if (args != null && args.Length >= 2 && args[0] == "--preset")
            {
                RunPreset(args);
                return;
            }

            // 命令行收编内核自己的配置文件：--adopt [all|内核ID] [--out <文件>]
            // 走的是界面里「内核选项 → 配置文件放在哪」那张卡完全相同的收编流程，用来把已装的内核一次收编掉。
            if (args != null && args.Length >= 1 && args[0] == "--adopt")
            {
                RunAdopt(args);
                return;
            }

            // 命令行导出启动计划：--plan [内核ID] [--out <文件>]
            // 走的是「开始游戏」完全相同的那条生成路径（Planner → PlanTweaks → CoreTweaks），只打印不启动。
            if (args != null && args.Length >= 1 && args[0] == "--plan")
            {
                RunPlan(args);
                return;
            }

            // 命令行跑「启动前检查」：--precheck [--out <文件>]
            // 走的是使用引导第 6 步完全相同的那份检查逻辑，用来自检。
            if (args != null && args.Length >= 1 && args[0] == "--precheck")
            {
                RunPrecheck(args);
                return;
            }

            // 命令行更新修改器：--trainer-update <menyoo|worldsmith> [--out <文件>]
            // 走的是「修改器」页里「检查更新 → 下载并更新」完全相同的那条路径（同一个发布解析、同一个下载器、
            // 同一个安装函数），用来验证下载完能不能按 mod 的方式装对，也可以在不开界面时把修改器更到最新版。
            if (args != null && args.Length >= 2 && args[0] == "--trainer-update")
            {
                RunTrainerUpdate(args);
                return;
            }

            // OptiScaler 挂载的命令行入口，和「画质与性能」页那几个按钮走同一个模块：
            //   --optiscaler status
            //   --optiscaler install <内核id> | remove <内核id>
            //   --optiscaler install-all | remove-all
            if (args != null && args.Length >= 2 && args[0] == "--optiscaler")
            {
                RunOptiScaler(args);
                return;
            }

            TrySetDpiAwareness();

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Report(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Report(e.ExceptionObject as Exception);

            try
            {
                Application.Run(new MainWindow());
            }
            catch (Exception ex)
            {
                Report(ex);
            }
        }

        private static void RunIdentify(string[] args)
        {
            string outPath = null;
            for (int i = 2; i + 1 < args.Length; i++)
                if (args[i] == "--out") outPath = args[i + 1];

            var text = new System.Text.StringBuilder();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--out") { i++; continue; }
                string path = args[i];
                text.AppendLine("==================== " + path);
                try
                {
                    string work = Path.Combine(Path.GetTempPath(), "doujie-cli-" + Guid.NewGuid().ToString("N"));
                    CoreIdentity id = CoreIdentify.Identify(path, work);
                    text.AppendLine(id.ToText());
                    try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception) { }
                }
                catch (Exception ex)
                {
                    text.AppendLine("失败：" + ex.Message);
                }
                text.AppendLine();
            }

            if (outPath == null)
                outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "identify.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllText(outPath, text.ToString());
            }
            catch (Exception) { }
        }

        private static void RunInstall(string[] args)
        {
            string coreId = args[1];
            string packagePath = args[2];
            string outPath = null;
            for (int i = 3; i + 1 < args.Length; i++)
                if (args[i] == "--out") outPath = args[i + 1];

            var text = new System.Text.StringBuilder();
            try
            {
                AppPaths paths = AppPaths.FromBaseDirectory();
                var cores = new CoreManager(paths);
                string target = cores.DirOf(coreId);
                text.AppendLine("安装 " + coreId + " ← " + packagePath);
                text.AppendLine("目标目录：" + target);
                CoreInstaller.InstallResult res = CoreInstaller.Install(paths, packagePath, coreId, target,
                    line => text.AppendLine("  " + line));
                text.AppendLine(res.Ok ? "结果：成功" : "结果：失败");
                text.AppendLine(res.Message);
                foreach (string s in res.Steps) text.AppendLine("  · " + s);

                if (res.Ok && CoreCatalog.Find(paths, coreId) == null && CoreRegistry.Find(coreId) == null)
                {
                    CustomCore c = CustomCore.FromIdentity(res.Identity, coreId);
                    c.InstallDir = target;
                    CoreCatalog.Upsert(paths, c);
                    text.AppendLine("已登记成自定义内核。");
                }
            }
            catch (Exception ex)
            {
                text.AppendLine("失败：" + ex);
            }

            if (outPath == null)
                outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "install.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllText(outPath, text.ToString());
            }
            catch (Exception) { }
        }

        private static void RunReleases(string[] args)
        {
            string coreId = args[1];
            string outPath = null;
            int which = 0;
            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--out" && i + 1 < args.Length) { outPath = args[++i]; continue; }
                int n;
                if (int.TryParse(args[i], out n)) which = n;
            }

            var text = new System.Text.StringBuilder();
            try
            {
                AppPaths paths = AppPaths.FromBaseDirectory();
                CoreDef def = CoreRegistry.Find(coreId);
                CustomCore custom = CoreCatalog.Find(paths, coreId);
                var urls = new List<string>();
                if (def != null) urls.AddRange(def.UpdateUrls);
                if (custom != null) foreach (string u in custom.UpdateUrls) if (!urls.Contains(u)) urls.Add(u);

                text.AppendLine("内核：" + coreId + "　预置链接 " + urls.Count + " 条");
                if (urls.Count == 0) text.AppendLine("（没有预置链接）");

                for (int i = 0; i < urls.Count; i++)
                {
                    text.AppendLine();
                    text.AppendLine("[" + i + "] " + urls[i]);
                    if (i != which) { text.AppendLine("    （跳过，只测第 " + which + " 条）"); continue; }
                    try
                    {
                        List<CoreReleases.Release> list = CoreReleases.FetchUrl(urls[i]);
                        text.AppendLine("    列到 " + list.Count + " 个版本");
                        foreach (CoreReleases.Release r in list)
                        {
                            CoreReleases.Asset a = r.Best;
                            text.AppendLine("      · " + r.Display + (a == null ? "　（没有可下的包）" : "　→ " + a.Name + "　" + a.SizeText));
                            if (a == null && !string.IsNullOrEmpty(r.AssetError)) text.AppendLine("        原因：" + r.AssetError);
                        }
                    }
                    catch (Exception ex)
                    {
                        text.AppendLine("    失败：" + ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                text.AppendLine("失败：" + ex);
            }

            if (outPath == null)
                outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "releases.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllText(outPath, text.ToString());
            }
            catch (Exception) { }
        }

        /// <summary>
        /// OptiScaler 挂载的无界面入口。和「画质与性能」页那几个按钮调用的是同一套模块函数，
        /// 所以这里跑通就等于界面上的按钮跑通。
        /// </summary>
        private static void RunOptiScaler(string[] args)
        {
            var text = new System.Text.StringBuilder();
            int code = 0;
            try
            {
                AppPaths paths = AppPaths.FromBaseDirectory();
                string verb = args.Length > 1 ? args[1].ToLowerInvariant() : "status";
                string coreId = args.Length > 2 ? args[2] : null;

                text.AppendLine("载荷目录：" + OptiScalerMount.PayloadRoot(paths));
                text.AppendLine("载荷完整：" + (OptiScalerMount.PayloadReady(paths) ? "是" : "否"));
                text.AppendLine("状态文件：" + OptiScalerMount.StatePath(paths));
                text.AppendLine("记录为启用：" + string.Join(", ", OptiScalerMount.EnabledCores(paths).ToArray()));
                text.AppendLine(OptiScalerMount.Describe(paths));
                text.AppendLine();

                bool ok;
                switch (verb)
                {
                    case "install":
                        text.AppendLine(OptiScalerMount.Install(paths, coreId, out ok));
                        if (!ok) code = 2;
                        break;
                    case "remove":
                        text.AppendLine(OptiScalerMount.Remove(paths, coreId, out ok));
                        if (!ok) code = 2;
                        break;
                    case "install-all":
                        {
                            var log = new List<string>();
                            int n = OptiScalerMount.InstallAll(paths, m => log.Add(m));
                            foreach (string s in log) text.AppendLine("· " + s);
                            text.AppendLine("成功：" + n + " 个内核。");
                        }
                        break;
                    case "remove-all":
                        {
                            var log = new List<string>();
                            int n = OptiScalerMount.RemoveAll(paths, m => log.Add(m));
                            foreach (string s in log) text.AppendLine("· " + s);
                            text.AppendLine("已移除：" + n + " 个内核。");
                        }
                        break;
                    case "restore-all":
                        OptiScalerMount.RestoreAll(paths, s => text.AppendLine("· " + s));
                        text.AppendLine("恢复完成。");
                        break;
                    default:
                        foreach (OptiScalerMount.Mount m in OptiScalerMount.All(paths))
                        {
                            text.AppendLine(m.CoreId + "\t" + m.CoreTitle + "\t" + m.StateText +
                                            "\t启用记录=" + (m.Enabled ? "1" : "0") +
                                            "\t目录=" + m.ProgramDir);
                        }
                        break;
                }

                text.AppendLine();
                text.AppendLine("---- 操作后 ----");
                foreach (OptiScalerMount.Mount m in OptiScalerMount.All(paths))
                {
                    text.AppendLine(m.CoreId + "\t" + m.StateText + "\t目录=" + m.ProgramDir);
                }
            }
            catch (Exception ex)
            {
                text.AppendLine("失败：" + ex);
                code = 1;
            }

            string outPath = null;
            for (int i = 1; i + 1 < args.Length; i++)
                if (args[i] == "--out") outPath = args[i + 1];
            Console.Write(text.ToString());
            if (!string.IsNullOrEmpty(outPath))
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                    File.WriteAllText(outPath, text.ToString(), new System.Text.UTF8Encoding(true));
                }
                catch (Exception) { }
            }
            Environment.ExitCode = code;
        }

        private static void RunLinkData(string[] args)
        {
            string outPath = null;
            for (int i = 1; i + 1 < args.Length; i++)
                if (args[i] == "--out") outPath = args[i + 1];

            var text = new System.Text.StringBuilder();
            try
            {
                AppPaths paths = AppPaths.FromBaseDirectory();
                var cores = new CoreManager(paths);
                text.AppendLine("共用游戏数据目录：" + CoreData.GameDataRoot(paths));
                text.AppendLine();
                foreach (InstalledCore c in cores.List())
                {
                    if (string.IsNullOrEmpty(c.Root) || !Directory.Exists(c.Root)) continue;
                    CoreData.LinkResult r = CoreData.LinkGameData(paths, c.Root, c.Def.DataRel);
                    text.AppendLine((r.Ok ? "✔ " : "✘ ") + c.Def.Title);
                    text.AppendLine("    内核目录：" + c.Root);
                    text.AppendLine("    data\\   ：" + Path.Combine(c.Root, c.Def.DataRel));
                    text.AppendLine("    " + r.Message);
                    foreach (string s in r.Steps) text.AppendLine("      · " + s);
                    text.AppendLine();
                }
                text.AppendLine(CoreData.Describe(paths));
            }
            catch (Exception ex)
            {
                text.AppendLine("失败：" + ex);
            }

            if (outPath == null)
                outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "link-data.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllText(outPath, text.ToString());
            }
            catch (Exception) { }
        }

        private static void RunPreset(string[] args)
        {
            string outPath = null;
            bool apply = false;
            var positional = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--out" && i + 1 < args.Length) { outPath = args[++i]; continue; }
                if (args[i] == "--apply") { apply = true; continue; }
                positional.Add(args[i]);
            }

            var text = new System.Text.StringBuilder();
            try
            {
                AppPaths paths = AppPaths.FromBaseDirectory();
                var settings = new LauncherSettings();
                settings.Load(paths.LauncherIni);
                var prefs = new LauncherPrefs();
                prefs.Load(Path.Combine(paths.StateRoot, "launcher-prefs.ini"));
                CustomEnvStore.Adopt(paths, settings);
                var cores = new CoreManager(paths);

                string coreId = positional.Count >= 2 ? positional[1] : cores.ActiveId;
                text.AppendLine("内核：" + coreId + (cores.Find(coreId) != null ? string.Empty : "（没装）"));
                string scope = TuneDatabase.ScopeNote(coreId);
                if (scope != null) text.AppendLine(scope);
                text.AppendLine();

                if (positional[0] == "list")
                {
                    foreach (TunePreset p in TuneDatabase.All)
                        text.AppendLine(p.Id + "　" + p.Title + "\r\n    " + p.Summary + "\r\n    预计：" + p.Expected);
                }
                else
                {
                    TunePreset preset = TuneDatabase.Find(positional[0]);
                    if (preset == null)
                    {
                        text.AppendLine("没有叫「" + positional[0] + "」的预设。");
                    }
                    else
                    {
                        List<string> lines = TuneDatabase.Preview(preset, paths, settings, prefs, coreId);
                        text.AppendLine("「" + preset.Title + "」会改动 " + lines.Count + " 项：");
                        if (lines.Count == 0) text.AppendLine("（当前设置已经和这一档一致）");
                        foreach (string line in lines) text.AppendLine(line);

                        if (apply)
                        {
                            int changed = TuneDatabase.Apply(preset, paths, settings, prefs, coreId, out List<string> skipped);
                            text.AppendLine();
                            text.AppendLine("已套用：改动 " + changed + " 项，跳过 " + skipped.Count + " 项");
                            foreach (string s in skipped) text.AppendLine("  跳过 " + s);
                        }
                        else
                        {
                            text.AppendLine();
                            text.AppendLine("（只是预览，没有写盘；加 --apply 才会真的改）");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                text.AppendLine("失败：" + ex);
            }

            if (outPath == null)
                outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "preset.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllText(outPath, text.ToString());
            }
            catch (Exception) { }
        }

        private static void RunAdopt(string[] args)
        {
            string outPath = null;
            var positional = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--out" && i + 1 < args.Length) { outPath = args[++i]; continue; }
                positional.Add(args[i]);
            }
            string want = positional.Count > 0 ? positional[0] : "all";

            var text = new System.Text.StringBuilder();
            try
            {
                AppPaths paths = AppPaths.FromBaseDirectory();
                var prefs = new LauncherPrefs();
                prefs.Load(Path.Combine(paths.StateRoot, "launcher-prefs.ini"));
                var cores = new CoreManager(paths);

                foreach (InstalledCore c in cores.List())
                {
                    if (string.IsNullOrEmpty(c.Root) || !Directory.Exists(c.Root)) continue;
                    CoreDef def = c.Def;
                    if (!string.Equals(want, "all", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(def.Id, want, StringComparison.OrdinalIgnoreCase)) continue;

                    text.AppendLine(def.Title + "（" + def.Id + "）");
                    if (string.IsNullOrEmpty(def.SettingsFile))
                    {
                        text.AppendLine("    没有启动器能替它管的配置文件，收编不适用。");
                        text.AppendLine();
                        continue;
                    }

                    // 有的包不带这个文件（比如 1.3.0 Mousse 没有 options.ini）：先按内核自己的路径建一个空文件，
                    // 不然永远没东西可收编。走的是和「内核选项」页完全相同的那个入口。
                    string file = CoreSettings.OptionsPath(paths, prefs, c, def);
                    text.AppendLine("    配置文件：" + (file ?? "（建不出来）"));

                    if (CoreSettings.IsAdopted(paths, prefs, def.Id))
                    {
                        text.AppendLine("    已经收编过了，不用再收。");
                        text.AppendLine();
                        continue;
                    }

                    string why = CoreSettings.WhyNotAdoptable(paths, prefs, c, def);
                    if (why != null)
                    {
                        text.AppendLine("    不能收编：" + why);
                        text.AppendLine();
                        continue;
                    }

                    text.AppendLine("    " + CoreSettings.Adopt(paths, prefs, c, def));
                    text.AppendLine();
                }

                prefs.Save();
            }
            catch (Exception ex)
            {
                text.AppendLine("失败：" + ex);
            }

            if (outPath == null)
                outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "adopt.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllText(outPath, text.ToString());
            }
            catch (Exception) { }
        }

        private static void RunPlan(string[] args)
        {
            string outPath = null;
            var positional = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--out" && i + 1 < args.Length) { outPath = args[++i]; continue; }
                positional.Add(args[i]);
            }
            string want = positional.Count > 0 ? positional[0] : null;

            var text = new System.Text.StringBuilder();
            try
            {
                AppPaths paths = AppPaths.FromBaseDirectory();
                var settings = new LauncherSettings();
                settings.Load(paths.LauncherIni);
                var prefs = new LauncherPrefs();
                prefs.Load(Path.Combine(paths.StateRoot, "launcher-prefs.ini"));
                CustomEnvStore.Adopt(paths, settings);
                var cores = new CoreManager(paths);

                string original = cores.ActiveId;
                bool switched = false;
                if (!string.IsNullOrEmpty(want))
                {
                    if (cores.Find(want) == null) text.AppendLine("没装这个内核：" + want);
                    else { cores.SetActive(want); switched = true; }
                }

                try
                {
                    var adapters = GpuProbe.Enumerate();
                    var primary = GpuProbe.PickPrimary(adapters);
                    Channel channel = Gpu.Resolve(settings.Channel, primary != null ? primary.Vendor : GpuVendor.Unknown);

                    LaunchPlan plan = Planner.BuildPlay(paths, settings, channel, settings.GameDir ?? string.Empty, false);
                    PlanTweaks.Apply(plan, paths, settings, prefs);
                    PlanTweaks.ApplyArgs(plan, paths, prefs);
                    CoreTweaks.Apply(plan, paths, settings, prefs);

                    text.AppendLine("内核：" + cores.ActiveId);
                    text.AppendLine("渠道：" + channel);
                    text.AppendLine("标题：" + plan.Title);
                    text.AppendLine("主程序：" + plan.FileName);
                    text.AppendLine("工作目录：" + plan.WorkingDir);
                    text.AppendLine("命令行：" + plan.CommandLine);
                    text.AppendLine();
                    text.AppendLine("== 环境变量 ==");
                    var keys = new List<string>();
                    foreach (KeyValuePair<string, string> pair in plan.Env) keys.Add(pair.Key);
                    keys.Sort(StringComparer.OrdinalIgnoreCase);
                    foreach (string key in keys) text.AppendLine(key + " = " + plan.Env[key]);
                    if (plan.Notes.Count > 0)
                    {
                        text.AppendLine();
                        text.AppendLine("== 备注 ==");
                        foreach (string note in plan.Notes) text.AppendLine("· " + note);
                    }
                }
                finally
                {
                    // 只是借一下当前内核，导出完必须原样还回去
                    if (switched) cores.SetActive(original);
                }
            }
            catch (Exception ex)
            {
                text.AppendLine("失败：" + ex);
            }

            if (outPath == null)
                outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "plan.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllText(outPath, text.ToString());
            }
            catch (Exception) { }
        }

        private static void RunPrecheck(string[] args)
        {
            string outPath = null;
            for (int i = 1; i + 1 < args.Length; i++)
                if (args[i] == "--out") outPath = args[i + 1];

            var text = new System.Text.StringBuilder();
            try
            {
                TrySetDpiAwareness();
                var win = new MainWindow();
                List<GuidePage.CheckItem> items = GuidePage.RunChecks(win);
                int bad = 0;
                foreach (GuidePage.CheckItem item in items)
                {
                    if (!item.Ok) bad++;
                    text.AppendLine((item.Ok ? "✔ " : "⚠ ") + item.Title);
                    text.AppendLine("    " + item.Detail.Replace("\r\n", "\r\n    "));
                }
                text.AppendLine();
                text.AppendLine(bad == 0 ? "没有问题，可以直接启动游戏。" : "有 " + bad + " 项要处理。");

                // 按键冲突的明细，自检用
                try
                {
                    string coreId = new CoreManager(win.Paths).ActiveId;
                    List<ControlsPage.Conflict> conflicts = ControlsPage.ScanFor(win, coreId);
                    text.AppendLine();
                    text.AppendLine("---- 按键冲突明细（" + conflicts.Count + "）----");
                    foreach (ControlsPage.Conflict c in conflicts)
                        text.AppendLine("· [" + c.Kind + "] " + c.Key + " → " + c.Detail);
                }
                catch (Exception ex) { text.AppendLine("明细失败：" + ex.Message); }
                try { win.Dispose(); } catch (Exception) { }
            }
            catch (Exception ex)
            {
                text.AppendLine("失败：" + ex);
            }

            if (outPath == null)
                outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "precheck.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllText(outPath, text.ToString());
            }
            catch (Exception) { }
        }

        // 命令行更新修改器：--trainer-update <menyoo|worldsmith> [--out <文件>]
        // 和「修改器」页里「检查更新 → 下载并更新」是同一套代码：发布解析、下载器、安装函数全都一样，
        // 只是不开界面。Menyoo 按上游文档的 mods 文件夹模式装进模组库（mods\MenyooDX12.dll + mods\menyooStuff）。
        private static void RunTrainerUpdate(string[] args)
        {
            string which = args[1];
            string outPath = null;
            for (int i = 2; i + 1 < args.Length; i++)
                if (args[i] == "--out") outPath = args[i + 1];

            var text = new System.Text.StringBuilder();
            try
            {
                try
                {
                    System.Net.ServicePointManager.SecurityProtocol =
                        System.Net.SecurityProtocolType.Tls12 | System.Net.SecurityProtocolType.Tls13;
                }
                catch (NotSupportedException)
                {
                    System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
                }

                AppPaths paths = AppPaths.FromBaseDirectory();
                var prefs = new LauncherPrefs();
                prefs.Load(Path.Combine(paths.StateRoot, "launcher-prefs.ini"));

                var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(30) };
                http.DefaultRequestHeaders.Add("User-Agent", "LARP-Launcher/2.0 (+local)");
                var updater = new Updater(paths, http);

                if (string.Equals(which, "menyoo", StringComparison.OrdinalIgnoreCase))
                {
                    text.AppendLine("本机已装：" + (MenyooUpdate.InstalledTag(paths) ?? "（启动器没装过上游版）"));

                    List<GithubRelease> releases = GithubClient.ListReleases(http, MenyooUpdate.Source);
                    if (releases.Count == 0)
                    {
                        text.AppendLine("没有读到上游发布列表。");
                    }
                    else
                    {
                        GithubRelease latest = releases[0];
                        GithubClient.LoadAssets(http, MenyooUpdate.Source, latest);
                        GithubAsset zip = MenyooUpdate.PickAsset(latest);
                        text.AppendLine("上游最新：" + latest.Tag + "　·　" +
                                        (zip != null ? zip.Name + " " + zip.SizeText : "没有找到 Windows x64 压缩包"));
                        if (zip != null)
                        {
                            DownloadResult download = updater.Download(zip.Url, zip.Name, zip.Sha256, null, null);
                            text.AppendLine("下载：" + download.Message);
                            if (download.Ok)
                            {
                                MenyooUpdate.Result result = MenyooUpdate.Install(paths, download.FilePath, latest.Tag, prefs,
                                    line => text.AppendLine("  " + line));
                                text.AppendLine(result.Ok ? "安装：成功" : "安装：失败");
                                text.AppendLine(result.Message);
                                text.AppendLine("  补齐配置键 " + result.ConfigKeysAdded + " 个　·　保留自有文件 " + result.ExtrasKept + " 个");
                                if (!string.IsNullOrEmpty(result.LangNote)) text.AppendLine("  语言：" + result.LangNote);
                                text.AppendLine("  备份：" + result.BackupDir);
                                foreach (string note in result.Parked) text.AppendLine("  停放：" + note);
                            }
                        }
                    }
                }
                else if (string.Equals(which, "worldsmith", StringComparison.OrdinalIgnoreCase))
                {
                    WorldSmithState state = WorldSmith.Probe(paths);
                    text.AppendLine("本机：" + (state.Installed ? "已安装 " : (state.Disabled ? "已停用 " : "未安装 ")) +
                                    Fs.HumanBytes(state.Size) + "　·　" + state.Modified.ToString("yyyy-MM-dd HH:mm"));

                    string tag = null, assetUrl = null, assetSha = null, assetName = null, assetSize = null, pageUrl = null;
                    List<CoreReleases.Release> mirror = WorldSmith.FetchReleases();
                    if (mirror.Count > 0)
                    {
                        CoreReleases.Release latest = mirror[0];
                        CoreReleases.Asset dll = latest.Assets.FirstOrDefault(a =>
                            string.Equals(a.Name, WorldSmith.DllName, StringComparison.OrdinalIgnoreCase));
                        tag = latest.Tag;
                        pageUrl = latest.PageUrl;
                        if (dll != null) { assetName = dll.Name; assetSize = dll.SizeText; assetUrl = dll.Url; }
                        text.AppendLine("来源：git.gtahub.st（Gitea）");
                    }
                    else
                    {
                        List<GithubRelease> releases = GithubClient.ListReleases(http, WorldSmith.Source);
                        if (releases.Count > 0)
                        {
                            GithubRelease latest = releases[0];
                            GithubClient.LoadAssets(http, WorldSmith.Source, latest);
                            GithubAsset dll = latest.Assets.FirstOrDefault(a =>
                                string.Equals(a.Name, WorldSmith.DllName, StringComparison.OrdinalIgnoreCase));
                            tag = latest.Tag;
                            pageUrl = latest.HtmlUrl;
                            if (dll != null) { assetName = dll.Name; assetSize = dll.SizeText; assetUrl = dll.Url; assetSha = dll.Sha256; }
                            text.AppendLine("来源：GitHub（兜底）");
                        }
                    }

                    if (tag == null)
                    {
                        text.AppendLine("没有读到发布列表。");
                    }
                    else
                    {
                        text.AppendLine("最新版本：" + tag + "　·　" +
                                        (assetName != null ? assetName + " " + assetSize : "没有 worldsmith.dll 资产") + "　·　" + pageUrl);
                        if (assetUrl != null)
                        {
                            DownloadResult download = updater.Download(assetUrl, WorldSmith.DllName, assetSha, null, null);
                            text.AppendLine("下载：" + download.Message);
                            if (download.Ok)
                            {
                                string backupDir = Path.Combine(paths.BackupsRoot, "worldsmith",
                                    DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                                Fs.EnsureDir(backupDir);
                                if (File.Exists(state.DllPath)) File.Copy(state.DllPath, Path.Combine(backupDir, WorldSmith.DllName), true);
                                if (File.Exists(state.DisabledPath)) File.Copy(state.DisabledPath, Path.Combine(backupDir, WorldSmith.DisabledName), true);

                                string target = state.Disabled ? state.DisabledPath : state.DllPath;
                                File.Copy(download.FilePath, target, true);
                                text.AppendLine("安装：已覆盖 " + target);
                                text.AppendLine("  备份：" + backupDir);
                            }
                        }
                    }
                }
                else
                {
                    text.AppendLine("只认 menyoo 或 worldsmith。");
                }
            }
            catch (Exception ex)
            {
                text.AppendLine("失败：" + ex);
            }

            if (outPath == null)
                outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs", "trainer-update.txt");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                File.WriteAllText(outPath, text.ToString());
            }
            catch (Exception)
            {
                // 写不出去也不影响已经做完的事
            }
        }

        private static void TrySetDpiAwareness()
        {
            try
            {
                // PER_MONITOR_AWARE_V2
                Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
            }
            catch (Exception)
            {
                try
                {
                    Native.SetProcessDPIAware();
                }
                catch (Exception)
                {
                    // system DPI scaling is fine as a fallback
                }
            }
        }

        private static void Report(Exception ex)
        {
            if (ex == null) return;
            string message = ex.ToString();
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "launcher-crash.log"),
                    "==== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====" + Environment.NewLine +
                    message + Environment.NewLine + Environment.NewLine);
            }
            catch (Exception)
            {
                // nothing else we can do
            }

            try
            {
                MessageBox.Show(message, "豆姐SuperGTA启动器出错", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception)
            {
                // ignore
            }
        }
    }
}
