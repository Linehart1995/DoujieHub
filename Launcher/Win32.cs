using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using DoujieHub.Core;
using Microsoft.Win32;

namespace DoujieHub
{
    // ---------------------------------------------------------------- DXGI adapter enumeration

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DxgiAdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public IntPtr DedicatedVideoMemory;
        public IntPtr DedicatedSystemMemory;
        public IntPtr SharedSystemMemory;
        public long AdapterLuid;
        public uint Flags;
    }

    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDxgiAdapter1
    {
        // IDXGIObject
        void SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
        void SetPrivateDataInterface(ref Guid name, object unknown);
        void GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
        void GetParent(ref Guid riid, out object parent);
        // IDXGIAdapter
        void EnumOutputs(uint output, out object outputInterface);
        void GetDesc(IntPtr description);
        void CheckInterfaceSupport(ref Guid interfaceName, out long umdVersion);
        // IDXGIAdapter1
        void GetDesc1(out DxgiAdapterDesc1 description);
    }

    [ComImport, Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDxgiFactory1
    {
        // IDXGIObject
        void SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
        void SetPrivateDataInterface(ref Guid name, object unknown);
        void GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
        void GetParent(ref Guid riid, out object parent);
        // IDXGIFactory
        void EnumAdapters(uint index, out object adapter);
        void MakeWindowAssociation(IntPtr window, uint flags);
        void GetWindowAssociation(out IntPtr window);
        void CreateSwapChain(object device, IntPtr description, out object swapChain);
        void CreateSoftwareAdapter(IntPtr module, out object adapter);
        // IDXGIFactory1
        [PreserveSig]
        int EnumAdapters1(uint index, out IDxgiAdapter1 adapter);
        [PreserveSig]
        int IsCurrent();
    }

    /// <summary>Reads the installed adapters through DXGI, falling back to the display-class registry keys.</summary>
    internal static class GpuProbe
    {
        private const uint DXGI_ADAPTER_FLAG_SOFTWARE = 2;

        /// <summary>Why the DXGI probe failed, for the log page.</summary>
        public static string LastError { get; private set; }

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid riid, out IDxgiFactory1 factory);

        public static List<AdapterInfo> Enumerate()
        {
            var result = new List<AdapterInfo>();
            try
            {
                result = FromDxgi();
            }
            catch (Exception ex)
            {
                LastError = "DXGI 枚举失败：" + ex.Message;
            }

            if (result.Count == 0)
            {
                var fallback = FromRegistry();
                if (fallback.Count > 0)
                {
                    result = fallback;
                    LastError = string.IsNullOrEmpty(LastError)
                        ? "DXGI 未返回显卡，已改用注册表读取。"
                        : LastError + " 已改用注册表读取。";
                }
            }
            return result;
        }

        private static List<AdapterInfo> FromDxgi()
        {
            var result = new List<AdapterInfo>();
            IDxgiFactory1 factory = null;
            try
            {
                Guid iid = typeof(IDxgiFactory1).GUID;
                int hr = CreateDXGIFactory1(ref iid, out factory);
                if (hr != 0 || factory == null)
                {
                    LastError = "CreateDXGIFactory1 返回 0x" + hr.ToString("X8");
                    return result;
                }

                for (uint i = 0; i < 32; i++)
                {
                    IDxgiAdapter1 adapter = null;
                    try
                    {
                        if (factory.EnumAdapters1(i, out adapter) != 0 || adapter == null) break;
                        DxgiAdapterDesc1 desc;
                        adapter.GetDesc1(out desc);
                        var info = new AdapterInfo
                        {
                            Name = string.IsNullOrWhiteSpace(desc.Description) ? "未知显卡" : desc.Description.Trim(),
                            VendorId = desc.VendorId,
                            DedicatedVram = (ulong)desc.DedicatedVideoMemory.ToInt64(),
                            IsSoftware = (desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) != 0
                        };
                        result.Add(info);
                    }
                    catch (Exception ex)
                    {
                        LastError = "读取显卡描述失败：" + ex.Message;
                        break;
                    }
                    finally
                    {
                        if (adapter != null && Marshal.IsComObject(adapter)) Marshal.ReleaseComObject(adapter);
                    }
                }
            }
            finally
            {
                if (factory != null && Marshal.IsComObject(factory)) Marshal.ReleaseComObject(factory);
            }
            return result;
        }

        private const string DisplayClassKey =
            @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

        /// <summary>Registry fallback: works even when DXGI is unavailable or blocked.</summary>
        private static List<AdapterInfo> FromRegistry()
        {
            var result = new List<AdapterInfo>();
            try
            {
                using (RegistryKey root = Registry.LocalMachine.OpenSubKey(DisplayClassKey))
                {
                    if (root == null) return result;
                    foreach (string name in root.GetSubKeyNames())
                    {
                        bool numeric = name.Length == 4;
                        for (int i = 0; i < name.Length && numeric; i++) numeric = char.IsDigit(name[i]);
                        if (!numeric) continue;

                        using (RegistryKey key = root.OpenSubKey(name))
                        {
                            if (key == null) continue;
                            string desc = key.GetValue("DriverDesc") as string;
                            if (string.IsNullOrWhiteSpace(desc)) continue;
                            string provider = key.GetValue("ProviderName") as string ?? string.Empty;

                            ulong vram = ReadUInt64(key, "HardwareInformation.qwMemorySize");
                            if (vram == 0) vram = ReadUInt64(key, "HardwareInformation.MemorySize");

                            result.Add(new AdapterInfo
                            {
                                Name = desc.Trim(),
                                VendorId = GuessVendor(desc + " " + provider),
                                DedicatedVram = vram,
                                IsSoftware = false
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LastError = (LastError ?? string.Empty) + " 注册表读取失败：" + ex.Message;
            }
            return result;
        }

        private static ulong ReadUInt64(RegistryKey key, string name)
        {
            object value = key.GetValue(name);
            if (value == null) return 0;
            try
            {
                return Convert.ToUInt64(value);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static uint GuessVendor(string text)
        {
            string t = (text ?? string.Empty).ToLowerInvariant();
            if (t.Contains("nvidia") || t.Contains("geforce") || t.Contains("quadro") || t.Contains("rtx")) return 0x10DE;
            if (t.Contains("amd") || t.Contains("radeon") || t.Contains("advanced micro")) return 0x1002;
            if (t.Contains("intel") || t.Contains("arc")) return 0x8086;
            return 0;
        }

        /// <summary>The adapter LARP would pick: the discrete GPU with the most dedicated memory.</summary>
        public static AdapterInfo PickPrimary(List<AdapterInfo> adapters)
        {
            AdapterInfo best = null;
            foreach (AdapterInfo adapter in adapters)
            {
                if (adapter.IsSoftware) continue;
                if (best == null || adapter.DedicatedVram > best.DedicatedVram) best = adapter;
            }
            if (best == null && adapters.Count > 0) best = adapters[0];
            return best;
        }
    }

    // ---------------------------------------------------------------- memory / page file

    internal sealed class SystemSnapshot
    {
        public ulong TotalRam { get; set; }
        public ulong TotalCommitLimit { get; set; }
        public ulong AvailCommit { get; set; }
        public List<string> Pagefiles { get; } = new List<string>();
        public bool PagefileSystemManaged { get; set; }
        public long PagefileTotalMb { get; set; }
        public long SystemDriveFreeBytes { get; set; }

        public string RamText => Fs.HumanBytes((long)TotalRam);
        public string CommitText => Fs.HumanBytes((long)(TotalCommitLimit - AvailCommit)) + " / " + Fs.HumanBytes((long)TotalCommitLimit);

        public string PagefileText
        {
            get
            {
                if (Pagefiles.Count == 0) return "未配置";
                if (PagefileSystemManaged) return "系统托管";
                return PagefileTotalMb + " MB";
            }
        }

        public string HealthAdvice
        {
            get
            {
                if (Pagefiles.Count == 0) return "没有页面文件：长时间游玩后容易卡死或崩溃，建议开启系统托管的页面文件。";
                if (!PagefileSystemManaged && PagefileTotalMb < 32768) return "页面文件偏小（" + PagefileTotalMb + " MB）：建议改为系统托管或至少 32 GB。";
                if (TotalRam < 32UL * 1024 * 1024 * 1024) return "系统内存 " + RamText + "：不要开启「保留全部图形管线」（需要 64 GB）。";
                return "页面文件与内存状态正常。";
            }
        }
    }

    internal static class SystemInfo
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MemoryStatusEx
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
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        public static SystemSnapshot Read()
        {
            var snapshot = new SystemSnapshot();
            var status = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf(typeof(MemoryStatusEx)) };
            if (GlobalMemoryStatusEx(ref status))
            {
                snapshot.TotalRam = status.ullTotalPhys;
                snapshot.TotalCommitLimit = status.ullTotalPageFile;
                snapshot.AvailCommit = status.ullAvailPageFile;
            }

            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management"))
                {
                    string[] values = key?.GetValue("PagingFiles") as string[];
                    if (values != null)
                    {
                        foreach (string value in values)
                        {
                            if (string.IsNullOrWhiteSpace(value)) continue;
                            snapshot.Pagefiles.Add(value.Trim());
                            string[] parts = value.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length >= 3 &&
                                long.TryParse(parts[1], out long initial) &&
                                long.TryParse(parts[2], out long maximum))
                            {
                                if (initial == 0 && maximum == 0) snapshot.PagefileSystemManaged = true;
                                else snapshot.PagefileTotalMb += Math.Max(initial, maximum);
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
                // registry access can fail on locked-down machines; the UI just shows "未知"
            }

            try
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.System).Substring(0, 1);
                var drive = new DriveInfo(root);
                snapshot.SystemDriveFreeBytes = drive.AvailableFreeSpace;
            }
            catch (Exception)
            {
                // ignore
            }
            return snapshot;
        }
    }

    // ---------------------------------------------------------------- crash module lookup

    /// <summary>Names the module a crashed larp.exe died in, from the Windows application event log.</summary>
    internal static class CrashInfo
    {
        private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> CacheAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Reading the Application event log walks up to 400 entries and costs ~60 ms. The logs page
        /// calls this on every tab switch, so the answer is cached for a minute. Pass force after the
        /// game exits, when a fresh record may have just been written.
        /// </summary>
        public static string FindFaultingModule(string exeName, bool force = false)
        {
            string cached;
            DateTime at;
            if (!force &&
                Cache.TryGetValue(exeName, out cached) &&
                CacheAt.TryGetValue(exeName, out at) &&
                (DateTime.UtcNow - at).TotalSeconds < 60)
            {
                return cached;
            }

            string found = ReadFaultingModule(exeName);
            Cache[exeName] = found;
            CacheAt[exeName] = DateTime.UtcNow;
            return found;
        }

        private static string ReadFaultingModule(string exeName)
        {
            try
            {
                using (var log = new EventLog("Application"))
                {
                    for (int i = log.Entries.Count - 1; i >= 0 && i >= log.Entries.Count - 400; i--)
                    {
                        EventLogEntry entry;
                        try { entry = log.Entries[i]; }
                        catch (Exception) { continue; }

                        if (entry.Source != "Application Error" && entry.Source != "Windows Error Reporting") continue;
                        string message = entry.Message ?? string.Empty;
                        if (message.IndexOf(exeName, StringComparison.OrdinalIgnoreCase) < 0) continue;

                        const string marker = "Faulting module name:";
                        int at = message.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                        if (at < 0) continue;
                        string rest = message.Substring(at + marker.Length).Trim();
                        int comma = rest.IndexOf(',');
                        return comma > 0 ? rest.Substring(0, comma).Trim() : rest;
                    }
                }
            }
            catch (Exception)
            {
                // no access to the event log
            }
            return null;
        }
    }
}
