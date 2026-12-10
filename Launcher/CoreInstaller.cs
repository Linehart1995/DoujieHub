using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 内核的下载与安装。
    ///
    /// 安装不只是「把文件解进去」：装完还要把目录结构按启动器的规矩摆好——
    ///   · mods\ 换成指向统一模组库的目录联接（所有内核读同一份模组）
    ///   · cache\ 和 logs\ 挪到启动器根的 cache\&lt;内核ID&gt;\（不占内核目录）
    ///   · data\（存档 / 游戏设置）没有就建一个
    ///   · 旧版本先整包备份到 backups\cores\
    /// 这样内核自己读它该读的文件时，路径和启动器管的是同一套。
    /// </summary>
    internal static class CoreInstaller
    {
        public const string MarkerName = ".core-id.txt";

        // ---------------------------------------------------------------- 下载

        /// <summary>带进度和取消的下载。返回 null 表示成功，否则是错误说明。</summary>
        public static string Download(string url, string dest, Action<double, long, long> progress,
                                      CancellationToken token, out long totalBytes)
        {
            totalBytes = 0;
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) DoujieSuperGTA/1.1";
                req.Timeout = 30000;
                req.ReadWriteTimeout = 60000;
                req.AllowAutoRedirect = true;

                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    totalBytes = resp.ContentLength;
                    Fs.EnsureParent(dest);
                    using (Stream src = resp.GetResponseStream())
                    using (var fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                    {
                        var buf = new byte[1 << 16];
                        long done = 0;
                        int read;
                        while ((read = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            token.ThrowIfCancellationRequested();
                            fs.Write(buf, 0, read);
                            done += read;
                            if (progress != null)
                                progress(totalBytes > 0 ? (double)done / totalBytes : 0d, done, totalBytes);
                        }
                    }
                }
                return null;
            }
            catch (OperationCanceledException)
            {
                try { if (File.Exists(dest)) File.Delete(dest); } catch (Exception) { }
                return "已取消。";
            }
            catch (Exception ex)
            {
                try { if (File.Exists(dest)) File.Delete(dest); } catch (Exception) { }
                return "下载失败：" + ex.Message;
            }
        }

        // ---------------------------------------------------------------- 安装

        public sealed class InstallResult
        {
            public bool Ok;
            public string Message = string.Empty;
            public string Root = string.Empty;
            public CoreIdentity Identity;
            public string BackupPath = string.Empty;
            public readonly List<string> Steps = new List<string>();
        }

        /// <summary>
        /// 把一个包（zip / 文件夹 / 单文件）装成 <paramref name="coreId"/> 这个内核。
        /// 装之前会先识别它到底是什么；如果识别出来是别的内核，调用方应该先问用户。
        /// </summary>
        public static InstallResult Install(AppPaths paths, string packagePath, string coreId,
                                           string targetDir, Action<string> log)
        {
            var res = new InstallResult();
            string work = Path.Combine(Path.GetTempPath(), "doujie-core-work-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(work);

                CoreIdentity id = CoreIdentify.Identify(packagePath, work, log);
                res.Identity = id;
                if (string.IsNullOrEmpty(id.Root) || !Directory.Exists(id.Root))
                {
                    res.Message = "没能从这个包里解出可用的目录。" +
                                  (id.Warnings.Count > 0 ? "\r\n" + string.Join("\r\n", id.Warnings.ToArray()) : string.Empty);
                    return res;
                }

                if (string.IsNullOrEmpty(targetDir))
                    targetDir = Path.Combine(paths.CoresRoot, Fs.SafeName(coreId));

                // ---- 旧版本先备份
                if (Directory.Exists(targetDir))
                {
                    try
                    {
                        string dir = Path.Combine(paths.BackupsRoot, "cores");
                        Fs.EnsureDir(dir);
                        string zip = Path.Combine(dir, Fs.SafeName(coreId) + "-" +
                                                  DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip");
                        CoreData.BackupCoreDir(paths, coreId, targetDir);
                        res.BackupPath = zip;
                        res.Steps.Add("旧版本已备份到 " + zip);
                    }
                    catch (Exception ex)
                    {
                        res.Steps.Add("旧版本备份失败（继续安装）：" + ex.Message);
                    }
                }

                // ---- 装进去
                // 必须用不跟联接的删法：内核目录里的 data\ / mods\ 指着共用目录，
                // 普通递归删除会把共用游戏数据和整个模组库一起清掉。
                CoreData.SafeDeleteDirectory(targetDir);
                Fs.EnsureDir(targetDir);
                Fs.CopyDirectory(id.Root, targetDir, true);
                res.Root = targetDir;
                res.Steps.Add("文件已复制到 " + targetDir);

                // ---- 目录结构规范化
                NormalizeLayout(paths, targetDir, coreId, id, res.Steps);

                // ---- 装完复核一遍
                CoreIdentity after = CoreIdentify.IdentifyDirectory(targetDir, null);
                if (string.IsNullOrEmpty(after.ProgramRel) || !File.Exists(Path.Combine(targetDir, after.ProgramRel.Replace('/', '\\'))))
                {
                    res.Message = "装进去了，但没找到主程序（" + (after.ProgramRel ?? "无") + "）。" +
                                  "可以在列表里点「手动解析」重新识别，或者手动指定主程序。";
                    res.Ok = true;
                    res.Identity = after;
                    return res;
                }

                res.Ok = true;
                res.Identity = after;
                // 包里没有版本文件时，回落到包名里的版本号（bogdy 的 build-info.json 只有构建时间）
                if ((string.IsNullOrEmpty(after.Version) || after.Version == "未知版本") &&
                    !string.IsNullOrEmpty(id.Version) && id.Version != "未知版本")
                {
                    after.Version = id.Version;
                    res.Steps.Add("目录里没有版本文件，版本取自包名：" + id.Version);
                }
                res.Message = "已装好「" + coreId + "」" + (string.IsNullOrEmpty(after.Version) ? "" : "（" + after.Version + "）");
                return res;
            }
            catch (Exception ex)
            {
                res.Message = "安装失败：" + ex.Message;
                return res;
            }
            finally
            {
                try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception) { }
            }
        }

        /// <summary>
        /// 把一个内核目录按启动器的规矩摆好。装新内核、更新内核、以及「移动安装目录」之后都会调它。
        /// </summary>
        public static void NormalizeLayout(AppPaths paths, string coreDir, string coreId,
                                           CoreIdentity id, List<string> steps)
        {
            if (string.IsNullOrEmpty(coreDir) || !Directory.Exists(coreDir)) return;

            // ---- data\：存档和游戏设置。全部内核共用 <启动器根>\gamedata\，
            //      内核自带的 data\ 先并进去，再换成联接 —— 换内核不用搬档。
            string dataRel = id != null && !string.IsNullOrEmpty(id.DataRel) ? id.DataRel : "data";
            try
            {
                CoreData.LinkResult link = CoreData.LinkGameData(paths, coreDir, dataRel);
                if (steps != null)
                {
                    foreach (string s in link.Steps) steps.Add(s);
                    if (!link.Ok) steps.Add("共用游戏数据没接上（" + link.Message + "），已退回每个内核各用各的 data\\");
                }
            }
            catch (Exception ex)
            {
                if (steps != null) steps.Add("共用游戏数据没接上（" + ex.Message + "），已退回每个内核各用各的 data\\");
            }

            // ---- 该内核自己的设置文件：收编一份到 coresettings\<内核名>\
            try
            {
                var probe = new InstalledCore
                {
                    Def = CoreRegistry.Find(coreId),
                    Root = coreDir,
                    Ready = true
                };
                if (probe.Def != null)
                {
                    CoreData.SettingsResult ad = CoreData.AdoptCoreSettings(paths, probe);
                    if (steps != null && ad.Ok) steps.Add("设置文件已收编 " + ad.Steps.Count + " 个到 coresettings\\" + coreId + "\\");

                    // 启动器自己管的那一个配置文件（def.SettingsFile）再按「配置文件放在哪」那张卡的规矩收编一次：
                    // 备份 → 放进共用目录 → 内核目录那份换成硬链接。这样装完就是「一个路径」的状态，
                    // 不用等分析完再弹窗问一遍。
                    try
                    {
                        if (!string.IsNullOrEmpty(probe.Def.SettingsFile) &&
                            !CoreSettings.IsAdopted(paths, null, coreId))
                        {
                            // 包里没带这个文件（比如 1.3.0 Mousse 没有 options.ini）：先按内核自己的路径建一个空的，
                            // 走的是和「内核选项」页完全相同的那个入口。
                            CoreSettings.OptionsPath(paths, null, probe, probe.Def);
                            string msg = CoreSettings.Adopt(paths, null, probe, probe.Def);
                            if (steps != null && msg != null) steps.Add(msg);
                        }
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }

            // ---- cache\ / logs\：挪到启动器根的 cache\<内核ID>\
            try
            {
                string moved = AppPaths.RelocateCoreCache(paths.ExeDir, coreId);
                if (!string.IsNullOrEmpty(moved) && steps != null) steps.Add("缓存 / 日志已外迁：" + moved);
            }
            catch (Exception) { }

            // ---- mods\：换成指向统一模组库的联接
            try
            {
                string mods = Path.Combine(coreDir, "mods");
                bool isLink = false;
                try
                {
                    var info = new DirectoryInfo(mods);
                    isLink = Directory.Exists(mods) && (info.Attributes & FileAttributes.ReparsePoint) != 0;
                }
                catch (Exception) { }

                if (!isLink && Directory.Exists(paths.ModLibraryRoot))
                {
                    if (Directory.Exists(mods))
                    {
                        // 内核自带的模组先并进统一库，再换成联接
                        try
                        {
                            foreach (string entry in Directory.GetFileSystemEntries(mods))
                            {
                                string name = Path.GetFileName(entry);
                                string dest = Path.Combine(paths.ModLibraryRoot, name);
                                if (File.Exists(dest) || Directory.Exists(dest)) continue;
                                if (Directory.Exists(entry)) Directory.Move(entry, dest);
                                else File.Move(entry, dest);
                            }
                            Directory.Delete(mods, true);
                            if (steps != null) steps.Add("内核自带的 mods\\ 已并进统一模组库");
                        }
                        catch (Exception) { }
                    }
                    if (!Directory.Exists(mods))
                    {
                        if (CreateJunction(mods, paths.ModLibraryRoot))
                        {
                            if (steps != null) steps.Add("mods\\ 已换成指向统一模组库的联接");
                        }
                    }
                }
            }
            catch (Exception) { }

            // ---- 内核 ID 标记：以后「移动安装目录」和识别都靠它
            try
            {
                Fs.WriteAllTextAtomic(Path.Combine(coreDir, MarkerName),
                    "id = " + coreId + "\r\n" +
                    "installed_at = " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "\r\n");
            }
            catch (Exception) { }

            // ---- 该内核自己的备份目录
            try
            {
                Fs.EnsureDir(Path.Combine(paths.BackupsRoot, "cores"));
            }
            catch (Exception) { }
        }

        public static bool CreateJunction(string link, string target)
        {
            try
            {
                var psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit(15000);
                    return p.ExitCode == 0 && Directory.Exists(link);
                }
            }
            catch (Exception) { return false; }
        }

        // ---------------------------------------------------------------- 备份 / 恢复

        public static List<string> ListBackups(AppPaths paths, string coreId)
        {
            var list = new List<string>();
            string dir = Path.Combine(paths.BackupsRoot, "cores");
            if (!Directory.Exists(dir)) return list;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.zip"))
                {
                    string name = Path.GetFileName(f);
                    if (string.IsNullOrEmpty(coreId) ||
                        name.StartsWith(Fs.SafeName(coreId) + "-", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("all-cores-", StringComparison.OrdinalIgnoreCase))
                        list.Add(f);
                }
                list.Sort();
                list.Reverse();
            }
            catch (Exception) { }
            return list;
        }

        /// <summary>从备份 zip 恢复一个内核（先备份当前版本）。</summary>
        public static string Restore(AppPaths paths, string coreId, string targetDir, string backupZip,
                                     Action<string> log)
        {
            try
            {
                if (!File.Exists(backupZip)) return "备份文件不在：" + backupZip;
                if (string.IsNullOrEmpty(targetDir)) targetDir = Path.Combine(paths.CoresRoot, Fs.SafeName(coreId));

                if (Directory.Exists(targetDir))
                {
                    string dir = Path.Combine(paths.BackupsRoot, "cores");
                    Fs.EnsureDir(dir);
                    string zip = Path.Combine(dir, Fs.SafeName(coreId) + "-恢复前-" +
                                              DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip");
                    try { CoreData.BackupCoreDir(paths, coreId, targetDir); } catch (Exception) { }
                    CoreData.SafeDeleteDirectory(targetDir);
                }

                string work = Path.Combine(Path.GetTempPath(), "doujie-restore-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(work);
                ZipFile.ExtractToDirectory(backupZip, work);

                string real = work;
                CoreIdentity id = CoreIdentify.IdentifyDirectory(work, log);
                if (!string.IsNullOrEmpty(id.Root) && Directory.Exists(id.Root)) real = id.Root;

                Fs.EnsureDir(targetDir);
                Fs.CopyDirectory(real, targetDir, true);
                try { Directory.Delete(work, true); } catch (Exception) { }

                NormalizeLayout(paths, targetDir, coreId, id, null);
                return null;
            }
            catch (Exception ex)
            {
                return "恢复失败：" + ex.Message;
            }
        }

        /// <summary>把一个内核目录搬到别处（搬完仍然按启动器的规矩挂好 mods / cache）。</summary>
        public static string MoveInstallDir(AppPaths paths, string coreId, string from, string to, Action<string> log)
        {
            try
            {
                if (string.IsNullOrEmpty(from) || !Directory.Exists(from)) return "原来的目录不在：" + from;
                if (string.IsNullOrEmpty(to)) return "没有给新目录。";
                to = Path.GetFullPath(to);

                if (Directory.Exists(to))
                {
                    if (Directory.GetFileSystemEntries(to).Length > 0) return "目标目录不是空的：" + to;
                    Directory.Delete(to, true);
                }
                string parent = Path.GetDirectoryName(to);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);

                Directory.Move(from, to);
                CoreIdentity id = CoreIdentify.IdentifyDirectory(to, log);
                NormalizeLayout(paths, to, coreId, id, null);
                return null;
            }
            catch (Exception ex)
            {
                return "移动失败：" + ex.Message;
            }
        }
    }
}
