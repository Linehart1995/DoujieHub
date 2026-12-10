using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 游戏内菜单：LARP 系内核按 F10 打开的那个菜单，选项与游戏共用同一份 settings.ini。
    ///
    /// 这份 settings.ini 属于游戏本身，所有内核共用（存档和游戏设置都放在启动器根的gamedata里），
    /// 所以这里改的东西对每个内核都生效；顶上的内核下拉只决定「显示哪个内核认的那套菜单项」。
    /// </summary>
    internal sealed class InGamePage : CoreScopedPage
    {
        private string _group = "全部";
        private SlateCombo _groupCombo;
        private Label _fileValue;
        private Label _summary;

        public InGamePage(MainWindow win) : base(win)
        {
        }

        protected override string PageTitle { get { return "游戏内菜单"; } }

        protected override string PageAbout
        {
            get
            {
                return "LARP 系内核在游戏里按 F10 打开的就是这个菜单，选项与游戏共用同一份 settings.ini。\r\n" +
                       "这份文件属于游戏本身，真实位置在启动器根的 gamedata\\ 下，所有内核强制共用，改了对每个内核都生效。";
            }
        }

        /// <summary>
        /// 这份 settings.ini 属于游戏本身，所有内核共用一份，真实位置在启动器根的 gamedata\ 下。
        /// 以前这里显示的是「官方 A 卡内核自己的 data\」那条路径，看着像是只属于 larp-amd，
        /// 其实每个内核的 data\ 都是指到 gamedata\ 的目录联接，读的是同一个文件。
        /// </summary>
        private string SettingsPath { get { return CoreData.GameSettingsIni(Win.Paths); } }

        protected override void BuildCoreContent()
        {
            // ---------------- 文件卡
            var file = new SlateCard("设置文件", "gear");
            var layout = new CardLayout(file);
            _fileValue = layout.Value(string.Empty, Theme.Ink, Theme.Small, 22);
            layout.StartButtons();
            var openFile = layout.Button("打开 settings.ini", ButtonKind.Ghost, "book", 160, 32);
            var openDir = layout.Button("打开所在文件夹", ButtonKind.Ghost, "folder", 150, 32);
            var reload = layout.Button("重新读取", ButtonKind.Ghost, "refresh", 110, 32);
            layout.EndButtons();
            layout.Note("settings.ini 是游戏自己写的文件。所有内核的 data\\ 都指到这同一个目录，强制共用一份，改了对每个内核都生效。", Theme.Faint);
            Stack.AddCard(file, layout.Y);

            openFile.Click += (s, e) => Win.OpenFile(SettingsPath);
            openDir.Click += (s, e) => Win.OpenFolder(Path.GetDirectoryName(SettingsPath));
            reload.Click += (s, e) => { Rebuild(); Win.SetStatus("已重新读取 settings.ini。"); };

            // ---------------- 这份文件里的选项。
            // 以前只有 LARP 系内核才往下画，别的内核直接 return，页面上只剩一个路径。
            // settings.ini 是游戏自己的设置，跟内核无关，所以不管选哪个内核都列出来。
            List<GameOption> options = GameSettings.Load(SettingsPath);

            // Nerr v5：它那 135 项引擎设置启动器有一份从它界面反编译出来的权威表（中文标题、说明、F1 页签）。
            // 页面结构不变，只把自动解析出来的行换成表里的标题 / 说明 / 分组，免得一堆键名摆在那儿看不懂。
            if (Core != null && NerrV5.IsV5(Core.Root)) EnrichWithNerrTable(options);

            if (options.Count == 0)
            {
                var empty = Widgets.Note("没有找到 " + SettingsPath + "。先启动一次游戏，游戏会生成这份文件。",
                    Stack.Width, Theme.Accent);
                Stack.Add(empty, empty.Height);
            }
            else
            {
                // ---------------- 全部恢复默认
                var reset = new SlateCard("恢复默认", "rotate-ccw");
                layout = new CardLayout(reset);
                layout.Note("把 settings.ini 里的所有选项改回 default（游戏自己的值）。不会删除文件，也不会动存档。", Theme.Subtext);
                layout.StartButtons();
                var resetAll = layout.Button("全部恢复默认", ButtonKind.Danger, "trash", 150, 32);
                layout.EndButtons();
                Stack.AddCard(reset, layout.Y);
                resetAll.Click += (s, e) => ResetAll();

                // ---------------- 分组过滤
                var groups = new List<string> { "全部" };
                foreach (GameOption option in options)
                {
                    if (!groups.Contains(option.Group)) groups.Add(option.Group);
                }
                if (!groups.Contains(_group)) _group = "全部";

                var filter = new SlateCard("分组", "list");
                layout = new CardLayout(filter);
                layout.Text("只看", layout.X, layout.Y + Theme.Px(3), Theme.Px(60), Theme.Px(24), Theme.Dim, Theme.Small);
                _groupCombo = new SlateCombo();
                _groupCombo.SetItems(groups.ToArray(), Math.Max(0, groups.IndexOf(_group)));
                _groupCombo.SetBounds(layout.X + Theme.Px(66), layout.Y, Theme.Px(260), Theme.Px(30));
                filter.Controls.Add(_groupCombo);
                layout.Gap(38);
                _summary = layout.Value(string.Empty, Theme.Subtext, Theme.Small, 22);
                Stack.AddCard(filter, layout.Y);

                _groupCombo.SelectedIndexChanged += (s, e) =>
                {
                    int index = _groupCombo.SelectedIndex;
                    if (index < 0 || index >= groups.Count) return;
                    _group = groups[index];
                    Rebuild();
                };

                // ---------------- 选项卡
                foreach (string group in groups)
                {
                    if (group == "全部") continue;
                    if (_group != "全部" && _group != group) continue;

                    List<GameOption> items = options.Where(o => o.Group == group).ToList();
                    if (items.Count == 0) continue;

                    var card = new SlateCard(group, null);
                    layout = new CardLayout(card);
                    foreach (GameOption option in items) AddOptionRow(layout, option);
                    Stack.AddCard(card, layout.Y);
                }

                int modified = options.Count(o => !o.IsDefault);
                _summary.Text = "共 " + options.Count + " 项，其中 " + modified + " 项不是默认值" +
                                "　·　当前显示：" + (_group == "全部" ? "全部" : _group);
            }

            // ---------------- 这个内核自己那份菜单相关设置（内核自己的配置文件 + 环境变量）
            if (!UsesCatalog) BuildForeignCard();
        }

        /// <summary>不是 LARP 系内核：F10 菜单是 LARP 的东西，别的内核有自己的菜单。</summary>
        private void BuildForeignCard()
        {
            BuildCoreOptionsCard(CoreOption.CatMenu, "这个内核自己的菜单相关设置",
                "「" + (Def != null ? Def.Title : CoreId) + "」的游戏内菜单不是 LARP 的 F10，所以 LARP 那套 F10 选项它没有。" +
                "上面列的是游戏自己的 settings.ini，所有内核共用，改了照样对它生效；" +
                "下面这一块才是它自己配置文件里的菜单项。");
        }

        /// <summary>
        /// 用 Nerr v5 自己的引擎设置表（从它界面反编译出来的）给这一页的行换上中文标题、说明和分组。
        /// 只改文字和分组，不改取值控件 —— 这一页读写的仍然是共用 settings.ini 里那一份。
        /// </summary>
        private static void EnrichWithNerrTable(List<GameOption> options)
        {
            var table = new Dictionary<string, NerrEngineSetting>(StringComparer.OrdinalIgnoreCase);
            foreach (NerrEngineSetting setting in NerrV5.EngineSettings)
                if (!table.ContainsKey(setting.Key)) table[setting.Key] = setting;

            foreach (GameOption option in options)
            {
                NerrEngineSetting setting;
                if (!table.TryGetValue(option.Key, out setting)) continue;
                if (!string.IsNullOrEmpty(setting.Label)) option.Label = setting.Label;
                if (!string.IsNullOrEmpty(setting.About)) option.About = setting.About;
                option.Group = NerrTabName(setting.F1Tab);
                if (setting.Quick) option.About = (option.About ?? string.Empty) + "（F1 快捷菜单里也有）";
            }
        }

        private static string NerrTabName(string tab)
        {
            switch (tab)
            {
                case "Controls": return "操作";
                case "Display": return "显示";
                case "Effects": return "特效";
                case "Frames": return "帧生成 / 超分";
                case "Lighting": return "光照";
                case "Streaming": return "流送";
                case "System": return "系统";
                case "Expert": return "专家";
                default: return "其它";
            }
        }

        private void AddOptionRow(CardLayout layout, GameOption option)
        {
            OptionDef def = FindCatalogByEnv(option.Env);
            bool envFixed = def != null && Win.Settings.IsExplicit(def.Key);

            int controlWidth = Theme.Px(280);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            layout.Text(option.Label, layout.X, layout.Y, captionWidth - Theme.Px(120), Theme.Px(20),
                envFixed ? Theme.Faint : Theme.Ink, Theme.Ui);

            int badgeX = layout.X + captionWidth - Theme.Px(118);
            if (option.Untested)
            {
                var badge = Widgets.Badge("未测试", Theme.Faint);
                layout.Put(badge, badgeX, layout.Y - Theme.Px(1), badge.Width, badge.Height);
                badgeX += badge.Width + Theme.Px(6);
            }
            if (envFixed)
            {
                var badge = Widgets.Badge("环境变量优先", Theme.Accent);
                layout.Put(badge, badgeX, layout.Y - Theme.Px(1), badge.Width, badge.Height);
            }
            else if (!option.IsDefault)
            {
                var badge = Widgets.Badge("已改", Theme.Good);
                layout.Put(badge, badgeX, layout.Y - Theme.Px(1), badge.Width, badge.Height);
            }

            string about = option.About;
            if (about.Length == 0) about = option.EnglishAbout;
            string timing = GameSettings.TimingText(option);
            if (timing.Length > 0 && about.IndexOf("生效", StringComparison.Ordinal) < 0) about += "（" + timing + "）";
            if (envFixed)
            {
                about += "（启动器在「画质与性能」里用环境变量 " + option.Env + " 固定了它，这里的值不会生效。）";
            }

            int aboutHeight = Theme.MeasureHeight(about, Theme.Small, captionWidth);
            layout.Text(about, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);

            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));
            Control control = BuildControl(option, envFixed, controlWidth);
            if (control != null)
            {
                layout.Put(control, layout.X + captionWidth + Theme.Px(18),
                    layout.Y + Math.Max(0, (rowHeight - control.Height) / 2), controlWidth, control.Height);
            }

            layout.Y += rowHeight + Theme.Px(12);
        }

        private Control BuildControl(GameOption option, bool disabled, int width)
        {
            OptionDef def = FindCatalogByEnv(option.Env) ?? FindCatalogByKey(option.Key);

            // ---- 目录就是目录，纯文本就是纯文本：以启动器的选项表为准。
            if (def != null)
            {
                if (def.Kind == OptionKind.Path) return BuildPathControl(option, disabled, width);
                if (def.Kind == OptionKind.Text) return BuildTextControl(option, disabled, width, false);
            }

            // ---- "default, 0 to 30" 这种是数字范围，不是列表，更不是目录。
            List<string> expanded = ExpandNumericRange(option.Values);
            if (expanded != null) return BuildCombo(option, expanded, disabled, width);

            // ---- 枚举。值里有空格（"screen edges"、"ultra quality"）不代表它是路径。
            if (option.Values.Count > 0 && !LooksLikePath(option.Values))
                return BuildCombo(option, option.Values, disabled, width);

            // ---- 一个候选值都没有：自由文本，除非这一项自己就在说目录。
            return BuildTextControl(option, disabled, width, LooksLikePath(option));
        }

        /// <summary>把 "default, 0 to 30" 展开成 default + 区间内每个整数。不是范围时返回 null。</summary>
        private static List<string> ExpandNumericRange(List<string> values)
        {
            if (values == null || values.Count == 0) return null;
            var result = new List<string>();
            int from = int.MinValue, to = int.MinValue;
            foreach (string raw in values)
            {
                string v = raw.Trim();
                if (v.Length == 0) continue;
                if (string.Equals(v, "default", StringComparison.OrdinalIgnoreCase)) { result.Add("default"); continue; }
                Match m = Regex.Match(v, @"^(-?\d+)\s+to\s+(-?\d+)$", RegexOptions.IgnoreCase);
                if (!m.Success) return null;
                int a = int.Parse(m.Groups[1].Value);
                int b = int.Parse(m.Groups[2].Value);
                if (from == int.MinValue) { from = a; to = b; }
                else if (a != from || b != to) return null;
            }
            if (from == int.MinValue || to < from || to - from > 64) return null;
            for (int i = from; i <= to; i++) result.Add(i.ToString(CultureInfo.InvariantCulture));
            return result;
        }

        private static bool LooksLikePath(List<string> values)
        {
            if (values == null) return false;
            foreach (string v in values)
            {
                string s = v.ToLowerInvariant();
                if (s.Contains("folder") || s.Contains("path") || s.Contains("directory") || s.Contains("\\") || s.Contains("/"))
                    return true;
            }
            return false;
        }

        private static bool LooksLikePath(GameOption option)
        {
            string s = (option.Label + " " + option.About + " " + option.EnglishAbout + " " + option.Key).ToLowerInvariant();
            return s.Contains("folder") || s.Contains("目录") || s.Contains("文件夹") || s.Contains("path");
        }

        private static string StageKey(GameOption option)
        {
            return "ini:" + option.Key;
        }

        private Control BuildCombo(GameOption option, List<string> values, bool disabled, int width)
        {
            var labels = new List<string>();
            foreach (string value in values)
            {
                labels.Add(value == "default" ? "默认（游戏原值）" : value);
            }

            string key = StageKey(option);
            string label = option.Label;
            string path = SettingsPath;
            string iniKey = option.Key;
            SlateCombo combo = StagedCombo(key, label, values.ToArray(), labels.ToArray(), option.Value,
                value => GameSettings.Save(path, iniKey, value ?? string.Empty), !disabled, 280);
            return combo;
        }

        private Control BuildTextControl(GameOption option, bool disabled, int width, bool withBrowse)
        {
            int browseWidth = withBrowse ? Theme.Px(48) : 0;
            var host = new Panel { BackColor = Color.Transparent, Size = new Size(width, Theme.Px(30)) };

            string key = StageKey(option);
            string label = option.Label;
            string path = SettingsPath;
            string iniKey = option.Key;
            string persisted = option.Value;

            SlateField field = StagedField(key, label, persisted,
                value => GameSettings.Save(path, iniKey, value ?? string.Empty), !disabled, 280);
            field.Size = new Size(width - browseWidth, Theme.Px(30));
            field.Location = new Point(0, 0);
            host.Controls.Add(field);

            if (withBrowse)
            {
                var browse = Widgets.Button("…", ButtonKind.Ghost, null, 40, 30);
                browse.Location = new Point(width - browse.Width, 0);
                browse.Enabled = !disabled;
                browse.Click += (s, e) =>
                {
                    using (var dialog = new FolderBrowserDialog { Description = option.Label })
                    {
                        if (dialog.ShowDialog(this.Root) != DialogResult.OK) return;
                        field.Text = dialog.SelectedPath;
                    }
                };
                host.Controls.Add(browse);
            }
            return host;
        }

        private Control BuildPathControl(GameOption option, bool disabled, int width)
        {
            return BuildTextControl(option, disabled, width, true);
        }

        private void ResetAll()
        {
            List<GameOption> options = GameSettings.Load(SettingsPath);
            if (options.Count == 0)
            {
                Win.SetStatus("settings.ini 里还没有选项。");
                return;
            }
            if (SlateDialog.Confirm(this.Root, "全部恢复默认",
                    "把 settings.ini 里的 " + options.Count + " 项全部改回 default（游戏自己的值）。\r\n" +
                    "不会删除文件，也不会动存档。改完还要点「保存改动」。",
                    "全部恢复默认", "取消", true) != DialogResult.Yes) return;

            string path = SettingsPath;
            foreach (GameOption option in options)
            {
                string key = option.Key;
                Stage(StageKey(option), option.Label, option.Value, "default",
                    value => GameSettings.Save(path, key, value ?? "default"));
            }
            Win.SetStatus("已把 " + options.Count + " 项标成默认，点「保存改动」才写进 settings.ini。");
            Rebuild();
        }

        private static OptionDef FindCatalogByEnv(string env)
        {
            if (string.IsNullOrEmpty(env)) return null;
            foreach (OptionDef def in Catalog.All)
            {
                if (string.Equals(def.Env, env, StringComparison.OrdinalIgnoreCase)) return def;
            }
            return null;
        }

        private static OptionDef FindCatalogByKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (OptionDef def in Catalog.All)
            {
                if (string.Equals(def.Key, key, StringComparison.OrdinalIgnoreCase)) return def;
            }
            return null;
        }

        public override void Refresh()
        {
            if (_fileValue == null) return;
            _fileValue.Text = SettingsPath + (File.Exists(SettingsPath) ? string.Empty : "（文件还不存在，启动一次游戏后会生成）");
            _fileValue.ForeColor = File.Exists(SettingsPath) ? Theme.Ink : Theme.Accent;
        }
    }
}

