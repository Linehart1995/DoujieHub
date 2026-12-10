using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    // ====================================================================== 分支

    /// <summary>
    /// 一个「分支」= LARP 运行时的来源 + 渠道。每个分支有自己的一套配置档，
    /// 切换分支时整套设置（含启动器自己的开关）跟着切，存档不动。
    /// </summary>
    internal sealed class BranchDef
    {
        public string Key;
        public string Title;
        public string About;
        public GithubSource Source;
        public Channel Channel;

        /// <summary>扩展分支：选中它才把 LARP 以外的第三方内核显示出来。</summary>
        public bool IsExtension;
    }

    internal static class Branches
    {
        public static readonly BranchDef[] All =
        {
            new BranchDef
            {
                Key = "official-amd",
                Title = "官方 A 卡分支",
                Source = GithubSource.Official,
                Channel = Channel.Amd,
                About = "larpcity/larp 的 windows-amd 测试版（当前停在 v1.2.4-amd）。没有 xess_fg / fg_proxy / game_taa / compile_threads / wave_lanes 这些键。"
            },
            new BranchDef
            {
                Key = "amd-fork",
                Title = "AMD 社区分支",
                Source = GithubSource.AmdFork,
                Channel = Channel.Amd,
                About = "iceboerg00/larp-amd（当前 amd-4.6.1）。多了 FSR/XeSS 补帧、game_taa、compile_threads、fg_hudless、wave_lanes、audio_reverb，" +
                        "以及 LARP_TILES_AFTER_COPIES / LARP_COMPILER_GUARD 两个崩溃保护。"
            },
            new BranchDef
            {
                Key = "official-nvidia",
                Title = "官方 N 卡分支",
                Source = GithubSource.Official,
                Channel = Channel.Nvidia,
                About = "larpcity/larp 的 NVIDIA 正式版。多出 fg_backend（ngx / streamline）、reflex、cvv、nvidia_shadow_replace 这些 N 卡专属项。"
            },
            new BranchDef
            {
                Key = "extension",
                Title = "扩展分支",
                Source = GithubSource.Official,
                Channel = Channel.Amd,
                IsExtension = true,
                About = "这不是 LARP 的一个版本，而是一个「入口」：选中它之后，「内核管理」页才会把 LARP 以外的内核（jaxe、ReVIctory、ReVIctory-ZH、doomsday、Nerr v3 Mousse，以及你以后自己加进来的）列出来，" +
                        "才能安装、切换、管理它们。LARP 本身仍然按官方 A 卡分支跑，只是多开了第三方内核的可见范围。"
            }
        };

        public static BranchDef Find(string key)
        {
            foreach (BranchDef b in All)
                if (string.Equals(b.Key, key, StringComparison.OrdinalIgnoreCase)) return b;
            return null;
        }

        /// <summary>当前是不是「扩展分支」。只有它才显示 LARP 以外的第三方内核。</summary>
        public static bool ExtensionActive(AppPaths paths)
        {
            try
            {
                string f = CurrentFile(paths);
                if (!File.Exists(f)) return false;
                BranchDef b = Find(File.ReadAllText(f).Trim());
                return b != null && b.IsExtension;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static string CurrentFile(AppPaths paths)
        {
            return Path.Combine(paths.StateRoot, "branch-current.txt");
        }

        /// <summary>当前分支：优先读启动器记下的，其次按已装运行时推断，最后按显卡渠道兜底。</summary>
        public static BranchDef Current(AppPaths paths, LauncherSettings settings, GpuVendor vendor)
        {
            try
            {
                string file = CurrentFile(paths);
                if (File.Exists(file))
                {
                    BranchDef saved = Find(File.ReadAllText(file).Trim());
                    if (saved != null) return saved;
                }
            }
            catch (Exception) { }

            try
            {
                InstalledBuild build = InstalledBuild.Read(paths.ChannelMarker);
                if (build != null && build.Known)
                {
                    bool fork = !string.IsNullOrEmpty(build.Source) &&
                                build.Source.IndexOf("amd", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                build.Source.IndexOf("fork", StringComparison.OrdinalIgnoreCase) >= 0;
                    BranchDef byBuild = Find((fork ? "amd-fork" : "official-") +
                                             (build.Channel == Channel.Nvidia ? "nvidia" : "amd"));
                    if (byBuild != null) return byBuild;
                }
            }
            catch (Exception) { }

            Channel channel = settings != null ? settings.Channel : Channel.Amd;
            if (vendor == GpuVendor.Nvidia) channel = Channel.Nvidia;
            return Find(channel == Channel.Nvidia ? "official-nvidia" : "official-amd") ?? All[0];
        }

        public static void SetCurrent(AppPaths paths, string key)
        {
            Fs.EnsureParent(CurrentFile(paths));
            Fs.WriteAllTextAtomic(CurrentFile(paths), key ?? string.Empty);
        }
    }

    // ====================================================================== 配置档

    internal sealed class BranchProfileMeta
    {
        public string Name = string.Empty;
        public string Branch = string.Empty;
        public string Description = string.Empty;
        public string Tier = string.Empty;
        public string Created = string.Empty;
        public string Hardware = string.Empty;
        public string Notes = string.Empty;
    }

    /// <summary>
    /// 分支配置档：把「这一整套设置」原样存成文件，切换时原样写回。
    /// 覆盖：启动器偏好（全部环境变量开关）、启动器设置、LARP options.ini、controls.ini、
    /// 游戏 settings.ini、Menyoo 配置、WorldSmith 设置。
    /// 不覆盖：存档（存档与分支无关，永远不动）。
    /// </summary>
    internal sealed class BranchProfileStore
    {
        private readonly AppPaths _paths;

        public BranchProfileStore(AppPaths paths)
        {
            _paths = paths;
        }

        public string Root
        {
            get { return Path.Combine(_paths.ProfilesRoot, "branch"); }
        }

        public string BranchDir(string branch)
        {
            return Path.Combine(Root, Fs.SafeName(branch ?? "unknown"));
        }

        public string ProfileDir(string branch, string name)
        {
            return Path.Combine(BranchDir(branch), Fs.SafeName(name ?? "未命名"));
        }

        private static string MetaFile(string dir) { return Path.Combine(dir, "profile.ini"); }

        // ---- 参与快照的文件：显示名 → 实际路径
        private List<KeyValuePair<string, string>> LiveFiles()
        {
            var list = new List<KeyValuePair<string, string>>();
            list.Add(new KeyValuePair<string, string>("launcher-prefs.ini", Path.Combine(_paths.StateRoot, "launcher-prefs.ini")));
            list.Add(new KeyValuePair<string, string>("launcher.ini", _paths.LauncherIni));
            list.Add(new KeyValuePair<string, string>("options.ini", _paths.OptionsIni));
            list.Add(new KeyValuePair<string, string>("controls.ini", _paths.ControlsIni));
            list.Add(new KeyValuePair<string, string>("settings.ini", _paths.TitleSettingsIni));
            if (!string.IsNullOrEmpty(_paths.MenyooStuff))
                list.Add(new KeyValuePair<string, string>("menyooConfig.ini", Path.Combine(_paths.MenyooStuff, "menyooConfig.ini")));
            list.Add(new KeyValuePair<string, string>("worldsmith.txt", WorldSmithSettingsPath()));
            return list;
        }

        private string WorldSmithSettingsPath()
        {
            string shared = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "worldsmith", "settings.txt");
            if (File.Exists(shared)) return shared;
            string local = Path.Combine(_paths.ModsDir ?? string.Empty, "worldsmith", "settings.txt");
            if (File.Exists(local)) return local;
            return shared;
        }

        // ------------------------------------------------------------------ 列表 / 读

        public List<string> List(string branch)
        {
            var names = new List<string>();
            try
            {
                string dir = BranchDir(branch);
                if (!Directory.Exists(dir)) return names;
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    // _active.txt is a file, so every directory here really is a profile.
                    names.Add(Path.GetFileName(sub));
                }
            }
            catch (Exception) { }
            names.Sort(StringComparer.CurrentCulture);
            return names;
        }

        public BranchProfileMeta Read(string branch, string name)
        {
            var meta = new BranchProfileMeta { Name = name, Branch = branch };
            try
            {
                string file = MetaFile(ProfileDir(branch, name));
                if (!File.Exists(file)) return meta;
                IniFile ini = IniFile.Load(file);
                meta.Description = ini.Get("profile", "description", string.Empty);
                meta.Tier = ini.Get("profile", "tier", string.Empty);
                meta.Created = ini.Get("profile", "created", string.Empty);
                meta.Hardware = ini.Get("profile", "hardware", string.Empty);
                meta.Notes = ini.Get("profile", "notes", string.Empty);
            }
            catch (Exception) { }
            return meta;
        }

        public string Active(string branch)
        {
            try
            {
                string file = Path.Combine(BranchDir(branch), "_active.txt");
                if (File.Exists(file))
                {
                    string value = File.ReadAllText(file).Trim();
                    if (value.Length > 0) return value;
                }
            }
            catch (Exception) { }
            return null;
        }

        public void SetActive(string branch, string name)
        {
            string dir = BranchDir(branch);
            Fs.EnsureDir(dir);
            Fs.WriteAllTextAtomic(Path.Combine(dir, "_active.txt"), name ?? string.Empty);
        }

        // ------------------------------------------------------------------ 快照 / 还原

        /// <summary>把当前这一整套设置存进指定配置档（覆盖）。</summary>
        public void Capture(string branch, string name, string description, string tier, string notes, string hardware)
        {
            string dir = ProfileDir(branch, name);
            Fs.EnsureDir(dir);

            foreach (KeyValuePair<string, string> item in LiveFiles())
            {
                string target = Path.Combine(dir, item.Key);
                try
                {
                    if (!string.IsNullOrEmpty(item.Value) && File.Exists(item.Value))
                        File.Copy(item.Value, target, true);
                    else if (File.Exists(target))
                        File.Delete(target);
                }
                catch (Exception) { }
            }

            var meta = new StringBuilder();
            meta.AppendLine("[profile]");
            meta.AppendLine("name=" + (name ?? string.Empty));
            meta.AppendLine("branch=" + (branch ?? string.Empty));
            meta.AppendLine("description=" + Flat(description));
            meta.AppendLine("tier=" + Flat(tier));
            meta.AppendLine("created=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            meta.AppendLine("hardware=" + Flat(hardware));
            meta.AppendLine("notes=" + Flat(notes));
            Fs.WriteAllTextAtomic(MetaFile(dir), meta.ToString());
        }

        private static string Flat(string value)
        {
            return (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        }

        /// <summary>把一个配置档整份复制成另一个名字（不碰当前设置，也不改当前使用中的那个）。</summary>
        public void Duplicate(string branch, string from, string to)
        {
            string src = ProfileDir(branch, from);
            string dst = ProfileDir(branch, to);
            if (!Directory.Exists(src)) throw new IOException("「" + from + "」不存在。");
            if (Directory.Exists(dst)) throw new IOException("「" + to + "」已经存在。");

            Fs.EnsureDir(dst);
            foreach (string file in Directory.GetFiles(src))
                File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), true);
            foreach (string sub in Directory.GetDirectories(src))
                CopyTree(sub, Path.Combine(dst, Path.GetFileName(sub)));

            // 复制出来的 meta 里 name/created 要改成新的，不然两份看着一样。
            string metaPath = MetaFile(dst);
            if (File.Exists(metaPath))
            {
                string text = File.ReadAllText(metaPath, Encoding.UTF8);
                text = text.Replace("name=" + from, "name=" + to);
                Fs.WriteAllTextAtomic(metaPath, text);
            }
        }

        private static void CopyTree(string source, string target)
        {
            if (!Directory.Exists(target)) Directory.CreateDirectory(target);
            foreach (string f in Directory.GetFiles(source))
                File.Copy(f, Path.Combine(target, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(source))
                CopyTree(d, Path.Combine(target, Path.GetFileName(d)));
        }

        /// <summary>把指定配置档写回当前环境。返回写回了哪些文件。</summary>
        public List<string> Apply(string branch, string name)
        {
            var written = new List<string>();
            string dir = ProfileDir(branch, name);
            if (!Directory.Exists(dir)) return written;

            foreach (KeyValuePair<string, string> item in LiveFiles())
            {
                string source = Path.Combine(dir, item.Key);
                if (!File.Exists(source)) continue;
                if (string.IsNullOrEmpty(item.Value)) continue;
                try
                {
                    Fs.EnsureParent(item.Value);
                    File.Copy(source, item.Value, true);
                    written.Add(item.Key);
                }
                catch (Exception) { }
            }
            return written;
        }

        public void Delete(string branch, string name)
        {
            Fs.TryDeleteDirectory(ProfileDir(branch, name));
        }

        public void Rename(string branch, string from, string to)
        {
            string a = ProfileDir(branch, from);
            string b = ProfileDir(branch, to);
            if (!Directory.Exists(a) || Directory.Exists(b)) return;
            Directory.Move(a, b);
            if (string.Equals(Active(branch), from, StringComparison.Ordinal)) SetActive(branch, to);
        }

        // ------------------------------------------------------------------ 导出 / 导入 / 备份

        public string ExportZip(string branch, string name, string target)
        {
            string dir = ProfileDir(branch, name);
            if (!Directory.Exists(dir)) return null;
            Fs.EnsureParent(target);
            if (File.Exists(target)) File.Delete(target);
            using (FileStream fs = new FileStream(target, FileMode.Create, FileAccess.ReadWrite))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    string rel = file.Substring(dir.Length).TrimStart('\\', '/');
                    zip.CreateEntryFromFile(file, Fs.SafeName(branch) + "/" + Fs.SafeName(name) + "/" + rel);
                }
            }
            return target;
        }

        /// <summary>导入一个配置档 zip；返回导入到的分支键，失败返回 null。</summary>
        public string ImportZip(string zipPath)
        {
            if (!File.Exists(zipPath)) return null;
            string temp = Path.Combine(Path.GetTempPath(), "larp-branch-import-" + Guid.NewGuid().ToString("N"));
            try
            {
                Fs.EnsureDir(temp);
                ZipFile.ExtractToDirectory(zipPath, temp);

                // zip 里是 <branch>/<name>/... ；也接受直接是 <name>/...
                string branchDir = temp;
                string branch = null;
                string[] level1 = Directory.GetDirectories(temp);
                if (level1.Length == 1 && File.Exists(Path.Combine(level1[0], "profile.ini")))
                {
                    branchDir = level1[0];
                    branch = Path.GetFileName(level1[0]);
                }
                else if (level1.Length == 1 && Directory.GetDirectories(level1[0]).Length == 1)
                {
                    branch = Path.GetFileName(level1[0]);
                    branchDir = Directory.GetDirectories(level1[0])[0];
                }

                string name = Path.GetFileName(branchDir.TrimEnd('\\', '/'));
                BranchDef def = Branches.Find(branch);
                if (def == null)
                {
                    branch = Branches.Current(_paths, null, GpuVendor.Unknown).Key;
                }

                string target = ProfileDir(branch, name);
                if (Directory.Exists(target)) Fs.DeleteDirectory(target);
                Fs.EnsureDir(target);
                Fs.CopyDirectory(branchDir, target, true);
                return branch;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                try { Fs.TryDeleteDirectory(temp); } catch (Exception) { }
            }
        }

        /// <summary>把全部分支配置档打成一个备份 zip，返回路径。</summary>
        public string BackupAll()
        {
            string dir = Path.Combine(_paths.BackupsRoot, "branch-profiles");
            Fs.EnsureDir(dir);
            string target = Path.Combine(dir, "branch-profiles-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip");
            if (!Directory.Exists(Root))
            {
                Fs.EnsureDir(Root);
            }
            ZipFile.CreateFromDirectory(Root, target);
            return target;
        }
    }

    // ====================================================================== 硬件探测

    internal sealed class HardwareInfo
    {
        public string CpuName = "未知";
        public int Cores;
        public double RamGb;
        public string GpuName = "未知";
        public double VramGb;
        public bool SoftwareGpu;
        public string Tier = "中";
        public string Reason = string.Empty;
        public int Score;

        public string OneLine()
        {
            return CpuName + "（" + Cores + " 线程）· " + RamGb.ToString("0.#", CultureInfo.InvariantCulture) + " GB 内存 · " +
                   GpuName + "（" + VramGb.ToString("0.#", CultureInfo.InvariantCulture) + " GB 显存）";
        }
    }

    internal static class HardwareProbe
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public static HardwareInfo Detect(AdapterInfo primary, List<AdapterInfo> all)
        {
            var info = new HardwareInfo();

            try
            {
                info.Cores = Environment.ProcessorCount;
            }
            catch (Exception) { }

            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (key != null)
                    {
                        object value = key.GetValue("ProcessorNameString");
                        if (value != null) info.CpuName = value.ToString().Trim();
                    }
                }
            }
            catch (Exception) { }

            try
            {
                var status = new MEMORYSTATUSEX();
                status.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref status))
                    info.RamGb = status.ullTotalPhys / 1073741824.0;
            }
            catch (Exception) { }

            AdapterInfo gpu = primary;
            if (gpu == null && all != null && all.Count > 0) gpu = all[0];
            if (gpu != null)
            {
                info.GpuName = gpu.Name ?? "未知";
                info.SoftwareGpu = gpu.IsSoftware;
                try { info.VramGb = gpu.DedicatedVram / 1073741824.0; }
                catch (Exception) { }
            }

            // ---- 分档：显存、线程数、内存各算 0/1/2 分，总分 0~6
            int vramScore = info.VramGb >= 12 ? 2 : (info.VramGb >= 8 ? 1 : 0);
            int coreScore = info.Cores >= 12 ? 2 : (info.Cores >= 6 ? 1 : 0);
            int ramScore = info.RamGb >= 32 ? 2 : (info.RamGb >= 16 ? 1 : 0);
            info.Score = vramScore + coreScore + ramScore;

            var why = new List<string>();
            why.Add("显存 " + info.VramGb.ToString("0.#", CultureInfo.InvariantCulture) + " GB → " + vramScore + " 分");
            why.Add("线程 " + info.Cores + " → " + coreScore + " 分");
            why.Add("内存 " + info.RamGb.ToString("0.#", CultureInfo.InvariantCulture) + " GB → " + ramScore + " 分");

            if (info.SoftwareGpu)
            {
                info.Tier = "低";
                info.Reason = "检测到软件渲染（不是真实显卡），只能走低档。";
            }
            else if (info.Score >= 5)
            {
                info.Tier = "高";
                info.Reason = string.Join("；", why) + "；合计 " + info.Score + " 分（≥5）→ 高档。";
            }
            else if (info.Score >= 3)
            {
                info.Tier = "中";
                info.Reason = string.Join("；", why) + "；合计 " + info.Score + " 分（3～4）→ 中档。";
            }
            else
            {
                info.Tier = "低";
                info.Reason = string.Join("；", why) + "；合计 " + info.Score + " 分（≤2）→ 低档。";
            }

            return info;
        }
    }

}
