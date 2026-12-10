using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Iced.Intel;

namespace DoujieHub
{
    /// <summary>
    /// 手柄组合键计算点（chord site）的数据模型。
    /// 由 <see cref="MenyooPadAnalyzer"/> 自动发现，不依赖任何写死的偏移或签名。
    /// </summary>
    internal sealed class PadSite
    {
        /// <summary>main = 真正驱动菜单开关的判定点；sync = 模态/捕获路径里的同步副本。</summary>
        public string Kind = "unknown";

        public long FileOffset;
        public ulong VA;
        public int Length;

        /// <summary>被替换掉的原始字节（用于校验与还原）。</summary>
        public byte[] Original = new byte[0];

        /// <summary>持有手柄掩码的寄存器，例如 edi / esi。</summary>
        public string MaskReg = string.Empty;

        /// <summary>组合键结果寄存器（32 位），例如 r14d / ebx / ecx。</summary>
        public string OutReg = string.Empty;

        /// <summary>「RB 未按下」标志寄存器（8 位），没有则为 null。</summary>
        public string RbFlagReg;

        /// <summary>true = 该标志表示「RB 未按下」；false = 「RB 已按下」。</summary>
        public bool RbFlagMeansReleased = true;

        /// <summary>
        /// 补丁用的临时寄存器（32 位）。必须是原始这段代码自己就会写掉的寄存器（mask / out 除外），
        /// 这样补丁不会破坏这段代码之外还活着的值。v3.3.0 的第一处计算点后面还要 test al,al，
        /// 硬用 eax 当临时寄存器会把那个分支改掉。
        /// </summary>
        public string ScratchReg;

        /// <summary>紧随其后的指令是否要读标志位（补丁结束时的标志位状态和原代码不同）。</summary>
        public bool NextReadsFlags;

        /// <summary>发现这一处的依据，写进报告方便人工复核。</summary>
        public string Evidence = string.Empty;

        public bool Patchable;
        public string PatchNote = string.Empty;

        public string Describe()
        {
            return Kind + " @ 文件 0x" + FileOffset.ToString("X") + " / VA 0x" + VA.ToString("X") +
                   "，长度 " + Length + " 字节，mask=" + MaskReg + "，out=" + OutReg +
                   (ScratchReg == null ? string.Empty : "，scratch=" + ScratchReg) +
                   (RbFlagReg == null ? "，无 RB 标志" : "，RB 标志=" + RbFlagReg);
        }
    }

    /// <summary>一次分析的完整结果，可落盘成 profile 反复使用。</summary>
    internal sealed class PadProfile
    {
        public const string AnalyzerVersion = "3";

        public string Sha256 = string.Empty;
        public long FileSize;
        public ulong ImageBase;
        public string TextName = ".text";
        public uint TextVA;
        public uint TextRaw;
        public uint TextRawSize;
        public int Instructions;
        public int ChordCandidates;
        public List<PadSite> Sites = new List<PadSite>();
        public List<string> Warnings = new List<string>();
        public List<string> PromptNotes = new List<string>();
        public string GeneratedUtc = string.Empty;

        public PadSite Main
        {
            get
            {
                foreach (PadSite s in Sites)
                    if (s.Kind == "main" && s.Patchable) return s;
                return null;
            }
        }

        public int PatchableCount
        {
            get { int n = 0; foreach (PadSite s in Sites) if (s.Patchable) n++; return n; }
        }

        public string Summary()
        {
            var sb = new StringBuilder();
            sb.Append("指令 ").Append(Instructions).Append(" 条，候选组合键点 ")
              .Append(ChordCandidates).Append(" 处，可打补丁 ").Append(PatchableCount).Append(" 处");
            PadSite main = Main;
            sb.Append(main != null ? "；主判定点 文件 0x" + main.FileOffset.ToString("X") : "；没有可用的主判定点");
            return sb.ToString();
        }

        // ------------------------------------------------------------ 落盘

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.Append("larp-pad-profile\t").Append(AnalyzerVersion).Append('\n');
            sb.Append("sha256\t").Append(Sha256).Append('\n');
            sb.Append("filesize\t").Append(FileSize).Append('\n');
            sb.Append("imagebase\t").Append(ImageBase.ToString("X")).Append('\n');
            sb.Append("text\t").Append(TextName).Append('\t').Append(TextVA.ToString("X"))
              .Append('\t').Append(TextRaw.ToString("X")).Append('\t').Append(TextRawSize.ToString("X")).Append('\n');
            sb.Append("instructions\t").Append(Instructions).Append('\n');
            sb.Append("candidates\t").Append(ChordCandidates).Append('\n');
            sb.Append("generated\t").Append(GeneratedUtc).Append('\n');
            foreach (string w in Warnings) sb.Append("warn\t").Append(w).Append('\n');
            foreach (string p in PromptNotes) sb.Append("prompt\t").Append(p).Append('\n');
            foreach (PadSite s in Sites)
            {
                sb.Append("site\t").Append(s.Kind)
                  .Append('\t').Append(s.FileOffset.ToString("X"))
                  .Append('\t').Append(s.VA.ToString("X"))
                  .Append('\t').Append(s.Length)
                  .Append('\t').Append(s.MaskReg)
                  .Append('\t').Append(s.OutReg)
                  .Append('\t').Append(s.RbFlagReg ?? "-")
                  .Append('\t').Append(s.RbFlagMeansReleased ? "1" : "0")
                  .Append('\t').Append(s.Patchable ? "1" : "0")
                  .Append('\t').Append(Hex(s.Original))
                  .Append('\t').Append(s.PatchNote.Replace('\t', ' ').Replace('\n', ' '))
                  .Append('\t').Append(s.Evidence.Replace('\t', ' ').Replace('\n', ' '))
                  .Append('\t').Append(s.ScratchReg ?? "-")
                  .Append('\t').Append(s.NextReadsFlags ? "1" : "0")
                  .Append('\n');
            }
            return sb.ToString();
        }

        public static PadProfile FromText(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var p = new PadProfile();
            bool any = false;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0) continue;
                string[] f = line.Split('\t');
                switch (f[0])
                {
                    case "larp-pad-profile":
                        // 旧版本的分析结果不含 scratch / 标志位检查，直接作废重算
                        if (f.Length < 2 || f[1] != AnalyzerVersion) return null;
                        any = true;
                        break;
                    case "sha256": p.Sha256 = f[1]; break;
                    case "filesize": p.FileSize = long.Parse(f[1], CultureInfo.InvariantCulture); break;
                    case "imagebase": p.ImageBase = ulong.Parse(f[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture); break;
                    case "text":
                        p.TextName = f[1];
                        p.TextVA = uint.Parse(f[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        p.TextRaw = uint.Parse(f[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        p.TextRawSize = uint.Parse(f[4], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        break;
                    case "instructions": p.Instructions = int.Parse(f[1], CultureInfo.InvariantCulture); break;
                    case "candidates": p.ChordCandidates = int.Parse(f[1], CultureInfo.InvariantCulture); break;
                    case "generated": p.GeneratedUtc = f[1]; break;
                    case "warn": p.Warnings.Add(f[1]); break;
                    case "prompt": p.PromptNotes.Add(f[1]); break;
                    case "site":
                        {
                            var s = new PadSite();
                            s.Kind = f[1];
                            s.FileOffset = long.Parse(f[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                            s.VA = ulong.Parse(f[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                            s.Length = int.Parse(f[4], CultureInfo.InvariantCulture);
                            s.MaskReg = f[5];
                            s.OutReg = f[6];
                            s.RbFlagReg = f[7] == "-" ? null : f[7];
                            s.RbFlagMeansReleased = f[8] == "1";
                            s.Patchable = f[9] == "1";
                            s.Original = UnHex(f[10]);
                            s.PatchNote = f.Length > 11 ? f[11] : string.Empty;
                            s.Evidence = f.Length > 12 ? f[12] : string.Empty;
                            s.ScratchReg = f.Length > 13 && f[13] != "-" ? f[13] : null;
                            s.NextReadsFlags = f.Length > 14 && f[14] == "1";
                            p.Sites.Add(s);
                            break;
                        }
                }
            }
            return any ? p : null;
        }

        private static string Hex(byte[] b)
        {
            var sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append(x.ToString("X2"));
            return sb.ToString();
        }

        private static byte[] UnHex(string s)
        {
            if (string.IsNullOrEmpty(s) || (s.Length & 1) != 0) return new byte[0];
            var r = new byte[s.Length / 2];
            for (int i = 0; i < r.Length; i++)
                r[i] = byte.Parse(s.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return r;
        }
    }

    /// <summary>
    /// 自动分析任意一份 Menyoo <c>dxgi.dll</c>，找出「RB + 十字键左」组合键的计算点，
    /// 并为每个点生成「任意键位 / 任意组合」的补丁字节。
    ///
    /// 思路（不依赖任何写死的偏移或签名，所以上游换版本也能用）：
    ///   1. 按 PE 节表把 VA 换算成文件偏移（不同版本的 .text RAW 不一样，写死换算会错）。
    ///   2. 用 Iced 线性反汇编 .text。
    ///   3. 找「RB 位探测」（and/test r32,800h 或 bt r32,11）+「十字键左位提取」
    ///      （shr r32,8 / and r32,100h / bt r32,8）+「合并」（cmovcc 或 and r32,r32）
    ///      在同一个窗口里、且都追到同一个手柄掩码寄存器的位置。
    ///   4. 往后再看几条指令：结果被 <c>xchg r8,[rip+disp]</c> 换进全局变量的就是主判定点，
    ///      只被 <c>mov [rip+disp],r8</c> 写进去的是模态同步副本。
    ///   5. 主判定点用一段定长模板替换：
    ///      bt mask,11 / setnc flag / mov eax,mask / not eax / and eax,CFG / sete al / movzx out,al
    ///      （24 字节），语义变成「(mask &amp; CFG) == CFG」，CFG 由启动器写入。
    /// </summary>
    internal static class MenyooPadAnalyzer
    {
        public const uint RbBit = 0x0800;
        public const uint LeftBit = 0x0100;

        private const int BackWindow = 10;
        private const int FwdWindow = 20;

        // ---------------------------------------------------------------- 入口

        public static PadProfile Analyze(byte[] data, Action<string> log)
        {
            var profile = new PadProfile();
            if (data == null || data.Length < 0x200)
            {
                profile.Warnings.Add("文件太小，不是有效的 PE。");
                return profile;
            }

            profile.FileSize = data.Length;
            profile.Sha256 = Sha256(data);
            profile.GeneratedUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

            List<PeSection> sections;
            try
            {
                profile.ImageBase = PeImageBase(data);
                sections = PeSections(data);
            }
            catch (Exception ex)
            {
                profile.Warnings.Add("PE 头解析失败：" + ex.Message);
                return profile;
            }

            PeSection text = null;
            foreach (PeSection s in sections)
                if (s.Name == ".text") { text = s; break; }
            if (text == null)
            {
                foreach (PeSection s in sections)
                    if ((s.Characteristics & 0x20000000) != 0) { text = s; break; }
            }
            if (text == null)
            {
                profile.Warnings.Add("没有找到可执行节。");
                return profile;
            }

            profile.TextName = text.Name;
            profile.TextVA = text.VirtualAddress;
            profile.TextRaw = text.RawAddress;
            profile.TextRawSize = text.RawSize;

            int codeLen = (int)Math.Min((long)text.RawSize, data.Length - text.RawAddress);
            if (codeLen <= 0)
            {
                profile.Warnings.Add(".text 节为空。");
                return profile;
            }
            var code = new byte[codeLen];
            Array.Copy(data, (int)text.RawAddress, code, 0, codeLen);

            List<Instruction> ins;
            try
            {
                ins = Decode(code, profile.ImageBase + text.VirtualAddress, out int count);
                profile.Instructions = count;
            }
            catch (Exception ex)
            {
                profile.Warnings.Add("反汇编失败：" + ex.Message);
                return profile;
            }
            if (log != null) log("反汇编 " + profile.TextName + "：" + ins.Count + " 条指令");

            FindChordSites(data, text, ins, profile, log);

            if (profile.Sites.Count == 0)
                profile.Warnings.Add("没有找到「RB + 十字键左」组合键计算点，这个构建可能改了呼出逻辑。");

            return profile;
        }

        /// <summary>
        /// 诊断用：把每个组合键点前后的指令原样打印出来（不参与任何补丁逻辑）。
        /// 上游换了构建、分析器找不到主判定点时，用它看清单到底变成了什么样子。
        /// </summary>
        public static string DumpAround(byte[] data, PadProfile profile, int before = 24, int after = 60)
        {
            var sb = new StringBuilder();
            if (data == null || profile == null) return "(没有可打印的内容)";

            PeSection text = null;
            try
            {
                foreach (PeSection s in PeSections(data))
                    if (s.Name == ".text") { text = s; break; }
            }
            catch (Exception ex)
            {
                return "(PE 头解析失败：" + ex.Message + ")";
            }
            if (text == null) return "(没有 .text 节)";

            int codeLen = (int)Math.Min((long)text.RawSize, data.Length - text.RawAddress);
            if (codeLen <= 0) return "(.text 节为空)";
            var code = new byte[codeLen];
            Array.Copy(data, (int)text.RawAddress, code, 0, codeLen);

            List<Instruction> ins = Decode(code, profile.ImageBase + text.VirtualAddress, out _);

            foreach (PadSite site in profile.Sites)
            {
                sb.Append("=== site ").Append(site.Kind)
                  .Append(" file=0x").Append(site.FileOffset.ToString("X"))
                  .Append(" va=0x").Append(site.VA.ToString("X"))
                  .Append(" len=").Append(site.Length)
                  .Append(" mask=").Append(site.MaskReg)
                  .Append(" out=").Append(site.OutReg)
                  .Append(" flag=").Append(site.RbFlagReg ?? "-")
                  .Append(" patchable=").Append(site.Patchable)
                  .AppendLine();

                int idx = -1;
                for (int i = 0; i < ins.Count; i++)
                    if (ins[i].IP == site.VA) { idx = i; break; }
                if (idx < 0) { sb.AppendLine("    (找不到起始指令)"); continue; }

                int from = Math.Max(0, idx - before);
                int to = Math.Min(ins.Count - 1, idx + after);
                for (int i = from; i <= to; i++)
                {
                    sb.Append(i == idx ? " >> " : "    ")
                      .Append("0x").Append(ins[i].IP.ToString("X"))
                      .Append("  ").Append(ins[i].ToString())
                      .AppendLine();
                }
            }
            return sb.ToString();
        }

        private static List<Instruction> Decode(byte[] code, ulong startIp, out int count)
        {
            var decoder = Iced.Intel.Decoder.Create(64, new ByteArrayCodeReader(code), DecoderOptions.None);
            decoder.IP = startIp;
            var list = new List<Instruction>(code.Length / 4 + 16);
            ulong end = startIp + (ulong)code.Length;
            count = 0;
            while (decoder.IP < end)
            {
                Instruction i;
                try { i = decoder.Decode(); }
                catch { break; }
                if (i.Code == Code.INVALID) break;
                list.Add(i);
                count++;
            }
            return list;
        }

        // ---------------------------------------------------------------- 组合键点

        private static void FindChordSites(byte[] data, PeSection text, List<Instruction> ins,
                                           PadProfile profile, Action<string> log)
        {
            int n = ins.Count;
            var seen = new HashSet<long>();
            int candidates = 0;

            for (int i = 0; i < n; i++)
            {
                int rbReg;
                if (!IsRbProbe(ins[i], out rbReg)) continue;
                candidates++;

                // --- 掩码寄存器：往前找 mov rbReg, mask
                int maskReg = -1;
                int spanStart = i;
                for (int j = i; j >= Math.Max(0, i - 4); j--)
                {
                    if (IsMovRegReg(ins[j], out int dst, out int src) && dst == rbReg && src != rbReg)
                    {
                        maskReg = src;
                        spanStart = j;
                        break;
                    }
                }
                if (maskReg < 0) maskReg = rbReg;

                // --- 十字键左位提取
                int leftIdx = -1;
                int lo = Math.Max(0, i - BackWindow);
                int hi = Math.Min(n - 1, i + FwdWindow);
                for (int j = lo; j <= hi; j++)
                {
                    if (j == i) continue;
                    if (IsLeftExtract(ins[j], maskReg, ins, j)) { leftIdx = j; break; }
                }
                if (leftIdx < 0) continue;

                // --- 合并指令（必须在两个探测之后）
                int combIdx = -1;
                int from = Math.Max(i, leftIdx) + 1;
                for (int j = from; j <= Math.Min(n - 1, from + FwdWindow); j++)
                {
                    if (IsCombine(ins[j], out int dst, out int a, out int b))
                    {
                        combIdx = j;
                        break;
                    }
                }
                if (combIdx < 0) continue;

                int outReg;
                if (!IsCombine(ins[combIdx], out outReg, out int ca, out int cb)) continue;

                // 合并的两个操作数必须分别来自 RB 侧和十字键左侧
                bool rbSide = ca == rbReg || cb == rbReg;
                if (!rbSide) continue;

                // --- span 内不允许控制流，也不允许改写掩码寄存器
                int s0 = Math.Min(spanStart, Math.Min(i, leftIdx));
                int s1 = combIdx;
                bool bad = false;
                for (int j = s0; j <= s1; j++)
                {
                    Instruction t = ins[j];
                    if (IsControlFlow(t)) { bad = true; break; }
                    if (WritesRegister(t, maskReg)) { bad = true; break; }
                }
                if (bad) continue;

                // --- RB 标志寄存器（sete/setnc r8）
                string rbFlag = null;
                bool released = true;
                for (int j = s0; j <= s1; j++)
                {
                    if (!IsSetcc8(ins[j], out int r8, out bool zeroMeaning)) continue;
                    rbFlag = RegName8(r8);
                    released = zeroMeaning;
                    break;
                }

                // --- 判定主 / 同步：顺着「结果寄存器」做一次前向数据流。
                //     中间会有条件跳转，所以不能线性扫；只要结果（或它的拷贝）被 xchg 进全局变量，
                //     那就是驱动菜单开关的边沿检测点（PAD_PREV_OPEN.swap）。
                string kind = ClassifySink(ins, s1, outReg);

                // 补丁要用的临时寄存器：必须是原始这段代码自己就会写掉的寄存器（mask / out 除外），
                // 这样补丁不会破坏这段代码之外还活着的值。
                string scratch = FindScratch(ins, s0, s1, maskReg, outReg);

                // 补丁结束时的标志位状态和原代码不同；紧接着的指令如果要读标志位就不能改。
                bool nextReadsFlags = s1 + 1 < ins.Count && ReadsFlags(ins[s1 + 1]);

                long fileOff = (long)(ins[s0].IP - profile.ImageBase - text.VirtualAddress + text.RawAddress);
                if (!seen.Add(fileOff)) continue;

                var site = new PadSite
                {
                    Kind = kind,
                    FileOffset = fileOff,
                    VA = ins[s0].IP,
                    Length = (int)(ins[s1].NextIP - ins[s0].IP),
                    MaskReg = RegName32(maskReg),
                    OutReg = RegName32(outReg),
                    RbFlagReg = rbFlag,
                    RbFlagMeansReleased = released,
                    ScratchReg = scratch,
                    NextReadsFlags = nextReadsFlags,
                    Evidence = BuildEvidence(ins, s0, i, leftIdx, s1)
                };
                if (site.Length <= 0 || fileOff < 0 || fileOff + site.Length > data.Length)
                {
                    site.PatchNote = "跨出文件范围，放弃";
                    profile.Sites.Add(site);
                    continue;
                }
                site.Original = new byte[site.Length];
                Array.Copy(data, (int)fileOff, site.Original, 0, site.Length);

                byte[] probe = BuildPatch(site, MenyooPad.DefaultMask);
                if (probe == null)
                {
                    site.Patchable = false;
                    site.PatchNote = rbFlag == null
                        ? "模板放不下（可用 " + site.Length + " 字节）"
                        : "带 RB 标志的模板需要 23 字节，只有 " + site.Length + " 字节";
                }
                else if (rbFlag == null && nextReadsFlags)
                {
                    site.Patchable = false;
                    site.PatchNote = "紧随其后的指令要读标志位，补丁会改掉它的分支，放弃";
                }
                else
                {
                    site.Patchable = true;
                    site.PatchNote = "模板 " + probe.Length + " 字节，余 " + (site.Length - probe.Length) + " 字节填 nop";
                }
                profile.Sites.Add(site);
            }

            profile.ChordCandidates = candidates;
            if (log != null)
                foreach (PadSite s in profile.Sites) log("  " + s.Describe() + " → " + s.PatchNote);
        }

        private static string BuildEvidence(List<Instruction> ins, int s0, int rb, int left, int comb)
        {
            var sb = new StringBuilder();
            sb.Append("rb=").Append(ins[rb].ToString());
            sb.Append(" | left=").Append(ins[left].ToString());
            sb.Append(" | combine=").Append(ins[comb].ToString());
            sb.Append(" | span=").Append(ins[s0].ToString()).Append(" … ").Append(ins[comb].ToString());
            return sb.ToString();
        }

        /// <summary>
        /// 从合并指令往后做一次小数据流：跟踪「当前持有组合键结果」的寄存器集合，
        /// 看它最终是被 xchg 进全局变量（main，边沿检测）还是只被 mov 写进去（sync，模态同步）。
        /// 中间的条件跳转不打断扫描，只有 ret / call 才停。
        /// </summary>
        private static string ClassifySink(List<Instruction> ins, int combIdx, int outReg)
        {
            var holders = new HashSet<int>();
            holders.Add(outReg);
            string kind = "unknown";
            int n = ins.Count;

            for (int j = combIdx + 1; j <= Math.Min(n - 1, combIdx + 40); j++)
            {
                Instruction t = ins[j];
                if (t.Mnemonic == Mnemonic.Ret || t.Mnemonic == Mnemonic.Call) break;

                // 结果被搬到另一个寄存器
                if (IsMovRegReg(t, out int d, out int s))
                {
                    if (holders.Contains(s)) holders.Add(d);
                    else holders.Remove(d);
                    continue;
                }

                // xchg r8,[rip+disp] → 原子交换，这就是主判定点。
                // 注意编码是 86 /r（XCHG r/m8, r8），Iced 可能把内存放在 Op0、寄存器放在 Op1，两种都要认。
                if (t.Mnemonic == Mnemonic.Xchg && t.OpCount == 2 &&
                    t.IsIPRelativeMemoryOperand &&
                    (t.Op0Kind == OpKind.Memory || t.Op1Kind == OpKind.Memory))
                {
                    int r8 = -1;
                    if (t.Op0Kind == OpKind.Register) r8 = Gpr8Index(t.Op0Register);
                    else if (t.Op1Kind == OpKind.Register) r8 = Gpr8Index(t.Op1Register);
                    if (r8 >= 0 && holders.Contains(r8)) return "main";
                }

                // mov [rip+disp],r8 → 普通写入，模态同步副本
                if (t.Mnemonic == Mnemonic.Mov && t.OpCount == 2 &&
                    t.Op0Kind == OpKind.Memory && t.Op1Kind == OpKind.Register &&
                    t.IsIPRelativeMemoryOperand)
                {
                    int r8 = Gpr8Index(t.Op1Register);
                    if (r8 >= 0 && holders.Contains(r8) && kind == "unknown") kind = "sync";
                }

                // 任何改写持有者的指令都把它踢出集合
                if (t.OpCount > 0 && t.Op0Kind == OpKind.Register && WritesOp0(t.Mnemonic))
                {
                    int d32 = Gpr32Index(t.Op0Register);
                    int d8 = Gpr8Index(t.Op0Register);
                    if (d32 >= 0) holders.Remove(d32);
                    if (d8 >= 0) holders.Remove(d8);
                }
            }
            return kind == "unknown" ? "sync" : kind;
        }

        // ---------------------------------------------------------------- 补丁字节

        /// <summary>
        /// 为一个组合键点生成补丁字节，长度正好等于 <see cref="PadSite.Length"/>。
        /// 语义：out = ((mask &amp; cfg) == cfg) ? 1 : 0，flag = (mask &amp; RB) == 0（保持原语义）。
        ///
        /// 两套模板：
        ///   · 带 RB 标志寄存器的老版本（≤v3.2.x）：沿用「eax 当临时寄存器 + sete al」的 24 字节模板，实测放得下；
        ///   · 没有 RB 标志寄存器的新版本（v3.3.0 起）：用「原代码自己就会写掉的寄存器」当临时寄存器
        ///     （<see cref="PadSite.ScratchReg"/>），全程只碰 32 位寄存器，不碰 8 位寄存器名。
        ///     顺序是 mov s,mask / not s / and s,cfg / neg s / sbb out,out / inc out，
        ///     结果同样是「选中的键全部按住 → 1」。
        /// </summary>
        public static byte[] BuildPatch(PadSite site, uint cfg)
        {
            if (site == null || site.Length <= 0) return null;
            int mask = Gpr32Index(site.MaskReg);
            int outReg = Gpr32Index(site.OutReg);
            int flag = site.RbFlagReg == null ? -1 : Gpr8Index(site.RbFlagReg);
            if (mask < 0 || outReg < 0) return null;

            var b = new List<byte>();

            if (flag >= 0)
            {
                // bt mask,11            ; CF = RB 位
                if (mask >= 8) b.Add(0x41);
                b.Add(0x0F); b.Add(0xBA); b.Add((byte)(0xE0 | (mask & 7))); b.Add(0x0B);

                // setnc / setc flag     ; 保持原来的「RB 未按下 / 已按下」语义
                if (flag >= 8) b.Add(0x41);
                else if (flag >= 4) b.Add(0x40);
                b.Add(0x0F);
                b.Add((byte)(site.RbFlagMeansReleased ? 0x93 : 0x92));
                b.Add((byte)(0xC0 | (flag & 7)));

                // mov eax,mask
                if (mask >= 8) b.Add(0x41);
                b.Add(0x8B); b.Add((byte)(0xC0 | (mask & 7)));

                // not eax
                b.Add(0xF7); b.Add(0xD0);

                // and eax,cfg           ; (~mask & cfg)
                b.Add(0x25);
                b.Add((byte)(cfg & 0xFF)); b.Add((byte)((cfg >> 8) & 0xFF));
                b.Add((byte)((cfg >> 16) & 0xFF)); b.Add((byte)((cfg >> 24) & 0xFF));

                // sete al              ; ZF = ((mask & cfg) == cfg)
                b.Add(0x0F); b.Add(0x94); b.Add(0xC0);

                // movzx out,al         ; 结果寄存器全 32 位干净
                if (outReg >= 8) b.Add(0x44);
                b.Add(0x0F); b.Add(0xB6);
                b.Add((byte)(0xC0 | ((outReg & 7) << 3)));
            }
            else
            {
                int s = site.ScratchReg == null ? 0 : Gpr32Index(site.ScratchReg);
                if (s < 0) s = 0;
                // 临时寄存器不能和 mask / out 抢同一个，也不能是 esp / ebp
                if (s == mask || s == outReg || s == 4 || s == 5) return null;

                // mov s,mask
                int rex = 0x40 | (s >= 8 ? 0x04 : 0) | (mask >= 8 ? 0x01 : 0);
                if (rex != 0x40) b.Add((byte)rex);
                b.Add(0x8B); b.Add((byte)(0xC0 | ((s & 7) << 3) | (mask & 7)));

                // not s                ; s = ~mask
                if (s >= 8) b.Add(0x41);
                b.Add(0xF7); b.Add((byte)(0xD0 | (s & 7)));

                // and s,cfg            ; s = ~mask & cfg（全部按住时为 0）
                if (s >= 8) b.Add(0x41);
                b.Add(0x81); b.Add((byte)(0xE0 | (s & 7)));
                b.Add((byte)(cfg & 0xFF)); b.Add((byte)((cfg >> 8) & 0xFF));
                b.Add((byte)((cfg >> 16) & 0xFF)); b.Add((byte)((cfg >> 24) & 0xFF));

                // neg s                ; CF = (s != 0)
                if (s >= 8) b.Add(0x41);
                b.Add(0xF7); b.Add((byte)(0xD8 | (s & 7)));

                // sbb out,out          ; out = -CF（全部按住 → 0）
                if (outReg >= 8) b.Add(0x45);
                b.Add(0x19); b.Add((byte)(0xC0 | ((outReg & 7) << 3) | (outReg & 7)));

                // inc out              ; 全部按住 → 1，否则 0
                if (outReg >= 8) b.Add(0x41);
                b.Add(0xFF); b.Add((byte)(0xC0 | (outReg & 7)));
            }

            if (b.Count > site.Length) return null;
            while (b.Count < site.Length) b.Add(0x90);
            return b.ToArray();
        }

        /// <summary>把补丁字节重新解码一遍，确认指令序列和长度都对得上。</summary>
        public static bool VerifyPatch(PadSite site, byte[] patch, out string detail)
        {
            detail = string.Empty;
            if (patch == null || patch.Length != site.Length)
            {
                detail = "长度不一致";
                return false;
            }
            var decoder = Iced.Intel.Decoder.Create(64, new ByteArrayCodeReader(patch), DecoderOptions.None);
            decoder.IP = site.VA;
            var sb = new StringBuilder();
            var mnemonics = new List<string>();
            int total = 0;
            int guard = 0;
            while (total < patch.Length && guard++ < 32)
            {
                Instruction i;
                try { i = decoder.Decode(); }
                catch { detail = "补丁字节无法解码"; return false; }
                if (i.Code == Code.INVALID) { detail = "补丁字节解码出 INVALID"; return false; }
                sb.Append(i.ToString()).Append(" ; ");
                if (i.Mnemonic != Mnemonic.Nop) mnemonics.Add(i.Mnemonic.ToString());
                total += i.Length;
            }
            if (total != patch.Length)
            {
                detail = "解码总长 " + total + " ≠ " + patch.Length;
                return false;
            }

            // 指令序列必须正好是模板（多出来的都是 nop 填充）
            string[] expect = site.RbFlagReg == null
                ? new[] { "mov", "not", "and", "neg", "sbb", "inc" }
                : new[] { "bt", "set", "mov", "not", "and", "sete", "movzx" };
            if (mnemonics.Count != expect.Length)
            {
                detail = "指令条数 " + mnemonics.Count + " ≠ 模板 " + expect.Length + "（" + sb + "）";
                return false;
            }
            for (int k = 0; k < expect.Length; k++)
            {
                string got = mnemonics[k].ToLowerInvariant();
                bool ok = expect[k] == "set"
                    ? got.StartsWith("set", StringComparison.Ordinal)
                    : string.Equals(got, expect[k], StringComparison.Ordinal);
                if (!ok)
                {
                    detail = "第 " + (k + 1) + " 条指令是 " + mnemonics[k] + "，模板要 " + expect[k] + "（" + sb + "）";
                    return false;
                }
            }

            detail = sb.ToString();
            return true;
        }

        // ---------------------------------------------------------------- 指令判定

        private static bool IsRbProbe(Instruction ins, out int reg)
        {
            reg = -1;
            if (ins.OpCount != 2) return false;
            if (ins.Op0Kind != OpKind.Register) return false;

            if (ins.Mnemonic == Mnemonic.And || ins.Mnemonic == Mnemonic.Test)
            {
                if (ins.Op1Kind != OpKind.Immediate32) return false;
                if (ins.Immediate32 != RbBit) return false;
                reg = Gpr32Index(ins.Op0Register);
                return reg >= 0;
            }
            if (ins.Mnemonic == Mnemonic.Bt)
            {
                if (ins.Op1Kind != OpKind.Immediate8) return false;
                if (ins.Immediate8 != 11) return false;
                reg = Gpr32Index(ins.Op0Register);
                return reg >= 0;
            }
            return false;
        }

        /// <summary>十字键左位提取：shr r32,8（源必须是掩码或其副本）、and/test r32,100h、bt r32,8。</summary>
        private static bool IsLeftExtract(Instruction ins, int maskReg, List<Instruction> all, int idx)
        {
            if (ins.OpCount != 2) return false;

            if (ins.Mnemonic == Mnemonic.Shr && ins.Op0Kind == OpKind.Register && ins.Op1Kind == OpKind.Immediate8)
            {
                if (ins.Immediate8 != 8) return false;
                int r = Gpr32Index(ins.Op0Register);
                if (r < 0) return false;
                return r == maskReg || TracesTo(all, idx, r, maskReg, 4);
            }
            if ((ins.Mnemonic == Mnemonic.And || ins.Mnemonic == Mnemonic.Test) &&
                ins.Op0Kind == OpKind.Register && ins.Op1Kind == OpKind.Immediate32)
            {
                if (ins.Immediate32 != LeftBit) return false;
                int r = Gpr32Index(ins.Op0Register);
                if (r < 0) return false;
                return r == maskReg || TracesTo(all, idx, r, maskReg, 4);
            }
            if (ins.Mnemonic == Mnemonic.Bt && ins.Op0Kind == OpKind.Register && ins.Op1Kind == OpKind.Immediate8)
            {
                if (ins.Immediate8 != 8) return false;
                int r = Gpr32Index(ins.Op0Register);
                if (r < 0) return false;
                return r == maskReg || TracesTo(all, idx, r, maskReg, 4);
            }
            return false;
        }

        /// <summary>reg 在 idx 之前是否由 maskReg（或其副本）通过一次 mov 赋值而来。</summary>
        private static bool TracesTo(List<Instruction> all, int idx, int reg, int maskReg, int depth)
        {
            int cur = reg;
            for (int j = idx - 1; j >= 0 && j >= idx - depth; j--)
            {
                Instruction t = all[j];
                if (IsMovRegReg(t, out int dst, out int src))
                {
                    if (dst == cur)
                    {
                        if (src == maskReg) return true;
                        cur = src;
                        continue;
                    }
                }
                else if (WritesRegister(t, cur))
                {
                    return false;
                }
            }
            return cur == maskReg;
        }

        private static bool IsMovRegReg(Instruction ins, out int dst, out int src)
        {
            dst = -1; src = -1;
            if (ins.Mnemonic != Mnemonic.Mov) return false;
            if (ins.OpCount != 2) return false;
            if (ins.Op0Kind != OpKind.Register || ins.Op1Kind != OpKind.Register) return false;
            dst = Gpr32Index(ins.Op0Register);
            src = Gpr32Index(ins.Op1Register);
            return dst >= 0 && src >= 0;
        }

        private static bool IsCombine(Instruction ins, out int dst, out int a, out int b)
        {
            dst = -1; a = -1; b = -1;
            if (ins.OpCount != 2) return false;
            if (ins.Op0Kind != OpKind.Register || ins.Op1Kind != OpKind.Register) return false;
            if (ins.Mnemonic == Mnemonic.And)
            {
                dst = Gpr32Index(ins.Op0Register);
                a = dst;
                b = Gpr32Index(ins.Op1Register);
                return dst >= 0 && b >= 0;
            }
            Mnemonic m = ins.Mnemonic;
            if (m == Mnemonic.Cmove || m == Mnemonic.Cmovne ||
                m == Mnemonic.Cmova || m == Mnemonic.Cmovae ||
                m == Mnemonic.Cmovb || m == Mnemonic.Cmovbe ||
                m == Mnemonic.Cmovg || m == Mnemonic.Cmovge ||
                m == Mnemonic.Cmovl || m == Mnemonic.Cmovle)
            {
                dst = Gpr32Index(ins.Op0Register);
                a = dst;
                b = Gpr32Index(ins.Op1Register);
                return dst >= 0 && b >= 0;
            }
            return false;
        }

        private static bool IsSetcc8(Instruction ins, out int reg, out bool zeroMeaning)
        {
            reg = -1; zeroMeaning = true;
            if (ins.OpCount != 1 || ins.Op0Kind != OpKind.Register) return false;
            Mnemonic m = ins.Mnemonic;
            bool isSet = false;
            switch (m)
            {
                case Mnemonic.Sete: case Mnemonic.Setae:
                    zeroMeaning = true; isSet = true; break;
                case Mnemonic.Setne: case Mnemonic.Setb:
                    zeroMeaning = false; isSet = true; break;
            }
            if (!isSet) return false;
            reg = Gpr8Index(ins.Op0Register);
            return reg >= 0;
        }

        private static bool IsControlFlow(Instruction ins)
        {
            switch (ins.Mnemonic)
            {
                case Mnemonic.Call:
                case Mnemonic.Ret:
                case Mnemonic.Jmp:
                case Mnemonic.Je: case Mnemonic.Jne:
                case Mnemonic.Ja: case Mnemonic.Jae: case Mnemonic.Jb: case Mnemonic.Jbe:
                case Mnemonic.Jg: case Mnemonic.Jge: case Mnemonic.Jl: case Mnemonic.Jle:
                case Mnemonic.Js: case Mnemonic.Jns: case Mnemonic.Jo: case Mnemonic.Jno:
                case Mnemonic.Jp: case Mnemonic.Jnp:
                    return true;
            }
            return false;
        }

        private static bool WritesRegister(Instruction ins, int reg32)
        {
            if (reg32 < 0 || ins.OpCount == 0) return false;
            if (ins.Op0Kind != OpKind.Register) return false;
            if (IsControlFlow(ins)) return false;
            if (!WritesOp0(ins.Mnemonic)) return false;
            if (Gpr32Index(ins.Op0Register) == reg32) return true;
            // 8 位写法算同一个寄存器（al 写 eax，r14b 写 r14d）
            return Gpr8Index(ins.Op0Register) == reg32;
        }

        /// <summary>Op0 是否是该指令的写入目标（test / cmp / bt / push 不写）。</summary>
        private static bool WritesOp0(Mnemonic m)
        {
            switch (m)
            {
                case Mnemonic.Test:
                case Mnemonic.Cmp:
                case Mnemonic.Bt:
                case Mnemonic.Push:
                case Mnemonic.Mul:
                case Mnemonic.Div:
                case Mnemonic.Idiv:
                    return false;
            }
            return true;
        }

        /// <summary>
        /// 原始 span 里第一个被写掉的 32 位通用寄存器（mask / out 除外），补丁拿它当临时寄存器。
        /// 原代码自己就会写掉它，说明这段代码之外没有别的地方还等着它的值。
        /// </summary>
        private static string FindScratch(List<Instruction> ins, int s0, int s1, int maskReg, int outReg)
        {
            for (int j = s0; j <= s1; j++)
            {
                Instruction t = ins[j];
                if (t.OpCount == 0 || t.Op0Kind != OpKind.Register) continue;
                if (!WritesOp0(t.Mnemonic)) continue;
                int r = Gpr32Index(t.Op0Register);
                if (r < 0) r = Gpr8Index(t.Op0Register);
                if (r < 0 || r == maskReg || r == outReg) continue;
                if (r == 4 || r == 5) continue;   // esp / ebp 不能当临时寄存器
                return RegName32(r);
            }
            return null;
        }

        private static readonly HashSet<string> FlagReaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "je", "jne", "ja", "jae", "jb", "jbe", "jg", "jge", "jl", "jle", "jo", "jno", "jp", "jnp", "js", "jns",
            "jcxz", "jecxz", "jrcxz",
            "cmove", "cmovne", "cmova", "cmovae", "cmovb", "cmovbe", "cmovg", "cmovge", "cmovl", "cmovle",
            "cmovo", "cmovno", "cmovp", "cmovnp", "cmovs", "cmovns",
            "sete", "setne", "seta", "setae", "setb", "setbe", "setg", "setge", "setl", "setle",
            "seto", "setno", "setp", "setnp", "sets", "setns",
            "adc", "sbb", "rcl", "rcr", "adcx", "adox"
        };

        /// <summary>这条指令是否要读标志位（jcc / cmovcc / setcc / adc / sbb / rcl / rcr）。</summary>
        private static bool ReadsFlags(Instruction ins)
        {
            return FlagReaders.Contains(ins.Mnemonic.ToString());
        }

        // ---------------------------------------------------------------- 寄存器

        private static int Gpr32Index(string name)
        {
            switch (name)
            {
                case "eax": return 0; case "ecx": return 1; case "edx": return 2; case "ebx": return 3;
                case "esp": return 4; case "ebp": return 5; case "esi": return 6; case "edi": return 7;
                case "r8d": return 8; case "r9d": return 9; case "r10d": return 10; case "r11d": return 11;
                case "r12d": return 12; case "r13d": return 13; case "r14d": return 14; case "r15d": return 15;
            }
            return -1;
        }

        private static int Gpr32Index(Register r)
        {
            switch (r)
            {
                case Register.EAX: return 0; case Register.ECX: return 1; case Register.EDX: return 2;
                case Register.EBX: return 3; case Register.ESP: return 4; case Register.EBP: return 5;
                case Register.ESI: return 6; case Register.EDI: return 7;
                case Register.R8D: return 8; case Register.R9D: return 9; case Register.R10D: return 10;
                case Register.R11D: return 11; case Register.R12D: return 12; case Register.R13D: return 13;
                case Register.R14D: return 14; case Register.R15D: return 15;
            }
            return -1;
        }

        private static int Gpr8Index(string name)
        {
            switch (name)
            {
                case "al": return 0; case "cl": return 1; case "dl": return 2; case "bl": return 3;
                case "spl": return 4; case "bpl": return 5; case "sil": return 6; case "dil": return 7;
                case "r8b": return 8; case "r9b": return 9; case "r10b": return 10; case "r11b": return 11;
                case "r12b": return 12; case "r13b": return 13; case "r14b": return 14; case "r15b": return 15;
            }
            return -1;
        }

        private static int Gpr8Index(Register r)
        {
            switch (r)
            {
                case Register.AL: return 0; case Register.CL: return 1; case Register.DL: return 2;
                case Register.BL: return 3; case Register.SPL: return 4; case Register.BPL: return 5;
                case Register.SIL: return 6; case Register.DIL: return 7;
                case Register.R8L: return 8; case Register.R9L: return 9; case Register.R10L: return 10;
                case Register.R11L: return 11; case Register.R12L: return 12; case Register.R13L: return 13;
                case Register.R14L: return 14; case Register.R15L: return 15;
            }
            return -1;
        }

        private static string RegName32(int i)
        {
            string[] n = { "eax", "ecx", "edx", "ebx", "esp", "ebp", "esi", "edi",
                           "r8d", "r9d", "r10d", "r11d", "r12d", "r13d", "r14d", "r15d" };
            return i >= 0 && i < n.Length ? n[i] : "?";
        }

        private static string RegName8(int i)
        {
            string[] n = { "al", "cl", "dl", "bl", "spl", "bpl", "sil", "dil",
                           "r8b", "r9b", "r10b", "r11b", "r12b", "r13b", "r14b", "r15b" };
            return i >= 0 && i < n.Length ? n[i] : "?";
        }

        // ---------------------------------------------------------------- PE

        internal sealed class PeSection
        {
            public string Name = string.Empty;
            public uint VirtualSize;
            public uint VirtualAddress;
            public uint RawSize;
            public uint RawAddress;
            public uint Characteristics;
        }

        internal static ulong PeImageBase(byte[] data)
        {
            int pe = BitConverter.ToInt32(data, 0x3C);
            return BitConverter.ToUInt64(data, pe + 24 + 24);
        }

        internal static List<PeSection> PeSections(byte[] data)
        {
            int pe = BitConverter.ToInt32(data, 0x3C);
            int count = BitConverter.ToInt16(data, pe + 6);
            int optSize = BitConverter.ToInt16(data, pe + 20);
            int table = pe + 24 + optSize;
            var list = new List<PeSection>();
            for (int i = 0; i < count; i++)
            {
                int o = table + i * 40;
                if (o + 40 > data.Length) break;
                list.Add(new PeSection
                {
                    Name = Encoding.ASCII.GetString(data, o, 8).TrimEnd('\0'),
                    VirtualSize = BitConverter.ToUInt32(data, o + 8),
                    VirtualAddress = BitConverter.ToUInt32(data, o + 12),
                    RawSize = BitConverter.ToUInt32(data, o + 16),
                    RawAddress = BitConverter.ToUInt32(data, o + 20),
                    Characteristics = BitConverter.ToUInt32(data, o + 36)
                });
            }
            return list;
        }

        internal static string Sha256(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(data);
                var sb = new StringBuilder(h.Length * 2);
                foreach (byte x in h) sb.Append(x.ToString("X2"));
                return sb.ToString();
            }
        }
    }
}
