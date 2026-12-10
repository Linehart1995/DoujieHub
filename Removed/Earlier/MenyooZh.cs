using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// Menyoo 汉化总控。
    ///
    /// 汉化拆成互相独立的四块，可以单独开、单独关、单独剔除：
    ///   · 菜单（Menu）    —— dxgi.dll 里硬编码的菜单行
    ///   · 消息（Message） —— 屏幕通知与状态消息
    ///   · 提示（Hint）    —— 操作提示、按键说明、底部提示胶囊
    ///   · 语言包（Lang）  —— zh-CN.json 的外挂补充
    ///
    /// 以后官方把某一块补全了，把那一块关掉就行，不用整套重来。
    ///
    /// 语言包走「择优」：官方翻了的用官方的，官方没翻（值还是英文 / 空）用我们外挂的，
    /// 两边都有时默认信官方，但会逐条列出差异让你复核。
    ///
    /// 每次都从 pristine 副本重新生成，所以反复改、随时还原都不会互相污染。
    /// </summary>
    internal static class MenyooZh
    {
        public const string PrefMenu = "menyoo_zh_menu";
        public const string PrefMessage = "menyoo_zh_msg";
        public const string PrefHint = "menyoo_zh_hint";
        public const string PrefLang = "menyoo_zh_lang";

        // ---------------------------------------------------------------- 开关

        public static bool MenuOn(LauncherPrefs p) { return p == null || p.GetBool(PrefMenu, true); }
        public static bool MessageOn(LauncherPrefs p) { return p == null || p.GetBool(PrefMessage, true); }
        public static bool HintOn(LauncherPrefs p) { return p == null || p.GetBool(PrefHint, true); }
        public static bool LangOn(LauncherPrefs p) { return p == null || p.GetBool(PrefLang, true); }

        public static void SetMenu(LauncherPrefs p, bool on) { if (p != null) p.SetBool(PrefMenu, on); }
        public static void SetMessage(LauncherPrefs p, bool on) { if (p != null) p.SetBool(PrefMessage, on); }
        public static void SetHint(LauncherPrefs p, bool on) { if (p != null) p.SetBool(PrefHint, on); }
        public static void SetLang(LauncherPrefs p, bool on) { if (p != null) p.SetBool(PrefLang, on); }

        /// <summary>当前开了哪几类二进制汉化。</summary>
        public static MenyooHints.Zh Mask(LauncherPrefs p)
        {
            MenyooHints.Zh m = MenyooHints.Zh.None;
            if (MenuOn(p)) m |= MenyooHints.Zh.Menu;
            if (MessageOn(p)) m |= MenyooHints.Zh.Message;
            if (HintOn(p)) m |= MenyooHints.Zh.Hint;
            return m;
        }

        // ---------------------------------------------------------------- 路径

        public static string LangDir(AppPaths paths)
        {
            return Path.Combine(paths.MenyooStuff, "languages");
        }

        // ---------------------------------------------------------------- 分析

        public sealed class Report
        {
            public bool DllFound;
            public bool PristineFound;
            public bool NativePad;
            public long DllSize;
            public string DllSha = string.Empty;

            public int MenuHit, MenuTotal, MenuLeft;
            public int MsgHit, MsgTotal, MsgLeft;
            public int HintHit, HintTotal, HintLeft;

            public List<string> Missing = new List<string>();

            public bool LangFound;
            public int LangOfficial;
            public int LangOurs;
            public int LangUseOfficial;   // 官方翻了，用官方
            public int LangUseOurs;       // 官方没翻，用我们的
            public int LangAdded;         // 官方包里根本没有，我们补的
            public int LangConflict;      // 两边都有且不一样，需要你复核
            public List<string> Conflicts = new List<string>();

            public string ToText()
            {
                var t = new StringBuilder();
                t.AppendLine("dxgi.dll：" + (DllFound ? DllSize + " 字节，SHA " + Short(DllSha) : "（没找到）"));
                t.AppendLine("原始副本：" + (PristineFound ? "有" : "没有（第一次打补丁时会自动建立）"));
                t.AppendLine("手柄改键：" + (NativePad ? "这个版本原生支持（不需要外挂补丁）" : "这个版本要靠外挂补丁"));
                t.AppendLine();
                t.AppendLine("【菜单】命中 " + MenuHit + " / " + MenuTotal + "，还剩英文 " + MenuLeft + " 处");
                t.AppendLine("【消息】命中 " + MsgHit + " / " + MsgTotal + "，还剩英文 " + MsgLeft + " 处");
                t.AppendLine("【提示】命中 " + HintHit + " / " + HintTotal + "，还剩英文 " + HintLeft + " 处");
                if (Missing.Count > 0)
                {
                    t.AppendLine();
                    t.AppendLine("上游改过、已经找不到原文的条目（" + Missing.Count + " 条）：");
                    int shown = 0;
                    foreach (string m in Missing)
                    {
                        if (shown++ >= 40) { t.AppendLine("  … 还有 " + (Missing.Count - 40) + " 条"); break; }
                        t.AppendLine("  · " + m);
                    }
                }
                t.AppendLine();
                if (!LangFound) t.AppendLine("语言包：没找到 zh-CN.json");
                else
                {
                    t.AppendLine("【语言包】官方 " + LangOfficial + " 条，我们外挂 " + LangOurs + " 条");
                    t.AppendLine("  · 用官方译文：" + LangUseOfficial + " 条");
                    t.AppendLine("  · 官方没翻、用我们的：" + LangUseOurs + " 条");
                    t.AppendLine("  · 官方包里没有、我们补的：" + LangAdded + " 条");
                    t.AppendLine("  · 两边不一样、可以复核：" + LangConflict + " 条");
                    if (Conflicts.Count > 0)
                    {
                        t.AppendLine();
                        t.AppendLine("译文不一致（左边官方，右边我们）：");
                        int shown = 0;
                        foreach (string c in Conflicts)
                        {
                            if (shown++ >= 30) { t.AppendLine("  … 还有 " + (Conflicts.Count - 30) + " 条"); break; }
                            t.AppendLine("  · " + c);
                        }
                    }
                }
                return t.ToString().TrimEnd();
            }

            private static string Short(string sha)
            {
                return string.IsNullOrEmpty(sha) || sha.Length < 16 ? sha : sha.Substring(0, 16) + "…";
            }
        }

        /// <summary>离线分析当前安装：三类各自命中多少、语言包择优结果如何。</summary>
        public static Report Analyze(AppPaths paths)
        {
            var r = new Report();
            string dll = MenyooPad.DllPath(paths);
            r.PristineFound = File.Exists(MenyooPad.PristineFilePath(paths));
            r.NativePad = MenyooPadNative.Supported(paths);

            if (!string.IsNullOrEmpty(dll) && File.Exists(dll))
            {
                r.DllFound = true;
                byte[] data = File.ReadAllBytes(dll);
                r.DllSize = data.LongLength;
                r.DllSha = MenyooPadAnalyzer.Sha256(data);

                List<string> miss;
                r.MenuHit = MenyooHints.Coverage(data, out miss, MenyooHints.Zh.Menu);
                r.MenuTotal = MenyooHints.CountOf(MenyooHints.Zh.Menu);
                r.MenuLeft = MenyooHints.CountEnglish(data, MenyooHints.Zh.Menu);
                r.Missing.AddRange(miss);

                r.MsgHit = MenyooHints.Coverage(data, out miss, MenyooHints.Zh.Message);
                r.MsgTotal = MenyooHints.CountOf(MenyooHints.Zh.Message);
                r.MsgLeft = MenyooHints.CountEnglish(data, MenyooHints.Zh.Message);
                r.Missing.AddRange(miss);

                r.HintHit = MenyooHints.Coverage(data, out miss, MenyooHints.Zh.Hint);
                r.HintTotal = MenyooHints.CountOf(MenyooHints.Zh.Hint);
                r.HintLeft = MenyooHints.CountEnglish(data, MenyooHints.Zh.Hint);
                r.Missing.AddRange(miss);
            }

            AnalyzeLang(paths, r);
            return r;
        }

        private static void AnalyzeLang(AppPaths paths, Report r)
        {
            string dir = LangDir(paths);
            string official = Path.Combine(dir, MenyooLangExt.OfficialName);
            string target = Path.Combine(dir, MenyooLangExt.TargetName);
            string source = File.Exists(official) ? official : target;
            if (!File.Exists(source)) return;

            r.LangFound = true;
            Dictionary<string, string> pack = ReadStrings(source);
            r.LangOfficial = pack.Count;
            r.LangOurs = MenyooLangExt.Count;

            foreach (string[] row in MenyooLangExt.Table)
            {
                if (row == null || row.Length < 2) continue;
                string en = row[0], zh = row[1];
                if (string.IsNullOrEmpty(en) || string.IsNullOrEmpty(zh) || en == zh) continue;

                string officialValue;
                if (!pack.TryGetValue(en, out officialValue))
                {
                    r.LangAdded++;
                    continue;
                }
                if (IsTranslated(en, officialValue))
                {
                    r.LangUseOfficial++;
                    if (!string.Equals(officialValue, zh, StringComparison.Ordinal))
                    {
                        r.LangConflict++;
                        r.Conflicts.Add(en + "\r\n      官方：" + officialValue + "\r\n      我们：" + zh);
                    }
                }
                else
                {
                    r.LangUseOurs++;
                }
            }
        }

        /// <summary>官方这一条算不算「真的翻了」。</summary>
        public static bool IsTranslated(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            if (string.Equals(value, key, StringComparison.Ordinal)) return false;
            // 译文里一个汉字都没有 → 基本等于没翻
            foreach (char c in value)
                if (c >= 0x4E00 && c <= 0x9FFF) return true;
            return false;
        }

        // ---------------------------------------------------------------- 应用

        public sealed class Result
        {
            public bool Ok;
            public string Message = string.Empty;
            public string Detail = string.Empty;
        }

        /// <summary>
        /// 按当前开关重新生成 dxgi.dll（从 pristine）和 zh-CN.json（从官方包 + 择优）。
        /// 手柄补丁在这个版本原生支持时完全不打。
        /// </summary>
        public static Result Apply(AppPaths paths, LauncherPrefs prefs, Action<string> log)
        {
            var r = new Result();
            try
            {
                string dll = MenyooPad.DllPath(paths);
                if (string.IsNullOrEmpty(dll) || !File.Exists(dll))
                {
                    r.Message = "没找到 dxgi.dll";
                    return r;
                }

                // pristine：没有就现在建一份
                string pristine = MenyooPad.PristineFilePath(paths);
                if (!File.Exists(pristine))
                {
                    Fs.EnsureParent(pristine);
                    File.Copy(dll, pristine, false);
                    if (log != null) log("已建立原始副本：" + pristine);
                }

                byte[] data = File.ReadAllBytes(pristine);
                MenyooHints.Zh mask = Mask(prefs);
                int sites = MenyooHints.Patch(data, log, mask);

                File.WriteAllBytes(dll, data);

                // 语言包
                int langAdded = 0, langOverride = 0;
                if (LangOn(prefs))
                {
                    RebuildLang(paths, log, OursKeys(prefs), out langAdded, out langOverride);
                }
                else
                {
                    MenyooLangExt.Revert(LangDir(paths), log);
                SyncLive(paths);
                }

                r.Ok = true;
                r.Message = "已重新生成：" + MenyooHints.Describe(mask) +
                            (LangOn(prefs) ? " + 语言包" : "（语言包已关）");
                r.Detail = "游戏内汉化 " + sites + " 处；语言包补 " + langAdded + " 条、改写 " + langOverride + " 条。";
                return r;
            }
            catch (Exception ex)
            {
                r.Message = "重新生成失败";
                r.Detail = ex.Message;
                return r;
            }
        }

        /// <summary>全部还原成上游原版（dll 和语言包）。</summary>
        public static Result Revert(AppPaths paths, Action<string> log)
        {
            var r = new Result();
            try
            {
                string dll = MenyooPad.DllPath(paths);
                string pristine = MenyooPad.PristineFilePath(paths);
                if (File.Exists(pristine) && !string.IsNullOrEmpty(dll))
                {
                    File.Copy(pristine, dll, true);
                    if (log != null) log("dxgi.dll 已还原成原始副本");
                }
                MenyooLangExt.Revert(LangDir(paths), log);
                SyncLive(paths);
                r.Ok = true;
                r.Message = "已全部还原成上游原版";
                return r;
            }
            catch (Exception ex)
            {
                r.Message = "还原失败";
                r.Detail = ex.Message;
                return r;
            }
        }

        // ---------------------------------------------------------------- 逐条选用（译文冲突）

        public const string PrefOurs = "menyoo_zh_use_ours";

        /// <summary>用户逐条选了「用我们的」的那些英文键。</summary>
        public static HashSet<string> OursKeys(LauncherPrefs p)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (p == null) return set;
            string raw = p.Get(PrefOurs);
            if (string.IsNullOrEmpty(raw)) return set;
            foreach (string k in raw.Split('\n'))
            {
                string t = k.Trim();
                if (t.Length > 0) set.Add(t);
            }
            return set;
        }

        public static void SaveOursKeys(LauncherPrefs p, HashSet<string> keys)
        {
            if (p == null) return;
            var list = new List<string>(keys ?? new HashSet<string>());
            list.Sort(StringComparer.Ordinal);
            p.Set(PrefOurs, string.Join("\n", list.ToArray()));
        }

        public static void SetOursKey(LauncherPrefs p, string key, bool useOurs)
        {
            HashSet<string> set = OursKeys(p);
            if (useOurs) set.Add(key); else set.Remove(key);
            SaveOursKeys(p, set);
        }

        public sealed class Conflict
        {
            public string Key = string.Empty;      // 英文原文
            public string Official = string.Empty; // 官方译文
            public string Ours = string.Empty;     // 我们的译文
        }

        /// <summary>列出「官方翻了、但和我们的不一样」的条目，供逐条选用。</summary>
        public static List<Conflict> ListConflicts(AppPaths paths)
        {
            var list = new List<Conflict>();
            string dir = LangDir(paths);
            string official = Path.Combine(dir, MenyooLangExt.OfficialName);
            if (!File.Exists(official)) return list;

            string json;
            try { json = File.ReadAllText(official, Encoding.UTF8); }
            catch (Exception) { return list; }

            foreach (string[] row in MenyooLangExt.Table)
            {
                if (row == null || row.Length < 2) continue;
                string en = row[0], zh = row[1];
                if (string.IsNullOrEmpty(en) || string.IsNullOrEmpty(zh) || en == zh) continue;

                string needle = "\"" + Escape(en) + "\"";
                int at = json.IndexOf(needle, StringComparison.Ordinal);
                if (at < 0) continue;
                int colon = at + needle.Length;
                while (colon < json.Length && char.IsWhiteSpace(json[colon])) colon++;
                if (colon >= json.Length || json[colon] != ':') continue;
                colon++;
                while (colon < json.Length && char.IsWhiteSpace(json[colon])) colon++;
                if (colon >= json.Length || json[colon] != '"') continue;

                string value;
                int after;
                if (!ReadJsonString(json, colon, out value, out after)) continue;
                if (!IsTranslated(en, value)) continue;   // 官方没翻的会自动用我们的，不算冲突
                if (string.Equals(value, zh, StringComparison.Ordinal)) continue;

                list.Add(new Conflict { Key = en, Official = value, Ours = zh });
            }
            return list;
        }

        // ---------------------------------------------------------------- 语言包重建

        /// <summary>
        /// 从官方包重建 zh-CN.json —— 非破坏性：
        ///   · 官方翻了 → 原样保留，一个字节都不动
        ///   · 官方没翻（空 / 还是英文）→ 原位把值换成我们的
        ///   · 官方包里没有 → 追加到结尾
        /// 不整体重写 JSON，所以官方包里的任何条目都不会因为解析问题被弄丢。
        /// </summary>
        public static void RebuildLang(AppPaths paths, Action<string> log, out int added, out int overridden)
        {
            RebuildLang(paths, log, null, out added, out overridden);
        }

        /// <summary>forceOurs：这些英文键即使官方翻了也强制用我们的译文（用户逐条选的）。</summary>
        public static void RebuildLang(AppPaths paths, Action<string> log, HashSet<string> forceOurs,
                                       out int added, out int overridden)
        {
            added = 0;
            overridden = 0;
            string dir = LangDir(paths);
            if (!Directory.Exists(dir)) return;

            string target = Path.Combine(dir, MenyooLangExt.TargetName);
            string official = Path.Combine(dir, MenyooLangExt.OfficialName);

            if (!File.Exists(official))
            {
                if (!File.Exists(target)) return;
                File.Copy(target, official, false);
            }

            string json = File.ReadAllText(official, Encoding.UTF8);

            // ---- 第一遍：原位改写「官方没翻」的条目
            var sb = new StringBuilder(json);
            foreach (string[] row in MenyooLangExt.Table)
            {
                if (row == null || row.Length < 2) continue;
                string en = row[0], zh = row[1];
                if (string.IsNullOrEmpty(en) || string.IsNullOrEmpty(zh) || en == zh) continue;

                string needle = "\"" + Escape(en) + "\"";
                int at = sb.ToString().IndexOf(needle, StringComparison.Ordinal);
                if (at < 0) continue;

                int colon = at + needle.Length;
                while (colon < sb.Length && char.IsWhiteSpace(sb[colon])) colon++;
                if (colon >= sb.Length || sb[colon] != ':') continue;
                colon++;
                while (colon < sb.Length && char.IsWhiteSpace(sb[colon])) colon++;
                if (colon >= sb.Length || sb[colon] != '"') continue;

                string value;
                int after;
                if (!ReadJsonString(sb.ToString(), colon, out value, out after)) continue;
                bool force = forceOurs != null && forceOurs.Contains(en);
                if (!force && IsTranslated(en, value)) continue;   // 官方翻了，不动

                sb.Remove(colon, after - colon);
                sb.Insert(colon, "\"" + Escape(zh) + "\"");
                overridden++;
            }

            // ---- 第二遍：追加官方包里没有的条目
            string current = sb.ToString();
            int keyIdx = current.IndexOf("\"strings\"", StringComparison.Ordinal);
            int open = keyIdx < 0 ? -1 : current.IndexOf('{', keyIdx);
            int close = open < 0 ? -1 : FindClose(current, open);
            if (close < 0)
            {
                File.WriteAllText(target, current, new UTF8Encoding(false));
                return;
            }

            var add = new StringBuilder();
            int n = 0;
            foreach (string[] row in MenyooLangExt.Table)
            {
                if (row == null || row.Length < 2) continue;
                string en = row[0], zh = row[1];
                if (string.IsNullOrEmpty(en) || string.IsNullOrEmpty(zh) || en == zh) continue;
                string needle = "\"" + Escape(en) + "\"";
                if (current.IndexOf(needle, StringComparison.Ordinal) >= 0) continue;
                if (n > 0) add.Append(',');
                add.Append("\n    ").Append(needle).Append(": \"").Append(Escape(zh)).Append('"');
                n++;
            }
            added = n;

            if (n > 0)
            {
                int tail = close - 1;
                while (tail > open && char.IsWhiteSpace(current[tail])) tail--;
                bool needComma = current[tail] != '{' && current[tail] != ',';
                current = current.Substring(0, close)
                        + (needComma ? "," : "")
                        + add
                        + "\n  "
                        + current.Substring(close);
            }

            Fs.EnsureParent(target);
            File.WriteAllText(target, current, new UTF8Encoding(false));

            // 启动器的语言包目录是 payload 副本（Menyoo\bin），游戏实际读的是 Larp\bin。
            // 两边都写，免得改了没生效。
            string liveDir = LiveLangDir(paths);
            if (!string.IsNullOrEmpty(liveDir) &&
                !string.Equals(Path.GetFullPath(liveDir), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase) &&
                Directory.Exists(liveDir))
            {
                File.WriteAllText(Path.Combine(liveDir, MenyooLangExt.TargetName), current, new UTF8Encoding(false));
                if (log != null) log("已同步到游戏实际读取的目录：" + liveDir);
            }

            if (log != null)
                log("语言包已重建：改写 " + overridden + " 条，追加 " + added + " 条（官方条目原样保留）");
        }

        /// <summary>游戏实际读取的语言包目录（Larp\bin\menyooStuff\languages）。</summary>
        public static string LiveLangDir(AppPaths paths)
        {
            try
            {
                if (paths == null || string.IsNullOrEmpty(paths.BinDir)) return null;
                return Path.Combine(paths.BinDir, "menyooStuff", "languages");
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>把 payload 目录里的 zh-CN.json 同步到游戏实际读取的目录。</summary>
        private static void SyncLive(AppPaths paths)
        {
            try
            {
                string live = LiveLangDir(paths);
                if (string.IsNullOrEmpty(live) || !Directory.Exists(live)) return;
                string src = Path.Combine(LangDir(paths), MenyooLangExt.TargetName);
                if (!File.Exists(src)) return;
                File.Copy(src, Path.Combine(live, MenyooLangExt.TargetName), true);
            }
            catch (Exception)
            {
                // 同步失败不影响主流程
            }
        }

        /// <summary>找 open 这个 { 对应的 }。</summary>
        private static int FindClose(string json, int open)
        {
            int depth = 0;
            bool inStr = false, esc = false;
            for (int i = open; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (esc) { esc = false; continue; }
                    if (c == '\\') { esc = true; continue; }
                    if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; continue; }
                if (c == '{') depth++;
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0) return i;
                }
            }
            return -1;
        }

        // ---------------------------------------------------------------- 极简 JSON

        /// <summary>读 "strings" 里的全部 键:值。解析失败返回空表。</summary>
        public static Dictionary<string, string> ReadStrings(string path)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                int keyIdx = json.IndexOf("\"strings\"", StringComparison.Ordinal);
                if (keyIdx < 0) return map;
                int open = json.IndexOf('{', keyIdx);
                if (open < 0) return map;

                int i = open + 1;
                while (i < json.Length)
                {
                    // 找下一个键
                    int ks = json.IndexOf('"', i);
                    if (ks < 0) break;
                    string key;
                    int after;
                    if (!ReadJsonString(json, ks, out key, out after)) break;
                    i = after;

                    int colon = json.IndexOf(':', i);
                    if (colon < 0) break;
                    i = colon + 1;
                    while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                    if (i >= json.Length) break;
                    if (json[i] == '}') break;
                    if (json[i] != '"') { i++; continue; }

                    string value;
                    if (!ReadJsonString(json, i, out value, out after)) break;
                    i = after;
                    map[key] = value;
                }
            }
            catch (Exception)
            {
                // 解析不了就当空表，调用方会看到「官方 0 条」
            }
            return map;
        }

        private static bool ReadJsonString(string json, int startQuote, out string value, out int next)
        {
            value = null;
            next = startQuote + 1;
            var sb = new StringBuilder();
            while (next < json.Length)
            {
                char c = json[next];
                if (c == '\\' && next + 1 < json.Length)
                {
                    char e = json[next + 1];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'u':
                            if (next + 5 < json.Length)
                            {
                                int code;
                                if (int.TryParse(json.Substring(next + 2, 4), NumberStyles.HexNumber,
                                    CultureInfo.InvariantCulture, out code))
                                    sb.Append((char)code);
                                next += 4;
                            }
                            break;
                        default: sb.Append(e); break;
                    }
                    next += 2;
                    continue;
                }
                if (c == '"') { next++; value = sb.ToString(); return true; }
                sb.Append(c);
                next++;
            }
            return false;
        }

        private static void WriteStrings(string path, Dictionary<string, string> map)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"strings\": {\n");
            bool first = true;
            foreach (KeyValuePair<string, string> kv in map)
            {
                if (!first) sb.Append(",\n");
                first = false;
                sb.Append("    \"").Append(Escape(kv.Key)).Append("\": \"").Append(Escape(kv.Value)).Append('"');
            }
            sb.Append("\n  }\n}\n");
            Fs.EnsureParent(path);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
