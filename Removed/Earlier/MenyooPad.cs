using System;
using System.IO;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// Menyoo DX12 的手柄键位基础定义与二进制查找工具。
    ///
    /// Menyoo v3.3.2 起自带「Controller Open Combo」原生改键，配置写在 menyooConfig.ini 的 [controls] 段，
    /// 由 <see cref="MenyooPadNative"/> 负责读写，启动器不再往 dxgi.dll 里打任何补丁。
    /// 这里只保留原生改键要用的键位位定义、dll 路径与字节查找。
    /// </summary>
    internal static class MenyooPad
    {
        public sealed class PadButton
        {
            public uint Bit;
            public string Name;
            public string Xbox;
            public string Ps;
        }

        // 位定义来自上游 src/lib.rs 的手柄掩码
        public static readonly PadButton[] Buttons =
        {
            new PadButton { Bit = 0x0001, Name = "开始键",     Xbox = "Start", Ps = "Options" },
            new PadButton { Bit = 0x0002, Name = "返回键",     Xbox = "Back",  Ps = "Share" },
            new PadButton { Bit = 0x0004, Name = "A",          Xbox = "A",     Ps = "✕" },
            new PadButton { Bit = 0x0008, Name = "B",          Xbox = "B",     Ps = "○" },
            new PadButton { Bit = 0x0010, Name = "X",          Xbox = "X",     Ps = "□" },
            new PadButton { Bit = 0x0020, Name = "Y",          Xbox = "Y",     Ps = "△" },
            new PadButton { Bit = 0x0040, Name = "十字键上",   Xbox = "▲",     Ps = "▲" },
            new PadButton { Bit = 0x0080, Name = "十字键下",   Xbox = "▼",     Ps = "▼" },
            new PadButton { Bit = 0x0100, Name = "十字键左",   Xbox = "◀",     Ps = "◀" },
            new PadButton { Bit = 0x0200, Name = "十字键右",   Xbox = "▶",     Ps = "▶" },
            new PadButton { Bit = 0x0400, Name = "LB",         Xbox = "LB",    Ps = "L1" },
            new PadButton { Bit = 0x0800, Name = "RB",         Xbox = "RB",    Ps = "R1" },
            new PadButton { Bit = 0x1000, Name = "L3",         Xbox = "L3",    Ps = "L3" },
            new PadButton { Bit = 0x2000, Name = "R3",         Xbox = "R3",    Ps = "R3" },
        };

        public static string DllPath(AppPaths paths)
        {
            string bin = Path.GetDirectoryName(paths.LarpExe);
            return string.IsNullOrEmpty(bin) ? null : Path.Combine(bin, "dxgi.dll");
        }

        public static int IndexOf(byte[] haystack, byte[] needle, int start)
        {
            if (needle == null || needle.Length == 0) return -1;
            if (haystack == null || haystack.Length < needle.Length) return -1;
            int last = haystack.Length - needle.Length;
            int first = needle[0];
            for (int i = Math.Max(0, start); i <= last; i++)
            {
                if (haystack[i] != first) continue;
                bool ok = true;
                for (int j = 1; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j]) { ok = false; break; }
                }
                if (ok) return i;
            }
            return -1;
        }
    }
}
