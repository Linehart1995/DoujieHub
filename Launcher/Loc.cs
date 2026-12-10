using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace DoujieHub
{
    /// <summary>
    /// 界面语言层。默认跟着系统语言走（系统是中文就中文，不是中文就英文），也可以在「关于」页手动切换。
    ///
    /// 做法是「显示时翻译」而不是改源码：控件树上的 Text、卡片标题、下拉 / 分段选项、对话框和状态栏
    /// 都过一遍词典；词典里查不到的字符串原样显示。好处是补词完全不影响功能，
    /// 漏翻的句子最坏也只是还显示中文，不会把界面的任何逻辑搞坏。
    ///
    /// 词典是内嵌资源 Loc.en（源文件 Resources\LocEn.txt；文件名里不能带 .en.，否则 MSBuild 会把它
    /// 当成区域资源编进卫星程序集，主程序里就查不到了），一行一条「中文 =&gt; 英文」：
    ///   - 以 // 开头的是注释（不能用 #，词典里有关键字以 # 开头的条目）；
    ///   - 键里带 * 的是通配模板（* 依次对应值里的 *），用来翻带路径、版本号这类动态内容的话；
    ///   - 键和值里的 \n 表示换行；
    ///   - 整句查不到时，会按「长的优先」把句子里能认出来的片段换掉（长句子多是片段拼出来的）。
    /// </summary>
    internal static class Loc
    {
        /// <summary>写进 launcher-prefs.ini 的键名。</summary>
        public const string PrefKey = "language";

        private static readonly Dictionary<string, string> _map =
            new Dictionary<string, string>(StringComparer.Ordinal);

        private static readonly List<KeyValuePair<Regex, string>> _patterns =
            new List<KeyValuePair<Regex, string>>();

        /// <summary>能当片段用的键（长度 ≥ 3），按长度从长到短排。</summary>
        private static readonly List<string> _fragKeys = new List<string>();

        /// <summary>翻过的句子缓存下来：界面每秒会走一遍控件树，不能每次都重算。</summary>
        private static readonly Dictionary<string, string> _memo =
            new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// 已经翻出来的结果。界面每秒会重新走一遍控件树，控件上已经是译文了，
        /// 不能再当原文翻第二遍（否则「片段 + 动态内容」拼出来的句子会被翻得半中半英）。
        /// </summary>
        private static readonly HashSet<string> _results =
            new HashSet<string>(StringComparer.Ordinal);

        private static bool _loaded;

        /// <summary>当前是不是英文界面。</summary>
        public static bool English { get; private set; }

        /// <summary>auto / zh / en。</summary>
        public static string Mode { get; private set; } = "auto";

        /// <summary>按系统界面语言判断该不该用英文。</summary>
        public static bool SystemIsChinese
        {
            get
            {
                try
                {
                    string name = CultureInfo.CurrentUICulture.Name;
                    return name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                }
                catch (Exception)
                {
                    return true;   // 读不到就按中文，别把中文用户吓一跳
                }
            }
        }

        /// <summary>auto / zh / en 之外的值一律当 auto。</summary>
        public static string Normalize(string mode)
        {
            if (string.IsNullOrWhiteSpace(mode)) return "auto";
            string m = mode.Trim().ToLowerInvariant();
            if (m == "zh" || m == "zh-cn" || m == "cn") return "zh";
            if (m == "en" || m == "en-us" || m == "english") return "en";
            return "auto";
        }

        /// <summary>启动时和手动切换时都走这里。</summary>
        public static void Init(string mode)
        {
            Mode = Normalize(mode);
            English = Mode == "en" || (Mode == "auto" && !SystemIsChinese);
            Load();
        }

        private static void Load()
        {
            if (_loaded) return;
            _loaded = true;

            try
            {
                using (Stream stream = typeof(Loc).Assembly.GetManifestResourceStream("Loc.en"))
                {
                    if (stream == null) return;
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            // 注释行以 // 开头（不能用 #：词典里有关键字以 # 开头的条目）
                            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
                            // 分隔符：优先「 => 」，兼容 TAB（方便用表格软件编辑）
                            int tab = line.IndexOf(" => ", StringComparison.Ordinal);
                            if (tab < 0) tab = line.IndexOf('\t');
                            if (tab <= 0) continue;
                            string key = Unescape(line.Substring(0, tab));
                            string value = Unescape(line.Substring(tab + (line[tab] == '\t' ? 1 : 4)));
                            if (key.Length == 0 || value.Length == 0) continue;

                            if (key.IndexOf('*') >= 0)
                            {
                                var regex = new Regex("^" + Regex.Escape(key).Replace("\\*", "(.+?)") + "$",
                                    RegexOptions.CultureInvariant);
                                _patterns.Add(new KeyValuePair<Regex, string>(regex, value));
                            }
                            else
                            {
                                _map[key] = value;
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
                // 词典坏了就退回纯中文界面，绝不能让启动器起不来
                _map.Clear();
                _patterns.Clear();
            }

            // 模板里越具体的排前面，否则「已安装 *」会把「已安装到 *」抢走
            _patterns.Sort((a, b) => b.Key.ToString().Length.CompareTo(a.Key.ToString().Length));

            // 片段键：太短的（开、关、是、否）不当片段用，否则会塞进别的词中间
            _fragKeys.Clear();
            foreach (string key in _map.Keys)
            {
                if (key.Length >= 3) _fragKeys.Add(key);
            }
            _fragKeys.Sort((a, b) => b.Length.CompareTo(a.Length));
        }

        private static string Unescape(string text)
        {
            if (text.IndexOf('\\') < 0) return text;
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\\' && i + 1 < text.Length)
                {
                    char next = text[i + 1];
                    if (next == 'n') { sb.Append('\n'); i++; continue; }
                    if (next == 'r') { sb.Append('\r'); i++; continue; }
                    if (next == 't') { sb.Append('\t'); i++; continue; }
                    if (next == '\\') { sb.Append('\\'); i++; continue; }
                    if (next == '"') { sb.Append('"'); i++; continue; }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>翻一句话。整句查不到时，会把句子里能认出来的中文片段逐个换掉。</summary>
        public static string T(string text)
        {
            if (!English || string.IsNullOrEmpty(text)) return text;
            if (!ContainsChinese(text)) return text;   // 已经是英文 / 纯路径数字，直接放行
            if (_results.Contains(text)) return text;  // 这已经是译文了，别再翻第二遍

            string cached;
            if (_memo.TryGetValue(text, out cached)) return cached;

            string result = Tidy(Translate(text));
            if (_memo.Count > 4000) { _memo.Clear(); _results.Clear(); }   // 动态文字太多就清一次
            _memo[text] = result;
            if (!string.Equals(result, text, StringComparison.Ordinal)) _results.Add(result);
            Dump(text, result);
            return result;
        }

        // ---- 排查用：设了 LARP_LOC_DUMP=<文件> 时，把「翻完还带中文」的句子记下来，方便补词典 ----
        private static string _dumpFile;
        private static readonly HashSet<string> _dumped = new HashSet<string>(StringComparer.Ordinal);

        private static void Dump(string original, string result)
        {
            try
            {
                if (_dumpFile == null)
                {
                    _dumpFile = Environment.GetEnvironmentVariable("LARP_LOC_DUMP") ?? string.Empty;
                    if (_dumpFile.Length == 0) { _dumpFile = "\0"; return; }
                }
                if (_dumpFile == "\0") return;
                if (!ContainsChinese(result)) return;
                if (!_dumped.Add(original)) return;
                File.AppendAllText(_dumpFile,
                    original.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n") +
                    " => " + result.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n") + "\n");
            }
            catch (Exception) { }
        }

        private static string Translate(string text)
        {
            string value;
            if (_map.TryGetValue(text, out value)) return value;

            foreach (KeyValuePair<Regex, string> pattern in _patterns)
            {
                Match m = pattern.Key.Match(text);
                if (m.Success) return Expand(m, pattern.Value);
            }

            return TranslateFragments(text);
        }

        /// <summary>
        /// 整句查不到时的兜底。界面里很多长句子是「固定片段 + 动态内容」拼出来的，词典里只有片段，
        /// 这里按「长的优先」把能认出来的片段换掉，并且要求片段前后都不是汉字，
        /// 否则像「开」这种短词会被塞进「打开目录」中间变成「打 On 目录」。
        /// </summary>
        private static string TranslateFragments(string text)
        {
            if (_fragKeys.Count == 0) return text;

            string work = text;
            // 上一轮没换的片段（多半是路径里的文件夹名）记下来，别让更短的片段再把它拆开
            bool[] prot = new bool[work.Length];

            foreach (string key in _fragKeys)
            {
                int idx = work.IndexOf(key, StringComparison.Ordinal);
                if (idx < 0) continue;

                var sb = new StringBuilder(work.Length);
                var np = new List<bool>(work.Length + 16);
                int pos = 0;
                while (idx >= 0)
                {
                    int end = idx + key.Length;
                    bool ok = IsBoundary(work, idx - 1, key[0]) &&
                              IsBoundary(work, end, key[key.Length - 1]) &&
                              !InPath(work, idx, end) &&
                              !Overlaps(prot, idx, end);

                    sb.Append(work, pos, idx - pos);
                    for (int i = pos; i < idx; i++) np.Add(prot[i]);

                    string piece = ok ? _map[key] : key;
                    sb.Append(piece);
                    for (int i = 0; i < piece.Length; i++) np.Add(!ok);

                    pos = end;
                    idx = end < work.Length ? work.IndexOf(key, end, StringComparison.Ordinal) : -1;
                }
                sb.Append(work, pos, work.Length - pos);
                for (int i = pos; i < work.Length; i++) np.Add(prot[i]);

                work = sb.ToString();
                prot = np.ToArray();
            }
            return work;
        }

        private static bool Overlaps(bool[] prot, int start, int end)
        {
            for (int i = start; i < end && i < prot.Length; i++)
            {
                if (prot[i]) return true;
            }
            return false;
        }

        /// <summary>
        /// 片段是不是落在路径里（前面紧挨着 \ 或 :\，或者后面紧跟着 \）。
        /// 安装目录就叫「豆姐SuperGTA启动器」，翻成 DoujieHub 就成了一个不存在的路径。
        /// </summary>
        private static bool InPath(string s, int start, int end)
        {
            if (start > 0)
            {
                char p = s[start - 1];
                if (p == '\\') return true;
                if (p == ':' && start > 1 && s[start - 2] == '\\') return true;
            }
            if (end < s.Length && s[end] == '\\') return true;
            return false;
        }

        /// <summary>
        /// 片段边界：要看片段自己首 / 尾那个字符是什么。
        ///   - 汉字：相邻那一位不能是汉字，否则「开」会塞进「打开目录」中间变成「打 On 目录」；
        ///   - 英文字母数字：相邻那一位不能也是英文字母数字，否则 "mods" 会把 modsFolder 拆开；
        ///   - 标点、空格、换行：不要求边界。界面里大量句子是「片段 + 动态内容」拼出来的，
        ///     片段以「。\r\n」结尾时后面紧跟着汉字也照样该换。
        /// </summary>
        private static bool IsBoundary(string s, int index, char edgeChar)
        {
            if (index < 0 || index >= s.Length) return true;
            char c = s[index];
            if (edgeChar >= '\u4e00' && edgeChar <= '\u9fff') return !(c >= '\u4e00' && c <= '\u9fff');
            if (edgeChar < 128 && char.IsLetterOrDigit(edgeChar)) return !(c < 128 && char.IsLetterOrDigit(c));
            return true;
        }

        private static string Expand(Match m, string value)
        {
            string[] parts = value.Split('*');
            var sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                sb.Append(parts[i]);
                if (i + 1 < m.Groups.Count) sb.Append(TranslateGroup(m.Groups[i + 1].Value, 0));
            }
            return sb.ToString();
        }

        /// <summary>
        /// 模板里 * 抓到的动态内容也要翻（比如「已安装 *」里的渠道名「AMD 测试版」）。
        /// 路径、版本号这类内容一律不碰：带反斜杠 / 冒号的、或者太长的，直接原样返回。
        /// </summary>
        private static string TranslateGroup(string group, int depth)
        {
            if (depth > 2 || string.IsNullOrEmpty(group)) return group;
            if (group.Length > 48) return group;
            if (group.IndexOf('\\') >= 0 || group.IndexOf(':') >= 0) return group;
            if (!ContainsChinese(group)) return group;

            string value;
            if (_map.TryGetValue(group, out value)) return value;
            foreach (KeyValuePair<Regex, string> pattern in _patterns)
            {
                Match m = pattern.Key.Match(group);
                if (m.Success) return Expand(m, pattern.Value);
            }
            return TranslateFragments(group);
        }

        /// <summary>
        /// 英文界面下把残留的中文标点换成英文标点，并在标点后面补上英文该有的空格
        /// （「写进 D:\…\options.ini。」→「Written into D:\…\options.ini.」）。
        /// 只动中文标点，英文原文里的 . , : 一律不碰，免得把 story000.rpf 拆成 story000. rpf。
        /// </summary>
        private static string Tidy(string text)
        {
            if (text.Length == 0) return text;

            var sb = new StringBuilder(text.Length + 8);
            bool afterPunct = false;   // 上一个字符是刚换过来的中文标点
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                char mapped;
                bool isPunct = true;
                switch (c)
                {
                    case '。': mapped = '.'; break;
                    case '，': mapped = ','; break;
                    case '、': mapped = ','; break;
                    case '：': mapped = ':'; break;
                    case '；': mapped = ';'; break;
                    case '！': mapped = '!'; break;
                    case '？': mapped = '?'; break;
                    case '（': mapped = '('; break;
                    case '）': mapped = ')'; break;
                    case '「': case '《': mapped = '"'; break;
                    case '」': case '》': mapped = '"'; break;
                    case '　': mapped = ' '; break;
                    default: mapped = c; isPunct = false; break;
                }

                if (isPunct)
                {
                    // 左括号前面是英文字母数字时补空格（汉字前面不补，免得动到没翻的中文句子）
                    if (mapped == '(' && sb.Length > 0)
                    {
                        char prev = sb[sb.Length - 1];
                        if ((prev < 128 && char.IsLetterOrDigit(prev)) || prev == ')' || prev == '"') sb.Append(' ');
                    }
                    sb.Append(mapped);
                    afterPunct = true;
                    continue;
                }

                if (afterPunct)
                {
                    // 标点后面紧跟英文字母数字或引号时补一个空格
                    if ((c < 128 && char.IsLetterOrDigit(c)) || c == '"' || c == '(')
                    {
                        if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
                    }
                    afterPunct = false;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool ContainsChinese(string text)
        {
            foreach (char c in text)
            {
                if (c >= '\u4e00' && c <= '\u9fff') return true;
            }
            return false;
        }

        /// <summary>把一棵控件树上的可见文字翻一遍。输入框、只读日志框一律不碰。</summary>
        public static void Apply(Control root)
        {
            if (!English || root == null || root.IsDisposed) return;
            try
            {
                // 根控件自己也要翻（传进来的是窗口时，就是窗口标题）
                if (!(root is SlateField || root is TextBoxBase || root is NumericUpDown ||
                      root is DateTimePicker || root is ComboBox))
                {
                    string self = root.Text;
                    if (!string.IsNullOrEmpty(self))
                    {
                        string en = T(self);
                        if (!string.Equals(en, self, StringComparison.Ordinal)) root.Text = en;
                    }
                }
                Walk(root);
            }
            catch (Exception) { /* 翻译失败不能影响界面 */ }
        }

        private static void Walk(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (child.IsDisposed) continue;

                // 输入框里的内容是用户自己的数据（日志、路径、搜索词），绝不能翻
                if (child is SlateField || child is TextBoxBase || child is NumericUpDown ||
                    child is DateTimePicker || child is ComboBox)
                {
                    continue;
                }

                string text = child.Text;
                if (!string.IsNullOrEmpty(text))
                {
                    string en = T(text);
                    if (!string.Equals(en, text, StringComparison.Ordinal)) child.Text = en;

                    // 运行中才改文字的按钮（状态切换之类）：翻译后按新文字把宽度撑开，只撑不缩
                    SlateButton button = child as SlateButton;
                    if (button != null) GrowButton(button);
                }

                if (child.HasChildren) Walk(child);
            }
        }

        /// <summary>按钮文字变长后把宽度撑开（只撑不缩），不让英文被截断。</summary>
        private static void GrowButton(SlateButton button)
        {
            try
            {
                int icon = string.IsNullOrEmpty(button.IconName) ? 0 : Theme.Px(button.IconSize) + Theme.Px(7);
                Size need = TextRenderer.MeasureText(button.Text ?? string.Empty, button.Font,
                    new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                int want = need.Width + icon + Theme.Px(16);
                if (want <= button.Width) return;

                // 最多撑到父容器右边沿，别压到旁边的控件
                int room = button.Parent != null
                    ? button.Parent.ClientSize.Width - button.Left - Theme.Px(8)
                    : want;
                if (room > button.Width) button.Width = Math.Min(want, room);
            }
            catch (Exception) { }
        }
    }
}
