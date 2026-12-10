using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 中文语音包（story000.rpf）的载入 / 替换 / 备份 / 还原。
    ///
    /// MOD 自带教程只有一句：把包里的 story000.rpf 覆盖到「游戏根目录\pack\story000\」。启动器把这件事
    /// 做成可回退的操作：先拷到同目录的临时文件 → 原文件改名进备份目录 → 临时文件改名到位。
    /// 任何一步失败或被取消，原文件都还在原位，不会留下半个 20 GB 的坏包。
    /// </summary>
    internal static class VoicePack
    {
        public const string TargetRelative = @"pack\story000\story000.rpf";
        private const string Section = "voice";
        private const int Chunk = 4 << 20;

        public sealed class Info
        {
            public string GameDir = string.Empty;
            public string TargetPath = string.Empty;
            public bool TargetExists;
            public long TargetSize;
            public string SourcePath = string.Empty;
            public bool SourceExists;
            public long SourceSize;
            public string InstalledName = string.Empty;
            public string InstalledSize = string.Empty;
            public string InstalledSig = string.Empty;
            public string InstalledAt = string.Empty;
            public string BackupDir = string.Empty;
            /// <summary>目标文件的大小与记录一致（未做完整校验，完整校验用「校验当前文件」）。</summary>
            public bool LooksPatched;
            public string Message = string.Empty;
        }

        public sealed class Result
        {
            public bool Ok;
            public bool Cancelled;
            public string Message = string.Empty;
            public string BackupDir = string.Empty;
            public long Bytes;
        }

        public sealed class Backup
        {
            /// <summary>备份所在的文件夹（就是被替换文件所在的那个目录）。</summary>
            public string Directory;
            /// <summary>备份文件本身（story000.rpf.&lt;时间戳&gt;.bak）。</summary>
            public string File;
            public long Size;
            public DateTime Created;
            public bool HasFile;
        }

        // ---------------------------------------------------------------- paths & state

        public static string StatePath(AppPaths paths)
        {
            return Path.Combine(paths.StateRoot, "voicepack.ini");
        }

        /// <summary>
        /// 备份就放在游戏目录里被替换的那个文件旁边，靠改名识别：
        /// pack\story000\story000.rpf.20261209-031500.bak
        /// 不再往启动器目录里塞，游戏目录自己就是完整的一份。
        /// </summary>
        public const string BackupSuffix = ".bak";

        public static string BackupRoot(string gameDir)
        {
            return Path.GetDirectoryName(TargetPath(gameDir));
        }

        private static string NewBackupFile(string gameDir)
        {
            return TargetPath(gameDir) + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + BackupSuffix;
        }

        private static bool IsBackupFile(string path)
        {
            string name = Path.GetFileName(path);
            return name.StartsWith("story000.rpf.", StringComparison.OrdinalIgnoreCase)
                && name.EndsWith(BackupSuffix, StringComparison.OrdinalIgnoreCase);
        }

        public static string TargetPath(string gameDir)
        {
            return Path.Combine(gameDir, TargetRelative);
        }

        /// <summary>默认语音包载入目录：启动器根的 voicepack。</summary>
        public static string DefaultSourceDir(AppPaths paths)
        {
            return Path.Combine(paths.ExeDir, "voicepack");
        }

        private static void SaveState(AppPaths paths, string key, string value)
        {
            try
            {
                string file = StatePath(paths);
                IniFile ini = IniFile.Load(file);
                ini.Set(Section, key, value ?? string.Empty);
                ini.Save();
            }
            catch (Exception)
            {
                // 状态文件只影响「显示成什么」，不影响文件本身
            }
        }

        public static void RememberSource(AppPaths paths, string source)
        {
            SaveState(paths, "source", source ?? string.Empty);
        }

        public static string RememberedSource(AppPaths paths)
        {
            try { return IniFile.Load(StatePath(paths)).Get(Section, "source", string.Empty); }
            catch (Exception) { return string.Empty; }
        }

        /// <summary>清空记录（自检用，避免沙盒测试污染真实状态）。</summary>
        public static void ClearState(AppPaths paths)
        {
            foreach (string key in new[] { "source", "installed_name", "installed_size", "installed_sig", "installed_at", "backup" })
                SaveState(paths, key, string.Empty);
        }

        // ---------------------------------------------------------------- probe

        public static Info Probe(AppPaths paths, string gameDir, string source)
        {
            var info = new Info
            {
                GameDir = gameDir ?? string.Empty,
                SourcePath = source ?? string.Empty
            };

            if (string.IsNullOrEmpty(gameDir))
            {
                info.Message = "还没有设置游戏目录（到「使用引导」第 3 步把游戏目录指到含 " + AppPaths.TitleExeName + " 的文件夹）。";
            }
            else
            {
                info.TargetPath = TargetPath(gameDir);
                if (File.Exists(info.TargetPath))
                {
                    info.TargetExists = true;
                    info.TargetSize = new FileInfo(info.TargetPath).Length;
                }
                else
                {
                    info.Message = "游戏目录里没有 " + TargetRelative + "。";
                }
            }

            if (!string.IsNullOrEmpty(source) && File.Exists(source))
            {
                info.SourceExists = true;
                info.SourceSize = new FileInfo(source).Length;
            }

            try
            {
                IniFile ini = IniFile.Load(StatePath(paths));
                info.InstalledName = ini.Get(Section, "installed_name", string.Empty);
                info.InstalledSize = ini.Get(Section, "installed_size", string.Empty);
                info.InstalledSig = ini.Get(Section, "installed_sig", string.Empty);
                info.InstalledAt = ini.Get(Section, "installed_at", string.Empty);
                info.BackupDir = ini.Get(Section, "backup", string.Empty);
            }
            catch (Exception)
            {
                // 状态文件坏了就当没装过
            }

            long recorded;
            info.LooksPatched = info.TargetExists && long.TryParse(info.InstalledSize, out recorded) && recorded == info.TargetSize;
            return info;
        }

        public static List<Backup> ListBackups(string gameDir)
        {
            var list = new List<Backup>();
            if (string.IsNullOrEmpty(gameDir)) return list;
            string root = BackupRoot(gameDir);
            if (!Directory.Exists(root)) return list;

            foreach (string file in Directory.GetFiles(root))
            {
                if (!IsBackupFile(file)) continue;
                var entry = new Backup { Directory = root, File = file };
                try
                {
                    FileInfo fi = new FileInfo(file);
                    entry.Created = fi.CreationTime;
                    entry.HasFile = true;
                    entry.Size = fi.Length;
                }
                catch (Exception)
                {
                    // 读不到就只列文件名
                }
                list.Add(entry);
            }

            return list.OrderByDescending(b => b.File, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ---------------------------------------------------------------- fingerprint

        /// <summary>
        /// 头尾各 4 MB + 文件大小 的指纹：20 GB 的包做完整 SHA-256 要一两分钟，而判断「现在这个文件是不是
        /// 我装进去的那个」用头尾指纹就够了（同一个 MOD 包的头尾内容是固定的）。
        /// </summary>
        public static string Signature(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, Chunk))
            {
                long size = stream.Length;
                byte[] head = ReadAt(stream, 0, Chunk);
                byte[] tail = ReadAt(stream, Math.Max(0, size - Chunk), Chunk);

                using (SHA256 sha = SHA256.Create())
                {
                    var text = new StringBuilder();
                    foreach (byte b in sha.ComputeHash(head)) text.Append(b.ToString("x2"));
                    foreach (byte b in sha.ComputeHash(tail)) text.Append(b.ToString("x2"));
                    text.Append('-').Append(size.ToString("x"));
                    return text.ToString();
                }
            }
        }

        private static byte[] ReadAt(FileStream stream, long offset, int count)
        {
            int want = (int)Math.Min(count, Math.Max(0, stream.Length - offset));
            var buffer = new byte[want];
            stream.Seek(offset, SeekOrigin.Begin);
            int read = 0;
            while (read < want)
            {
                int got = stream.Read(buffer, read, want - read);
                if (got <= 0) break;
                read += got;
            }
            return buffer;
        }

        // ---------------------------------------------------------------- operations

        /// <summary>把语音包拷到同目录临时文件 → 原文件改名进备份 → 临时文件改名到位。</summary>
        public static Result Install(AppPaths paths, string gameDir, string source,
            Action<long, long> progress, Func<bool> cancel, Action<string> log)
        {
            var result = new Result();
            try
            {
                string target = TargetPath(gameDir);
                if (!File.Exists(target))
                {
                    result.Message = "游戏目录里没有 " + TargetRelative + "，无法替换。";
                    return result;
                }
                if (string.IsNullOrEmpty(source) || !File.Exists(source))
                {
                    result.Message = "语音包文件不存在：" + (source ?? "（未选择）");
                    return result;
                }

                long sourceSize = new FileInfo(source).Length;
                if (sourceSize <= 0)
                {
                    result.Message = "语音包文件是空的。";
                    return result;
                }

                long free = FreeBytes(target);
                if (free > 0 && free < sourceSize + (512L << 20))
                {
                    result.Message = "磁盘空间不够：需要约 " + Fs.HumanBytes(sourceSize) + " 的临时空间，" +
                                     "当前只剩 " + Fs.HumanBytes(free) + "。";
                    return result;
                }

                string dir = Path.GetDirectoryName(target) ?? gameDir;
                string temp = Path.Combine(dir, "story000.rpf.voice-tmp");
                Fs.TryDeleteFile(temp);

                long done = Copy(source, temp, progress, cancel);
                result.Bytes = done;
                if (cancel != null && cancel())
                {
                    Fs.TryDeleteFile(temp);
                    result.Cancelled = true;
                    result.Message = "已取消，原文件没有被改动。";
                    return result;
                }
                if (done != sourceSize)
                {
                    Fs.TryDeleteFile(temp);
                    result.Message = "拷贝不完整（" + Fs.HumanBytes(done) + " / " + Fs.HumanBytes(sourceSize) + "），原文件没有被改动。";
                    return result;
                }

                string kept = NewBackupFile(gameDir);
                File.Move(target, kept);
                if (log != null) log("语音包：原文件已改名备份到 " + kept);

                try
                {
                    File.Move(temp, target);
                }
                catch (Exception ex)
                {
                    try { File.Move(kept, target); }
                    catch (Exception) { /* 只能提示用户手动恢复 */ }
                    result.Message = "替换失败，已把原文件放回：" + ex.Message;
                    return result;
                }

                string sig = Signature(target);
                SaveState(paths, "installed_name", Path.GetFileName(source));
                SaveState(paths, "installed_size", sourceSize.ToString());
                SaveState(paths, "installed_sig", sig);
                SaveState(paths, "installed_at", DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                SaveState(paths, "backup", kept);
                SaveState(paths, "source", source);

                result.Ok = true;
                result.BackupDir = kept;
                result.Message = "已载入 " + Path.GetFileName(source) + "（" + Fs.HumanBytes(sourceSize) + "），原文件备份在 " + kept;
                if (log != null) log("语音包：" + result.Message);
                return result;
            }
            catch (Exception ex)
            {
                result.Message = "载入语音包失败：" + ex.Message;
                return result;
            }
        }

        /// <summary>只把当前原文件拷一份进备份目录，不做任何替换。</summary>
        public static Result BackupOnly(AppPaths paths, string gameDir, Action<long, long> progress, Func<bool> cancel, Action<string> log)
        {
            var result = new Result();
            try
            {
                string target = TargetPath(gameDir);
                if (!File.Exists(target))
                {
                    result.Message = "游戏目录里没有 " + TargetRelative + "。";
                    return result;
                }

                long size = new FileInfo(target).Length;
                long free = FreeBytes(target);
                if (free > 0 && free < size + (256L << 20))
                {
                    result.Message = "磁盘空间不够：备份需要约 " + Fs.HumanBytes(size) + "，当前只剩 " + Fs.HumanBytes(free) + "。";
                    return result;
                }

                string kept = NewBackupFile(gameDir);

                long done = Copy(target, kept, progress, cancel);
                result.Bytes = done;
                if (cancel != null && cancel())
                {
                    Fs.TryDeleteFile(kept);
                    result.Cancelled = true;
                    result.Message = "已取消，没有留下备份文件。";
                    return result;
                }
                if (done != size)
                {
                    Fs.TryDeleteFile(kept);
                    result.Message = "备份不完整（" + Fs.HumanBytes(done) + " / " + Fs.HumanBytes(size) + "）。";
                    return result;
                }

                SaveState(paths, "backup", kept);
                result.Ok = true;
                result.BackupDir = kept;
                result.Message = "已备份当前 story000.rpf 到 " + kept;
                if (log != null) log("语音包：" + result.Message);
                return result;
            }
            catch (Exception ex)
            {
                result.Message = "备份失败：" + ex.Message;
                return result;
            }
        }

        /// <summary>把备份里的原版文件换回去；当前文件会先挪进同一个备份目录，不会丢。</summary>
        /// <summary>把选中的备份换回去；当前文件会先改名留在旁边，不会丢。</summary>
        public static Result Restore(AppPaths paths, string gameDir, string backupFile, Action<string> log)
        {
            var result = new Result();
            try
            {
                string target = TargetPath(gameDir);
                if (!File.Exists(target))
                {
                    result.Message = "游戏目录里没有 " + TargetRelative + "。";
                    return result;
                }

                if (string.IsNullOrEmpty(backupFile) || !File.Exists(backupFile))
                {
                    Backup newest = ListBackups(gameDir).FirstOrDefault(b => b.HasFile);
                    if (newest == null)
                    {
                        result.Message = "没有可用的备份。";
                        return result;
                    }
                    backupFile = newest.File;
                }

                string parked = target + ".before-restore-" + DateTime.Now.ToString("HHmmss") + BackupSuffix;
                File.Move(target, parked);
                try
                {
                    File.Move(backupFile, target);
                }
                catch (Exception ex)
                {
                    try { File.Move(parked, target); }
                    catch (Exception) { /* 只能提示用户手动恢复 */ }
                    result.Message = "还原失败，已把当前文件放回：" + ex.Message;
                    return result;
                }

                SaveState(paths, "installed_name", string.Empty);
                SaveState(paths, "installed_size", string.Empty);
                SaveState(paths, "installed_sig", string.Empty);
                SaveState(paths, "installed_at", string.Empty);
                SaveState(paths, "backup", string.Empty);

                result.Ok = true;
                result.BackupDir = parked;
                result.Message = "已还原原版 story000.rpf（被换下的文件留在 " + parked + "）。";
                if (log != null) log("语音包：" + result.Message);
                return result;
            }
            catch (Exception ex)
            {
                result.Message = "还原失败：" + ex.Message;
                return result;
            }
        }

        public static Result DeleteBackup(string backupFile)
        {
            var result = new Result();
            try
            {
                if (string.IsNullOrEmpty(backupFile) || !File.Exists(backupFile))
                {
                    result.Message = "备份文件不存在。";
                    return result;
                }
                File.Delete(backupFile);
                result.Ok = true;
                result.Message = "已删除备份 " + backupFile;
                return result;
            }
            catch (Exception ex)
            {
                result.Message = "删除失败：" + ex.Message;
                return result;
            }
        }

        /// <summary>完整校验：当前目标文件的指纹是否等于记录里的那个。</summary>
        public static Result Verify(Info info)
        {
            var result = new Result();
            try
            {
                if (info == null || !info.TargetExists)
                {
                    result.Message = "没有可校验的文件。";
                    return result;
                }
                if (string.IsNullOrEmpty(info.InstalledSig))
                {
                    result.Message = "没有记录过语音包指纹（这台机器还没用启动器装过语音包）。";
                    return result;
                }

                string now = Signature(info.TargetPath);
                result.Ok = string.Equals(now, info.InstalledSig, StringComparison.OrdinalIgnoreCase);
                result.Message = result.Ok
                    ? "校验通过：当前 story000.rpf 就是启动器装进去的那个语音包。"
                    : "校验不通过：当前文件与记录的语音包指纹不一致（可能被游戏更新或别的工具换过）。";
                return result;
            }
            catch (Exception ex)
            {
                result.Message = "校验失败：" + ex.Message;
                return result;
            }
        }

        // ---------------------------------------------------------------- helpers

        private static long Copy(string source, string target, Action<long, long> progress, Func<bool> cancel)
        {
            long total = new FileInfo(source).Length;
            long done = 0;
            var buffer = new byte[Chunk];

            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, Chunk))
            using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, Chunk))
            {
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    done += read;
                    if (progress != null) progress(done, total);
                    if (cancel != null && cancel()) break;
                }
                output.Flush(true);
            }
            return done;
        }

        private static long FreeBytes(string path)
        {
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(path));
                if (string.IsNullOrEmpty(root)) return 0;
                var drive = new DriveInfo(root);
                return drive.AvailableFreeSpace;
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }
}
