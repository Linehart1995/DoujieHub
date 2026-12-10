using System;
using System.Collections.Generic;

namespace DoujieHub
{
    /// <summary>
    /// 组合键的门控掩码。
    ///
    /// 分析器找到并打补丁的三处「组合键计算点」只是把结果算出来写进全局标志；真正决定菜单弹不弹的是
    /// 它周围那段状态机：它先把手柄状态用 0x900（RB + 十字键左）掩掉，再和 0x900 比相等，
    /// 而且只有在十字键左按下去的时候才会走到这个比较，0x339DBB 那处还会用 0x900 的结果把标志覆写一遍。
    /// 所以只要组合里不含十字键左，计算点算得再对也不会触发 —— 这就是改成 RB + 十字键上后
    /// 手柄呼出菜单仍然是默认 RB + 十字键左的原因。
    ///
    /// 这里改的就是那几处掩码立即数：和弦掩码用完整的组合掩码，「只按了副键」那两处用副键掩码
    /// （十字键与 A/B/X/Y，不含肩键和摇杆按下）。
    /// </summary>
    internal static class MenyooPadGate
    {
        public sealed class Gate
        {
            public string Name;
            /// <summary>整条指令的字节；立即数在第 4 个字节起，共 4 字节小端。</summary>
            public byte[] Pattern;
            /// <summary>true = 这处比较的是「只按了副键」，用副键掩码；false = 完整的和弦掩码。</summary>
            public bool Single;
            /// <summary>这个构建里应该出现的次数；对不上就整体放弃，不盲改。</summary>
            public int Expected;
        }

        public static readonly Gate[] Gates =
        {
            new Gate
            {
                Name = "and r13d,和弦掩码",
                Pattern = new byte[] { 0x41, 0x81, 0xE5, 0x00, 0x09, 0x00, 0x00 },
                Single = false,
                Expected = 1
            },
            new Gate
            {
                Name = "test r12d,副键",
                Pattern = new byte[] { 0x41, 0xF7, 0xC4, 0x00, 0x01, 0x00, 0x00 },
                Single = true,
                Expected = 1
            },
            new Gate
            {
                Name = "cmp r13d,副键",
                Pattern = new byte[] { 0x41, 0x81, 0xFD, 0x00, 0x01, 0x00, 0x00 },
                Single = true,
                Expected = 1
            },
            new Gate
            {
                Name = "cmp r13d,和弦掩码",
                Pattern = new byte[] { 0x41, 0x81, 0xFD, 0x00, 0x09, 0x00, 0x00 },
                Single = false,
                Expected = 3
            },
            new Gate
            {
                Name = "test r14d,和弦掩码",
                Pattern = new byte[] { 0x41, 0xF7, 0xC6, 0x00, 0x09, 0x00, 0x00 },
                Single = false,
                Expected = 2
            }
        };

        /// <summary>搜索窗口：以组合键计算点为中心前后各这么多字节，避免命中 dll 里别的同形指令。</summary>
        private const int Window = 0x2000;

        private const int ImmAt = 3;

        /// <summary>
        /// 副键掩码：十字键与 A/B/X/Y 那几位。肩键（LB/RB）和摇杆按下（L3/R3）算主键，
        /// 不参与「只按了副键」这个判定 —— 上游原版就是 RB 当主键、十字键左当副键。
        /// </summary>
        public static uint SecondaryMask(uint mask)
        {
            return mask & 0x03FFu;
        }

        /// <summary>
        /// 把 [lo, hi] 范围内的门控掩码改成 <paramref name="mask"/>。任何一处数量对不上就整体放弃并返回 0，
        /// 不写半个补丁。
        /// </summary>
        public static int Patch(byte[] data, long lo, long hi, uint mask, Action<string> log, out string problem)
        {
            problem = null;
            if (data == null)
            {
                problem = "没有数据。";
                return 0;
            }

            uint secondary = SecondaryMask(mask);
            if (secondary == 0)
            {
                problem = "这个组合里没有十字键或 A/B/X/Y，门控判定没法跟着改（肩键和摇杆按下不能单独构成「只按了副键」）。" +
                          "请至少带一个十字键或功能键。";
                return 0;
            }

            long from = Math.Max(0, lo - Window);
            long to = Math.Min(data.Length - 1, hi + Window);

            int patched = 0;
            foreach (Gate gate in Gates)
            {
                uint imm = gate.Single ? secondary : mask;

                var hits = new List<int>();
                int at = (int)from;
                int last = (int)Math.Min(to, data.Length - gate.Pattern.Length);
                while (at <= last)
                {
                    int idx = MenyooPad.IndexOf(data, gate.Pattern, at);
                    if (idx < 0 || idx > last) break;
                    hits.Add(idx);
                    at = idx + 1;
                }

                if (hits.Count != gate.Expected)
                {
                    problem = "门控指令「" + gate.Name + "」在这个构建里找到 " + hits.Count + " 处，预期 " +
                              gate.Expected + " 处。已放弃改键，避免改坏别的地方。";
                    return 0;
                }

                foreach (int idx in hits)
                {
                    data[idx + ImmAt + 0] = (byte)(imm & 0xFF);
                    data[idx + ImmAt + 1] = (byte)((imm >> 8) & 0xFF);
                    data[idx + ImmAt + 2] = (byte)((imm >> 16) & 0xFF);
                    data[idx + ImmAt + 3] = (byte)((imm >> 24) & 0xFF);
                    patched++;
                    if (log != null)
                        log("门控掩码 " + gate.Name + " → 0x" + imm.ToString("X") + " @ 0x" + idx.ToString("X"));
                }
            }

            return patched;
        }

        /// <summary>自检：确认 [lo, hi] 范围内的门控立即数已经等于 <paramref name="mask"/> 对应的值。</summary>
        public static bool Verify(byte[] data, long lo, long hi, uint mask, out string detail)
        {
            detail = null;
            if (data == null)
            {
                detail = "没有数据。";
                return false;
            }

            uint secondary = SecondaryMask(mask);
            if (secondary == 0)
            {
                detail = "组合里没有副键。";
                return false;
            }

            long from = Math.Max(0, lo - Window);
            long to = Math.Min(data.Length - 1, hi + Window);

            foreach (Gate gate in Gates)
            {
                uint want = gate.Single ? secondary : mask;
                int at = (int)from;
                int last = (int)Math.Min(to, data.Length - gate.Pattern.Length);
                int seen = 0;
                while (at <= last)
                {
                    int idx = MenyooPad.IndexOf(data, gate.Pattern, at);
                    if (idx < 0 || idx > last) break;
                    seen++;
                    at = idx + 1;
                }

                if (seen != gate.Expected)
                {
                    detail = "「" + gate.Name + "」找到 " + seen + " 处，预期 " + gate.Expected + " 处。";
                    return false;
                }

                // 原始模式里带的是 0x900 / 0x100；补丁后立即数已经变了，所以按「指令前缀 + 期望立即数」再找一遍。
                byte[] want4 =
                {
                    (byte)(want & 0xFF),
                    (byte)((want >> 8) & 0xFF),
                    (byte)((want >> 16) & 0xFF),
                    (byte)((want >> 24) & 0xFF)
                };
                var patchedPattern = new byte[gate.Pattern.Length];
                Array.Copy(gate.Pattern, patchedPattern, gate.Pattern.Length);
                Array.Copy(want4, 0, patchedPattern, ImmAt, 4);

                int found = 0;
                at = (int)from;
                while (at <= last)
                {
                    int idx = MenyooPad.IndexOf(data, patchedPattern, at);
                    if (idx < 0 || idx > last) break;
                    found++;
                    at = idx + 1;
                }

                if (found != gate.Expected)
                {
                    detail = "「" + gate.Name + "」只有 " + found + " 处是 0x" + want.ToString("X") +
                             "，预期 " + gate.Expected + " 处。";
                    return false;
                }
            }

            detail = "门控掩码全部为 0x" + mask.ToString("X") + "（副键 0x" + secondary.ToString("X") + "）。";
            return true;
        }
    }
}
