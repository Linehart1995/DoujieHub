using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 内核选项：进游戏之前先把游戏内菜单里的项目设好。
    ///
    /// · 内置的官方 A 卡分支（LARP）用的是启动器自带的那一整套 Catalog 选项，存在启动器自己的配置里；
    /// · 其它每个内核都有自己的一份选项（环境变量写启动器偏好，内核配置文件写它自己的 options.ini），
    ///   所以换内核之后这一页显示的内容完全跟着变，只列出那个内核真的支持的东西。
    ///
    /// 环境变量设置原来散在内核管理页里，现在统一收在这一页，跟着内核下拉走。
    /// </summary>
    internal sealed class SettingsPage : CoreScopedPage
    {
        /// <summary>已经挪到「画质与性能」页的分组（跟 Pages.Upscale.cs 保持一致）。</summary>
        private static readonly string[] MovedGroups = { "超分", "帧生成", "低延迟" };

        /// <summary>已经挪到「画质与性能」页的单项。</summary>
        private static readonly string[] MovedKeys = { "keep_game_taa" };

        private string _page;
        private Segmented _pageSelector;
        private Label _summary;
        private SlateSwitch _advancedSwitch;
        private bool _suppress;

        public SettingsPage(MainWindow win) : base(win)
        {
            _page = Catalog.PageOrder.Length > 0 ? Catalog.PageOrder[0] : Catalog.PageDisplay;
        }

        protected override string PageTitle { get { return "内核选项"; } }

        protected override string PageAbout
        {
            get
            {
                return "这些选项会在启动时以环境变量或内核配置文件的形式交给选中的内核，等于在进游戏之前把游戏内菜单里的项目先设好。\r\n" +
                       "改完点上面的「保存改动」才写进配置。标「重开游戏生效」的项：启动器只在启动那一刻写一次，游戏已经开着时改它不生效。";
            }
        }

        // ================================================================== 内容

        protected override void BuildCoreContent()
        {
            Watch(Win.Paths.StateRoot);

            if (string.Equals(CoreId, "larp", StringComparison.OrdinalIgnoreCase))
            {
                BuildLarpContent();
                BuildCoreSettingsFileCard("这个内核自己的配置文件");
                BuildCoreSettingsStoreCard();
                return;
            }
            BuildCoreOptionContent();
        }

        // ---------------------------------------------------------------- LARP（内置官方 A 卡）

        private void BuildLarpContent()
        {
            // ---------------- 预设与显示
            var presets = new SlateCard("预设与显示", "gear");
            var layout = new CardLayout(presets);
            layout.StartButtons();
            foreach (string key in Catalog.Presets.Keys)
            {
                string presetKey = key;
                var button = layout.Button(Catalog.PresetTitle(presetKey), ButtonKind.Secondary, null, 0, 32);
                button.Click += (s, e) => ApplyPreset(presetKey);
            }
            layout.EndButtons();
            layout.Note("「默认」会清掉所有单独调整项，全部交给内核自动决定。预设也算改动，记得点「保存改动」。", Theme.Faint);

            layout.Text("显示高级选项", layout.X, layout.Y + Theme.Px(3), Theme.Px(140), Theme.Px(24), Theme.Dim, Theme.Small);
            _advancedSwitch = new SlateSwitch { Checked = Win.Settings.ShowAdvanced };
            layout.Put(_advancedSwitch, layout.X + Theme.Px(146), layout.Y, Theme.Px(40), Theme.Px(26));
            var reset = Widgets.Button("恢复全部默认", ButtonKind.Ghost, "refresh", 128, 28);
            layout.Put(reset, layout.Right - reset.Width, layout.Y, reset.Width, reset.Height);
            layout.Gap(36);

            _summary = layout.Value("", Theme.Subtext, Theme.Small, 22);
            layout.Note("高级选项是实验性与诊断类的 LARP_* 变量（HUD 位置与缩放、面板样式、HDR 亮度、着色器管线与缓存、" +
                        "内存下限、诊断转储等）。这些环境变量都对着装好的运行时逐项核对过，确实存在、确实有效。", Theme.Faint);

            _advancedSwitch.CheckedChanged += (s, e) =>
            {
                if (_suppress) return;
                Win.Settings.ShowAdvanced = _advancedSwitch.Checked;
                Win.SaveSettings();
                Win.AppendLog(Win.Settings.ShowAdvanced ? "已显示高级选项。" : "已隐藏高级选项。");
                Rebuild();
            };
            reset.Click += (s, e) => ResetAll();
            Stack.AddCard(presets, layout.Y);

            // ---------------- 分段选择器
            var titles = new List<string>();
            foreach (string page in Catalog.PageOrder) titles.Add(Catalog.PageTitle(page));
            _pageSelector = new Segmented();
            int pageIndex = Math.Max(0, Array.IndexOf(Catalog.PageOrder, _page));
            _pageSelector.SetItems(titles, pageIndex);
            _pageSelector.Height = Theme.Px(34);
            _pageSelector.SelectedIndexChanged += (s, e) =>
            {
                int index = _pageSelector.SelectedIndex;
                if (index < 0 || index >= Catalog.PageOrder.Length) return;
                _page = Catalog.PageOrder[index];
                Rebuild();
            };
            Stack.Add(_pageSelector, Theme.Px(34));

            // ---------------- 选项分组
            Channel channel = Win.EffectiveChannel;
            var fixedByLauncher = new List<string>();
            foreach (string group in Catalog.GroupsForPage(_page))
            {
                if (_page == Catalog.PageQuality && MovedGroups.Contains(group)) continue;

                List<OptionDef> options = Catalog.ForPage(_page)
                    .Where(o => o.Group == group)
                    .Where(o => Win.Settings.ShowAdvanced || !o.Advanced)
                    .ToList();

                var visible = new List<OptionDef>();
                foreach (OptionDef option in options)
                {
                    if (MovedKeys.Contains(option.Key)) continue;
                    if (!option.IsSettable) { fixedByLauncher.Add(option.Label); continue; }
                    visible.Add(option);
                }
                if (visible.Count == 0) continue;

                var card = new SlateCard(group, null);
                layout = new CardLayout(card);
                foreach (OptionDef option in visible) AddCatalogRow(layout, option, channel);
                Stack.AddCard(card, layout.Y);
            }

            if (_page == Catalog.PageQuality)
            {
                var movedCard = new SlateCard("这些在「画质与性能」页", "maximize");
                layout = new CardLayout(movedCard);
                layout.Block(
                    "超分器、渲染比例、锐化、补帧器、补帧倍数、MFG 解锁器、DLSS 帧生成后端、NVIDIA Reflex、AMD Anti-Lag 2 " +
                    "与「保留游戏自带 TAA」统一放在「画质与性能」页，那里还会同时压住游戏内 F10 菜单的同名选项" +
                    "（垂直同步、游戏 TAA、游戏渲染比例这些没有环境变量的项，由启动器在每次启动前写回 settings.ini）。",
                    Theme.Subtext);
                layout.StartButtons();
                var goUpscale = layout.Button("打开「画质与性能」", ButtonKind.Secondary, "maximize", 0, 32);
                goUpscale.Click += (s, e) => Win.ShowPage("upscale");
                layout.EndButtons();
                Stack.AddCard(movedCard, layout.Y);
            }

            if (fixedByLauncher.Count > 0)
            {
                var fixedCard = new SlateCard("由启动器固定的项目", "info");
                layout = new CardLayout(fixedCard);
                layout.Block("下面这些选项不能在这里调整：它们由启动器按渠道决定，实际可用的控件在「启动参数」页 —— " +
                             string.Join("、", fixedByLauncher.Distinct()) + "。", Theme.Subtext);
                layout.StartButtons();
                var goGame = layout.Button("打开「启动参数」", ButtonKind.Secondary, "gpu", 0, 32);
                goGame.Click += (s, e) => Win.ShowPage("game");
                layout.EndButtons();
                Stack.AddCard(fixedCard, layout.Y);
            }

            if (!Win.Settings.ShowAdvanced)
            {
                int hidden = Catalog.ForPage(_page)
                    .Where(o => o.Advanced)
                    .Where(o => !MovedGroups.Contains(o.Group) && !MovedKeys.Contains(o.Key))
                    .Count();
                if (hidden > 0)
                {
                    var note = Widgets.Note("本页还有 " + hidden + " 个高级选项未显示（打开上面的「显示高级选项」即可）。",
                                            Stack.Width, Theme.Faint);
                    Stack.Add(note, note.Height);
                }
            }

            // 性能调优全是 LARP_OPT_* 环境变量，属于内核选项。
            if (Win.Upscale != null) Win.Upscale.BuildPerfTuningInto(Stack, this);
        }

        private void AddCatalogRow(CardLayout layout, OptionDef option, Channel channel)
        {
            bool usable = option.IsSettable && Gpu.ScopeMatches(option.Scope, channel);
            int controlWidth = Theme.Px(300);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            string about = option.About ?? string.Empty;
            if (!Gpu.ScopeMatches(option.Scope, channel))
                about += "（当前渠道不可用：仅 " + Gpu.ScopeBadge(option.Scope) + "）";
            else if (!option.IsSettable)
                about += "（由启动器按渠道固定，不在这里调整）";

            SlateBadge scopeBadge = null;
            if (option.Scope != GpuScope.Any)
            {
                scopeBadge = Widgets.Badge(Gpu.ScopeBadge(option.Scope), Theme.VendorColor(
                    option.Scope == GpuScope.AmdOnly ? GpuVendor.Amd : GpuVendor.Nvidia));
            }
            int badgeReserve = scopeBadge != null ? scopeBadge.Width + Theme.Px(12) : 0;

            layout.Text(option.Label, layout.X, layout.Y, captionWidth - badgeReserve, Theme.Px(20),
                        usable ? Theme.Ink : Theme.Faint, Theme.Ui);
            if (scopeBadge != null)
            {
                layout.Put(scopeBadge, layout.X + captionWidth - scopeBadge.Width - Theme.Px(6),
                           layout.Y - Theme.Px(1), scopeBadge.Width, scopeBadge.Height);
            }

            int aboutHeight = Theme.MeasureHeight(about, Theme.Small, captionWidth);
            layout.Text(about, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);

            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));
            Control control = BuildCatalogControl(option, usable, controlWidth);
            if (control != null)
            {
                layout.Put(control, layout.X + captionWidth + Theme.Px(18),
                           layout.Y + Math.Max(0, (rowHeight - control.Height) / 2), controlWidth, control.Height);
            }

            if (!string.IsNullOrEmpty(option.Warn) && usable)
            {
                int warnY = layout.Y + rowHeight;
                var warn = Widgets.Note("⚠ " + option.Warn, layout.W, Theme.Accent);
                layout.Put(warn, layout.X, warnY, layout.W, warn.Height);
                rowHeight += warn.Height + Theme.Px(4);
            }

            layout.Y += rowHeight + Theme.Px(12);
        }

        private Control BuildCatalogControl(OptionDef option, bool usable, int width)
        {
            string key = option.Key;
            string persisted = Win.Settings.Get(key) ?? string.Empty;
            Action<string> write = value =>
            {
                if (string.IsNullOrEmpty(value)) Win.Settings.Clear(key);
                else Win.Settings.Set(key, value);
            };

            switch (option.Kind)
            {
                case OptionKind.Choice:
                {
                    var values = new List<string>();
                    var labels = new List<string>();
                    bool skipEmpty = !string.IsNullOrEmpty(option.Default);
                    for (int i = 0; i < option.Values.Length; i++)
                    {
                        string value = option.Values[i];
                        if (skipEmpty && string.IsNullOrEmpty(value)) continue;
                        values.Add(value);
                        labels.Add(option.Labels != null && i < option.Labels.Length ? option.Labels[i] : value);
                    }
                    return StagedCombo(key, option.Label, values.ToArray(), labels.ToArray(), persisted, write, usable, width);
                }

                case OptionKind.Bool:
                    return StagedSwitch(key, option.Label, persisted, write, usable);

                case OptionKind.Number:
                {
                    int unitWidth = 0;
                    if (!string.IsNullOrEmpty(option.Unit))
                    {
                        Size unitText = TextRenderer.MeasureText(option.Unit, Theme.Small,
                            new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                        unitWidth = Math.Max(Theme.Px(28), Math.Min(Theme.Px(64), unitText.Width + Theme.Px(6)));
                    }
                    int reserve = unitWidth > 0 ? unitWidth + Theme.Px(8) : 0;

                    var field = StagedField(key, option.Label, persisted, value =>
                    {
                        if (string.IsNullOrEmpty(value)) { Win.Settings.Clear(key); return; }
                        double number;
                        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return;
                        if (option.Min.HasValue && number < option.Min.Value) number = option.Min.Value;
                        if (option.Max.HasValue && number > option.Max.Value) number = option.Max.Value;
                        Win.Settings.Set(key, number.ToString(CultureInfo.InvariantCulture));
                    }, usable, width - reserve, true);

                    if (unitWidth == 0) return field;

                    var host = new Panel { BackColor = Color.Transparent, Size = new Size(width, Theme.Px(30)) };
                    field.Location = new Point(0, 0);
                    host.Controls.Add(field);
                    var unit = Widgets.Label(option.Unit, Theme.Dim, Theme.Small, ContentAlignment.MiddleLeft);
                    unit.Bounds = new Rectangle(field.Width + Theme.Px(8), 0, unitWidth, Theme.Px(30));
                    host.Controls.Add(unit);
                    return host;
                }

                case OptionKind.Path:
                {
                    var host = new Panel { BackColor = Color.Transparent, Size = new Size(width, Theme.Px(30)) };
                    var field = StagedField(key, option.Label, persisted, write, usable, width - Theme.Px(48));
                    field.Location = new Point(0, 0);
                    host.Controls.Add(field);
                    var browse = Widgets.Button("…", ButtonKind.Ghost, null, 40, 30);
                    browse.Location = new Point(width - browse.Width, 0);
                    browse.Enabled = usable;
                    browse.Click += (s, e) =>
                    {
                        using (var dialog = new FolderBrowserDialog { Description = option.Label })
                        {
                            if (dialog.ShowDialog(this.Root) != DialogResult.OK) return;
                            field.Text = dialog.SelectedPath;
                        }
                    };
                    host.Controls.Add(browse);
                    return host;
                }

                default:
                    return StagedField(key, option.Label, persisted, write, usable, width);
            }
        }

        private void ApplyPreset(string presetKey)
        {
            Win.Settings.ApplyPreset(presetKey);
            Win.SaveSettings();
            Win.SetStatus("已套用预设：" + Catalog.PresetTitle(presetKey) + "。");
            Win.RefreshAll();
            Rebuild();
        }

        private void ResetAll()
        {
            if (SlateDialog.Confirm(this.Root, "恢复全部默认",
                    "将清除所有单独调整的选项（含启动前选项与自定义环境变量）。", "恢复", "取消", true) != DialogResult.Yes)
                return;
            foreach (OptionDef option in Catalog.All) Win.Settings.Clear(option.Key);
            Win.Settings.Clear("console");
            Win.Settings.Clear("stream_budget");
            Win.Settings.Clear("card_budget");
            Win.Settings.Clear("skip_intro");
            CustomEnvStore.Save(Win.Paths, Win.Settings, string.Empty);
            Win.Prefs.Save();
            Win.SaveSettings();
            Win.SetStatus("已恢复全部默认。");
            Win.RefreshAll();
            Rebuild();
        }

        // ---------------------------------------------------------------- 其它内核：它自己支持的那一份

        private void BuildCoreOptionContent()
        {
            InstalledCore core = Core;
            CoreDef def = Def;

            if (def == null)
            {
                var unknown = new SlateCard("不认识这个内核", "info");
                var ul = new CardLayout(unknown);
                ul.Note("「" + CoreId + "」不在启动器的登记里，所以不知道它支持哪些选项。", Theme.Dim);
                Stack.AddCard(unknown, ul.Y);
                return;
            }

            var intro = new SlateCard(def.Title, "sliders");
            var layout = new CardLayout(intro);
            layout.Block(def.About, Theme.Subtext);
            layout.Note("下面每一项都标了它属于哪一类：\r\n" +
                        "· 【环境变量】= 启动器起游戏时临时写给这个内核的，游戏目录里一个文件都不动\r\n" +
                        "· 【内核配置文件】= 写进这个内核自己的 options.ini\r\n" +
                        "· 【只能在内核菜单里改】= 启动器管不了，只能进游戏后按它说的键改",
                        Theme.Subtext);
            Stack.AddCard(intro, layout.Y);

            if (def.Options.Count == 0)
            {
                var none = new SlateCard("没有可调的选项", "info");
                layout = new CardLayout(none);
                layout.Note("这个内核目前没有启动器能替它改的设置。", Theme.Dim);
                Stack.AddCard(none, layout.Y);
            }

            // ---- 环境变量
            var envOptions = def.Options.Where(o => o.IsEnv).ToList();
            if (envOptions.Count > 0)
            {
                var card = new SlateCard("环境变量", "terminal");
                layout = new CardLayout(card);
                layout.Note("启动器起游戏的那一刻临时写进环境，只对这个内核生效，不改游戏目录里的任何文件。", Theme.Faint);
                foreach (CoreOption option in envOptions) AddCoreOptionRow(layout, option, core, def);
                Stack.AddCard(card, layout.Y);
            }

            // ---- 内核配置文件
            var iniOptions = def.Options.Where(o => !o.IsEnv).ToList();
            if (iniOptions.Count > 0)
            {
                var card = new SlateCard("内核配置文件", "edit");
                layout = new CardLayout(card);
                // 路径跟四个设置页、推荐预设走同一个入口：收编之后写的是共用目录里那一份。
                string iniPath = OptionsPath(core, def);
                if (!string.IsNullOrEmpty(iniPath))
                {
                    bool adopted = CoreSettings.IsAdopted(Win.Paths, Win.Prefs, def.Id);
                    layout.Block("这些项写进：" + iniPath + (adopted ? "（已收编进共用目录）" : "（内核自带目录）"),
                        Theme.Accent);
                }
                else
                {
                    layout.Note("这个内核还没装好，找不到它自己的配置文件，这一页的项没法写。", Theme.Amber);
                }
                foreach (CoreOption option in iniOptions) AddCoreOptionRow(layout, option, core, def);
                Stack.AddCard(card, layout.Y);
            }

            if (def.MenuOnly.Length > 0)
            {
                var card = new SlateCard("只能在内核菜单里改", "info");
                layout = new CardLayout(card);
                foreach (string line in def.MenuOnly) layout.Note("· " + line, Theme.Subtext);
                Stack.AddCard(card, layout.Y);
            }

            if (!def.CanDirectLaunch && !string.IsNullOrEmpty(def.LaunchNote))
            {
                var card = new SlateCard("启动方式", "warn");
                layout = new CardLayout(card);
                layout.Note("⚠ " + def.LaunchNote, Theme.Amber);
                Stack.AddCard(card, layout.Y);
            }

            BuildCoreSettingsFileCard("这个内核自己的配置文件");
            BuildCoreSettingsStoreCard();
        }

        // ================================================================== 刷新

        public override void Refresh()
        {
            if (_summary == null) return;
            int modified = Catalog.All.Count(o => o.IsSettable && Win.Settings.IsExplicit(o.Key));
            int advanced = 0;
            try
            {
                foreach (OptionDef def in Catalog.ForPage(_page))
                    if (def.Advanced) advanced++;
            }
            catch (Exception) { }

            _summary.Text = "当前渠道：" + Gpu.ChannelName(Win.EffectiveChannel) +
                            "　·　已单独调整 " + modified + " 项" +
                            "　·　" + (Win.Settings.ShowAdvanced
                                ? "本页已显示 " + advanced + " 个高级选项"
                                : "本页还有 " + advanced + " 个高级选项被隐藏（打开开关即可显示）");
            _suppress = true;
            if (_advancedSwitch != null) _advancedSwitch.Checked = Win.Settings.ShowAdvanced;
            _suppress = false;
        }
    }
}
