using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 自动分析认不出新版本时用的手动补丁器。
    /// 只做三件事：看某一段字节、把一段十六进制写进去、记住原字节好还原。
    /// 每次写入前都会校验偏移落在 PE 节内、长度不越界，并且要求新字节和原字节一样长，
    /// 这样不会把指令挤歪。
    /// </summary>
    internal static class MenyooManualPatch
    {
        /// <summary>手动补丁的记录文件里每条的样子。</summary>
        public sealed class Record
        {
            public long Offset;
            public byte[] Original = new byte[0];
            public byte[] Patched = new byte[0];
            public string Note = string.Empty;
        }

        public static List<Record> Read(AppPaths paths)
        {
            var list = new List<Record>();
            string path = RecordPath(paths);
            if (!System.IO.File.Exists(path)) return list;
            foreach (string line in System.IO.File.ReadAllLines(path, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
                string[] parts = line.Split('|');
                if (parts.Length < 3) continue;
                long off;
                if (!long.TryParse(parts[0].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out off)) continue;
                byte[] orig = UnHex(parts[1]);
                byte[] patch = UnHex(parts[2]);
                if (orig.Length == 0 || orig.Length != patch.Length) continue;
                list.Add(new Record
                {
                    Offset = off,
                    Original = orig,
                    Patched = patch,
                    Note = parts.Length > 3 ? parts[3].Trim() : string.Empty
                });
            }
            return list;
        }

        public static void Write(AppPaths paths, List<Record> records)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# 手动补丁记录：偏移(十六进制)|原字节|补丁字节|备注");
            foreach (Record r in records)
                sb.AppendLine(r.Offset.ToString("X") + "|" + Hex(r.Original) + "|" + Hex(r.Patched) + "|" + (r.Note ?? string.Empty));
            Fs.WriteAllTextAtomic(RecordPath(paths), sb.ToString());
        }

        private static string RecordPath(AppPaths paths)
        {
            return System.IO.Path.Combine(paths.StateRoot, "menyoo-manual-patch.txt");
        }

        // ---------------------------------------------------------------- 校验

        /// <summary>偏移和长度是否落在文件里某个 PE 节的范围内。</summary>
        public static bool Validate(byte[] data, long offset, int length, out string problem)
        {
            problem = null;
            if (data == null) { problem = "没有读到文件。"; return false; }
            if (length <= 0) { problem = "长度必须大于 0。"; return false; }
            if (offset < 0 || offset + length > data.Length)
            {
                problem = "偏移超出文件范围（文件共 " + data.Length + " 字节）。";
                return false;
            }
            List<MenyooPadAnalyzer.PeSection> sections = MenyooPadAnalyzer.PeSections(data);
            if (sections != null && sections.Count > 0)
            {
                foreach (MenyooPadAnalyzer.PeSection s in sections)
                {
                    long lo = s.RawAddress;
                    long hi = s.RawAddress + s.RawSize;
                    if (offset >= lo && offset + length <= hi) return true;
                }
                problem = "这个偏移不在任何 PE 节里，可能输错了（.text 一般从 0x" +
                          sections[0].RawAddress.ToString("X") + " 开始）。";
                return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- 读写

        /// <summary>读出某一段的十六进制和可见字符，方便人工确认没找错地方。</summary>
        public static string Peek(byte[] data, long offset, int length)
        {
            if (data == null || offset < 0 || length <= 0 || offset + length > data.Length) return "（超出文件范围）";
            var sb = new StringBuilder();
            for (int i = 0; i < length; i += 16)
            {
                sb.Append(offset.ToString("X8")).Append("  ");
                var ascii = new StringBuilder();
                for (int j = 0; j < 16; j++)
                {
                    if (i + j < length)
                    {
                        byte b = data[offset + i + j];
                        sb.Append(b.ToString("X2")).Append(' ');
                        ascii.Append(b >= 32 && b < 127 ? (char)b : '.');
                    }
                    else sb.Append("   ");
                }
                sb.Append(' ').Append(ascii).Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>把 hex 写进 data 的 offset 处。长度必须和 hex 一样长。返回被覆盖的原字节。</summary>
        public static bool Write(byte[] data, long offset, string hex, out byte[] original, out string problem)
        {
            original = new byte[0];
            problem = null;
            byte[] patch = UnHex(hex);
            if (patch.Length == 0)
            {
                problem = "补丁字节没写对，要用十六进制，比如 41 81 E0 40 08 00 00。";
                return false;
            }
            if (!Validate(data, offset, patch.Length, out problem)) return false;

            original = new byte[patch.Length];
            Array.Copy(data, offset, original, 0, patch.Length);
            Array.Copy(patch, 0, data, offset, patch.Length);
            return true;
        }

        /// <summary>把记录里的补丁按相反顺序撤掉，返回撤销处数。</summary>
        public static int Revert(byte[] data, List<Record> records, Action<string> log)
        {
            int n = 0;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                Record r = records[i];
                if (r.Offset < 0 || r.Offset + r.Original.Length > data.Length) continue;
                Array.Copy(r.Original, 0, data, r.Offset, r.Original.Length);
                n++;
            }
            if (log != null && n > 0) log("已撤销手动补丁 " + n + " 处");
            return n;
        }

        /// <summary>这段 hex 在文件里出现在哪些偏移（帮你确认没有打错位置）。</summary>
        public static List<long> Find(byte[] data, string hex)
        {
            var hits = new List<long>();
            byte[] needle = UnHex(hex);
            if (data == null || needle.Length == 0) return hits;
            int at = 0;
            while (true)
            {
                int idx = MenyooPad.IndexOf(data, needle, at);
                if (idx < 0) break;
                hits.Add(idx);
                at = idx + 1;
            }
            return hits;
        }

        // ---------------------------------------------------------------- 工具

        public static string Hex(byte[] b)
        {
            if (b == null || b.Length == 0) return string.Empty;
            var sb = new StringBuilder(b.Length * 3);
            foreach (byte x in b) sb.Append(x.ToString("X2")).Append(' ');
            return sb.ToString().TrimEnd();
        }

        public static byte[] UnHex(string s)
        {
            var list = new List<byte>();
            if (string.IsNullOrWhiteSpace(s)) return list.ToArray();
            var clean = new StringBuilder();
            foreach (char c in s)
            {
                if ((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')) clean.Append(c);
                else if (c == 'x' || c == 'X') continue;
            }
            string t = clean.ToString();
            for (int i = 0; i + 1 < t.Length; i += 2)
                list.Add(byte.Parse(t.Substring(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            return list.ToArray();
        }
    }
}
