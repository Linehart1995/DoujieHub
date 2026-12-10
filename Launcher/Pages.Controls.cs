using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 按键设置：改的是内核真正读的那份按键文件（LARP 系是 controls.ini，其它内核是它自己目录里的 bindings.ini），
    /// 外加启动时决定「游戏听哪个设备」的那几个环境变量。
    ///
    /// 这一页带一个按键冲突检查：同一个键绑到两个动作、或者绑到了内核菜单 / 修改器菜单的呼出键上，
    /// 都会列出来并给一个一键改掉的建议。
    /// </summary>
    internal sealed class ControlsPage : CoreScopedPage
    {
        private sealed class Binding
        {
            public string Key;
            public string Group;
            public string Label;
            public string About;
            /// <summary>什么时候生效：any / foot / vehicle / flight，可以叠加用 + 连起来。</summary>
            public string Ctx = "any";
            /// <summary>false = 这一行是数值开关，不是按键，不参与冲突检查。</summary>
            public bool IsKey = true;
        }

        internal sealed class Conflict
        {
            public string Key;          // 出问题的键，例如 "F4"
            public string Kind;         // "重复" / "占用菜单键"
            public string Detail;       // 哪些动作抢它
            public string BindingKey;   // 建议改哪一项（controls.ini 的键名）
            public string BindingLabel;
            public string Suggestion;   // 建议换成什么
        }

        /// <summary>给别的页面（使用引导的启动前检查）调用：扫出当前内核的按键冲突。</summary>
        internal static List<Conflict> ScanFor(MainWindow win, string coreId)
        {
            var page = new ControlsPage(win);
            page.ForceCore(coreId);
            return page.ScanConflicts();
        }

        private static readonly Binding[] Bindings =
        {
            // ---- 移动（步行和开车都用，所以是 foot+vehicle）
            BC("move_up", "移动", "向前移动", "对应手柄左摇杆向上。", "foot+vehicle"),
            BC("move_down", "移动", "向后移动", "对应手柄左摇杆向下。", "foot+vehicle"),
            BC("move_left", "移动", "向左移动", "对应手柄左摇杆向左。", "foot+vehicle"),
            BC("move_right", "移动", "向右移动", "对应手柄左摇杆向右。", "foot+vehicle"),
            BC("walk", "移动", "慢走（按住）", "按住时左摇杆只推到一半，走得慢。默认不绑定。", "foot"),
            BC("sprint", "移动", "冲刺", "", "foot"),

            // ---- 动作
            BC("jump", "动作", "跳跃", "", "foot"),
            BC("melee", "动作", "近战", "默认不绑定；绑了鼠标键后该键只做近战。", "foot"),
            BC("reload", "动作", "换弹", "", "foot"),
            BC("crouch", "动作", "蹲下", "", "foot"),
            BC("cover", "动作", "掩体", "", "foot"),
            BC("look_behind", "动作", "回头看", "", "any"),
            BC("focus", "动作", "聚焦", "", "foot"),
            BC("enter_vehicle", "动作", "上车 / 下车", "", "foot+vehicle"),
            BC("interact", "动作", "互动", "默认不绑定。", "foot"),
            BC("weapon_wheel", "动作", "武器轮盘", "", "foot"),
            BC("view", "动作", "切换视角", "", "any"),
            BC("map", "动作", "地图", "默认不绑定。", "any"),
            BC("menu", "动作", "菜单", "", "any"),
            BC("pause", "动作", "暂停", "", "any"),
            BC("confirm", "动作", "确认", "", "any"),
            BC("cancel", "动作", "取消 / 返回", "", "any"),

            // ---- 扳机
            BC("aim_key", "动作", "瞄准（扳机）", "不绑鼠标键时，鼠标右键就是瞄准。", "foot"),
            BC("shoot_key", "动作", "开火（扳机）", "不绑鼠标键时，鼠标左键就是开火。", "foot"),

            // ---- 十字键（菜单、载具、步行都要用）
            BC("dpad_up", "十字键", "十字键 上", "", "any"),
            BC("dpad_down", "十字键", "十字键 下", "", "any"),
            BC("dpad_left", "十字键", "十字键 左", "", "any"),
            BC("dpad_right", "十字键", "十字键 右", "", "any"),

            // ---- 载具
            BC("handbrake", "载具", "手刹", "", "vehicle"),
            BC("horn", "载具", "喇叭（载具内）", "需要先打开下面的「键盘驾驶」。", "vehicle"),
            BC("radio_wheel", "载具", "电台 / 载具菜单（载具内）", "需要先打开「键盘驾驶」。", "vehicle"),
            BC("headlights", "载具", "车灯（载具内）", "需要先打开「键盘驾驶」。", "vehicle"),
            BC("right_stick_mouse", "载具", "右摇杆鼠标视角（按住）", "按住后用鼠标控制右摇杆。", "vehicle"),

            // ---- 解谜拖拽
            BC("left_stick_drag", "解谜拖拽", "拖拽：左摇杆（按住）", "按住后鼠标带动左摇杆，松开时摇杆回中。", "any"),
            BC("right_stick_drag", "解谜拖拽", "拖拽：右摇杆（按住）", "按住后鼠标带动右摇杆，松开时摇杆回中。", "any"),
            BN("stick_drag_range", "解谜拖拽", "拖拽幅度", "鼠标从中心推到满摇杆需要移动多少计数（50–5000，默认 400）。"),

            // ---- 飞行
            BC("flight_throttle_up", "飞行", "飞行：加速 / 爬升", "只在驾驶舱里生效。", "flight"),
            BC("flight_throttle_down", "飞行", "飞行：减速 / 下降", "只在驾驶舱里生效。", "flight"),
            BC("flight_yaw_left", "飞行", "飞行：向左偏航", "", "flight"),
            BC("flight_yaw_right", "飞行", "飞行：向右偏航", "", "flight"),
            BC("flight_pitch_down", "飞行", "飞行：机头向下", "", "flight"),
            BC("flight_pitch_up", "飞行", "飞行：机头向上", "", "flight"),
            BC("flight_roll_left", "飞行", "飞行：向左滚转", "", "flight"),
            BC("flight_roll_right", "飞行", "飞行：向右滚转", "", "flight"),
            BC("flight_fire", "飞行", "飞行：开火", "", "flight"),
            BC("flight_gear", "飞行", "飞行：起落架", "", "flight"),
            BN("flight_mouse", "飞行", "飞行：鼠标操控", "1 = 绑了飞行键后鼠标控制俯仰 / 滚转；0 = 关闭。"),

            // ---- 鼠标与手感
            BN("sensitivity", "鼠标与手感", "鼠标灵敏度倍率", "1.0 = 不改变。"),
            BN("invert_y", "鼠标与手感", "反转 Y 轴", "0 = 正常，1 = 反转。"),
            BN("wheel_invert", "鼠标与手感", "反转滚轮", "0 = 正常，1 = 反转。"),
            BN("ads_sensitivity", "鼠标与手感", "瞄准时灵敏度倍率", "0.1–2.0，1.0 = 不改变。"),
            BN("walk_scale", "鼠标与手感", "慢走速度比例", "按住慢走键时摇杆推多少（默认 0.4）。"),
            BN("lmb_melee", "鼠标与手感", "空手时左键出拳", "0 = 关闭，1 = 打开。")
        };

        /// <summary>建议替换键时用的候选池，按「最不可能误触」排序。</summary>
        private static readonly string[] SuggestPool =
        {
            "MOUSE4", "MOUSE5", "NUM0", "NUM1", "NUM2", "NUM3", "NUM4", "NUM5",
            "NUM6", "NUM7", "NUM8", "NUM9", "F1", "F2", "F3", "F5", "F6", "F7", "F8", "F11", "F12"
        };

        private static Binding B(string key, string group, string label, string about)
        {
            return new Binding { Key = key, Group = group, Label = label, About = about };
        }

        /// <summary>带生效场景的绑定行。</summary>
        private static Binding BC(string key, string group, string label, string about, string ctx)
        {
            return new Binding { Key = key, Group = group, Label = label, About = about, Ctx = ctx };
        }

        /// <summary>数值 / 开关行，不是按键，不参与冲突检查。</summary>
        private static Binding BN(string key, string group, string label, string about)
        {
            return new Binding { Key = key, Group = group, Label = label, About = about, IsKey = false };
        }

        private string _group = "全部";
        private SlateCombo _groupCombo;
        private Label _fileValue;
        private Label _summary;
        private string _resolvedPath;
        private string _resolveNote = string.Empty;
        private int _duplicateKeys;
        private List<Conflict> _conflicts;
        private bool _scanned;

        public ControlsPage(MainWindow win) : base(win)
        {
        }

        protected override string PageTitle { get { return "按键设置"; } }

        protected override string PageAbout
        {
            get
            {
                return "改的是内核真正读的那份按键文件，游戏里的按键菜单和这里是同一份数据。\r\n" +
                       "改了不会立刻生效：点「保存改动」才写进文件。";
            }
        }

        // ------------------------------------------------------------------ 文件定位

        private string FilePath
        {
            get
            {
                if (_resolvedPath == null) ResolvePath();
                return _resolvedPath;
            }
        }

        /// <summary>
        /// LARP 系：启动器启动时传给游戏的 LARP_CONTROLS_INI 优先，其次按官方的查找顺序。
        /// 其它内核：它自己目录里的 bindings.ini（启动器启动时用它的前缀变量指过去）。
        /// </summary>
        private void ResolvePath()
        {
            _resolveNote = string.Empty;

            // 这两个内核的按键文件在它们自己的目录里（不走启动器传给内置 larp 的 LARP_CONTROLS_INI）：
            //   · Nerr v5：runtime\controls.ini —— 键名和启动器这张绑定表用的是同一套长名（move_up / sprint / aim_key…），
            //     Nerr 自己那份短名（moveup / a / lt…）是别名，两边都认。
            //   · LARP 1.3.0 Mousse：内核根的 controls.ini（启动时用 LARP_CONTROLS_INI 指过去）。
            InstalledCore special = Core;
            if (special != null && NerrV5.IsV5(special.Root))
            {
                _resolvedPath = NerrV5.BindingsFile(special.Root);
                _resolveNote = "这个内核自己的 runtime\\controls.ini（Nerr 的键盘映射）";
                return;
            }
            if (special != null && LarpMousse130.Is130(special.Root))
            {
                _resolvedPath = LarpMousse130.ControlsPath(special.Root);
                _resolveNote = "这个内核自己目录里的 controls.ini（启动时用 LARP_CONTROLS_INI 指过去）";
                return;
            }

            if (!IsLarpFamily)
            {
                InstalledCore core = Core;
                string root = core != null ? core.Root : null;
                _resolvedPath = string.IsNullOrEmpty(root) ? null : Path.Combine(root, "bindings.ini");
                _resolveNote = "这个内核读自己目录里的 bindings.ini";
                return;
            }

            _resolvedPath = Win.Paths.ControlsIni;
            try
            {
                try
                {
                    LaunchPlan plan = Planner.BuildPlay(Win.Paths, Win.Settings, Win.EffectiveChannel,
                        Win.Settings.GameDir ?? string.Empty, false);
                    string planned;
                    if (plan != null && plan.Env.TryGetValue("LARP_CONTROLS_INI", out planned) && !string.IsNullOrEmpty(planned))
                    {
                        _resolvedPath = planned;
                        _resolveNote = File.Exists(planned)
                            ? "启动器启动时传给游戏的 LARP_CONTROLS_INI（游戏优先读它）"
                            : "启动器会把 LARP_CONTROLS_INI 指向这个文件，但它还不存在：游戏会退回内置方案，在这里改动会新建它";
                        return;
                    }
                }
                catch (Exception)
                {
                    // 没有游戏目录时走下面的查找顺序
                }

                var custom = new CustomEnv();
                custom.Load(Win.Settings.Get("custom_env"));

                string env = Environment.GetEnvironmentVariable("LARP_CONTROLS_INI");
                if (string.IsNullOrEmpty(env)) env = custom.Get("LARP_CONTROLS_INI");
                if (!string.IsNullOrEmpty(env) && File.Exists(env))
                {
                    _resolvedPath = env;
                    _resolveNote = "来自 LARP_CONTROLS_INI（游戏优先读它）";
                    return;
                }

                string package = Win.Paths.ControlsIni;
                if (File.Exists(package))
                {
                    _resolvedPath = package;
                    return;
                }

                var candidates = new List<string>();
                string dataDir = Environment.GetEnvironmentVariable("LARP_DATA_DIR");
                if (string.IsNullOrEmpty(dataDir)) dataDir = custom.Get("LARP_DATA_DIR");
                if (!string.IsNullOrEmpty(dataDir)) candidates.Add(dataDir);
                if (!string.IsNullOrEmpty(Win.Paths.TitleSettingsIni))
                    candidates.Add(Path.GetDirectoryName(Win.Paths.TitleSettingsIni));
                if (!string.IsNullOrEmpty(Win.Paths.TitleDataDir)) candidates.Add(Win.Paths.TitleDataDir);
                candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "larp", "data"));

                foreach (string dir in candidates)
                {
                    if (string.IsNullOrEmpty(dir)) continue;
                    string file = Path.Combine(dir, "controls.ini");
                    if (!File.Exists(file)) continue;
                    _resolvedPath = file;
                    _resolveNote = "包目录里没有 controls.ini，游戏会读这一份";
                    return;
                }

                _resolvedPath = package;
                _resolveNote = "现在哪都没有 controls.ini：游戏用内置方案，这里改动会新建包目录里那份";
            }
            catch (Exception)
            {
                _resolvedPath = Win.Paths.ControlsIni;
                _resolveNote = string.Empty;
            }
        }

        private string ExamplePath
        {
            get
            {
                InstalledCore special = Core;
                if (special != null && LarpMousse130.Is130(special.Root))
                    return Path.Combine(LarpMousse130.Bin(special.Root), "controls.example.ini");
                return Path.Combine(Win.Paths.LarpRoot, "controls.example.ini");
            }
        }

        /// <summary>路径解析和重复键统计的结果（自检用）。</summary>
        internal string DebugState()
        {
            string path = FilePath;
            return "path=" + path +
                   " exists=" + File.Exists(path) +
                   " note=" + (_resolveNote ?? string.Empty) +
                   " duplicateKeys=" + _duplicateKeys;
        }

        // ------------------------------------------------------------------ 页面

        protected override void BuildCoreContent()
        {
            _resolvedPath = null;
            _conflicts = null;

            BuildInputCard();
            BuildConflictCard();

            if (!IsLarpFamily)
            {
                BuildRawFileCard();
                return;
            }

            BuildProfileCard();
            BuildFilterCard();
            BuildBindingCards();
        }

        // ------------------------------------------------------------------ 输入设备与手柄通道

        private void BuildInputCard()
        {
            var input = new SlateCard("输入设备与手柄通道", "info");
            var layout = new CardLayout(input);

            if (!UsesCatalog)
            {
                layout.Note("下面这四个是 LARP 系的启动变量，这个内核不认，所以这张卡对它没有内容。" +
                            "它自己的输入 / 手柄相关开关在下面那张卡里。", Theme.Subtext);
                Stack.AddCard(input, layout.Y);
                BuildCoreOptionsCard(CoreOption.CatInput, "这个内核的输入设置",
                    "「" + (Def != null ? Def.Title : CoreId) + "」自己的输入 / 手柄相关开关。");
                return;
            }

            layout.Note("这一张卡改的是启动时写给 LARP 的环境变量，不是按键文件 —— " +
                        "按键文件只决定「哪个动作绑哪个键」，这里决定「游戏到底听哪个设备、显示哪套图标」。", Theme.Subtext);

            AddStagedPrefRow(layout, UpscalePage.PrefPadChannel, "手柄通道",
                "LARP 读手柄有两条路：官方 SDL3（默认，能用 DualSense 的自适应扳机和震动）和 XInput。" +
                "Menyoo 钩了 SDL3 的手柄函数，而且它没有任何关闭钩子的开关，两个一起开手柄会完全没反应（连主界面都进不去）。" +
                "选 XInput 时启动器把 LARP_SDL_PATH 指向一个没有 SDL3.dll 的空文件夹，LARP 找不到就自动回退 XInput —— " +
                "游戏目录里一个文件都不动，SDL3.dll 也留在原位。",
                new[] { "", "xinput" },
                new[] { "官方默认（SDL3）", "XInput（兼容 Menyoo）" },
                true, null);

            AddStagedPrefRow(layout, UpscalePage.PrefEnvControls, "兼容层输入设备",
                "LARP 官方开关：auto = 手柄与键鼠同时可用；mnk = 仅键盘和鼠标；pad = 仅手柄。",
                new[] { "", "auto", "mnk", "pad" },
                new[]
                {
                    "不设置（LARP 自己决定）",
                    "自动（手柄与键鼠同时可用）",
                    "仅键盘和鼠标",
                    "仅手柄"
                },
                true, null);

            layout.StartButtons();
            var auto = layout.Button("一键：自动", ButtonKind.Ghost, "gamepad", 130, 30);
            var mnk = layout.Button("一键：仅键鼠", ButtonKind.Ghost, "keyboard", 140, 30);
            var pad = layout.Button("一键：仅手柄", ButtonKind.Ghost, "gamepad", 140, 30);
            layout.EndButtons();
            auto.Click += (s, e) => StageInput("auto");
            mnk.Click += (s, e) => StageInput("mnk");
            pad.Click += (s, e) => StageInput("pad");
            layout.Note("三个按钮只是把上面「兼容层输入设备」那一项改成对应值，仍然要点「保存改动」。", Theme.Faint);

            AddStagedPrefRow(layout, UpscalePage.PrefEnvPrompts, "游戏内按钮图标",
                "LARP 官方开关：auto = 按所连接的手柄；keys = 键盘按键图标；xbox / playstation = 强制主机图标。" +
                "想让图标跟着手上的设备变，前提是键盘输入真的进了游戏。",
                new[] { "", "auto", "keys", "xbox", "playstation" },
                new[]
                {
                    "不设置（LARP 自己决定）",
                    "自动（按所连接的手柄）",
                    "键盘按键",
                    "Xbox",
                    "PlayStation"
                },
                true, null);

            AddStagedPrefRow(layout, UpscalePage.PrefEnvMapMouse, "地图鼠标钩子",
                "LARP 会在启动时往游戏里装一组「地图鼠标」钩子（进地图后左键 = A、拖动平移、滚轮缩放、右键 = B）。" +
                "如果键盘/鼠标在主界面就失灵，把它关掉（0）可以排掉这一层。",
                new[] { "", "1", "0" },
                new[] { "不设置（LARP 自己决定）", "开（1）", "关（0）" },
                true, null);

            layout.Note("这四项都是启动时写进环境变量，改完要重开游戏才生效。", Theme.Faint);
            Stack.AddCard(input, layout.Y);
        }

        private void StageInput(string value)
        {
            Stage(UpscalePage.PrefEnvControls, "兼容层输入设备",
                Win.Prefs.Get(UpscalePage.PrefEnvControls) ?? string.Empty, value,
                v => Win.Prefs.Set(UpscalePage.PrefEnvControls, v ?? string.Empty));
            Win.SetStatus("输入方式已改成「" + value + "」，点「保存改动」才写进配置。");
            Rebuild();
        }

        // ------------------------------------------------------------------ 按键冲突检查

        private void BuildConflictCard()
        {
            var card = new SlateCard("按键冲突检查", "shield");
            var layout = new CardLayout(card);

            layout.Note("检查两件事：同一个键绑到了两个以上的动作；以及某个动作绑到了内核菜单 / 修改器菜单的呼出键上，" +
                        "那样按下去会先被菜单吃掉。", Theme.Subtext);

            layout.StartButtons();
            var scan = layout.Button("检查按键冲突", ButtonKind.Primary, "search", 150, 32);
            layout.EndButtons();
            scan.Click += (s, e) =>
            {
                _scanned = true;
                _conflicts = ScanConflicts();
                Rebuild();
            };

            if (!_scanned)
            {
                layout.Note("还没检查。点上面的按钮。", Theme.Faint);
                Stack.AddCard(card, layout.Y);
                return;
            }

            if (_conflicts == null || _conflicts.Count == 0)
            {
                layout.Value("没有发现冲突。", Theme.Good, Theme.Ui, 24);
                layout.Note("按键文件和内核菜单 / 修改器菜单的呼出键没有抢键。", Theme.Subtext);
                Stack.AddCard(card, layout.Y);
                return;
            }

            layout.Value("发现 " + _conflicts.Count + " 处冲突。", Theme.Amber, Theme.Ui, 24);

            foreach (Conflict c in _conflicts)
            {
                layout.Text(c.Kind + "：" + c.Key, layout.X, layout.Y, layout.W, Theme.Px(20), Theme.Ink, Theme.Ui);
                int h = Theme.MeasureHeight(c.Detail, Theme.Small, layout.W);
                layout.Text(c.Detail, layout.X, layout.Y + Theme.Px(21), layout.W, h, Theme.Dim, Theme.Small);
                layout.Y += Theme.Px(21) + h + Theme.Px(4);

                if (!string.IsNullOrEmpty(c.BindingKey) && !string.IsNullOrEmpty(c.Suggestion))
                {
                    layout.StartButtons();
                    var fix = layout.Button("把「" + c.BindingLabel + "」改成 " + c.Suggestion, ButtonKind.Secondary, "edit", 0, 30);
                    layout.EndButtons();
                    Conflict captured = c;
                    fix.Click += (s, e) =>
                    {
                        StageBinding(captured.BindingKey, captured.BindingLabel, captured.Suggestion);
                        Win.SetStatus("已把「" + captured.BindingLabel + "」改成 " + captured.Suggestion + "，点「保存改动」才写进文件。");
                        _conflicts = ScanConflicts();
                        Rebuild();
                    };
                }
                layout.Gap(6);
            }

            layout.Note("改完再点一次「检查按键冲突」确认。", Theme.Faint);
            Stack.AddCard(card, layout.Y);
        }

        /// <summary>两个动作的生效场景有没有重叠。只有重叠时抢同一个键才算冲突。</summary>
        private static bool ContextsOverlap(string a, string b)
        {
            string[] x = (a ?? "any").Split('+');
            string[] y = (b ?? "any").Split('+');
            foreach (string p in x)
                foreach (string q in y)
                    if (p == "any" || q == "any" || p == q) return true;
            return false;
        }

        private static string ContextName(string ctx)
        {
            switch (ctx)
            {
                case "foot": return "步行";
                case "vehicle": return "载具";
                case "flight": return "飞行";
                case "foot+vehicle": return "步行 / 载具";
                default: return "任何时候";
            }
        }

        /// <summary>扫一遍按键文件，找出真正会互相抢的绑定和占用菜单呼出键的绑定。</summary>
        private List<Conflict> ScanConflicts()
        {
            var result = new List<Conflict>();

            string path = FilePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return result;

            IniFile ini = IniFile.Load(path);
            var rows = new List<KeyValuePair<string, string>>();
            if (IsLarpFamily)
            {
                foreach (Binding b in Bindings)
                {
                    if (!b.IsKey) continue;
                    string value = ini.GetLast(null, b.Key);
                    if (string.IsNullOrEmpty(value)) continue;
                    rows.Add(new KeyValuePair<string, string>(b.Key, value));
                }
            }
            else
            {
                foreach (IniEntry e in ini.Entries())
                {
                    if (!string.IsNullOrEmpty(e.Section)) continue;
                    rows.Add(new KeyValuePair<string, string>(e.Key, e.Value));
                }
            }

            // ---- 动作 → 它用到的键（同一动作绑多个键是允许的）
            var used = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> row in rows)
            {
                foreach (string raw in (row.Value ?? string.Empty).Split(','))
                {
                    string key = raw.Trim();
                    if (key.Length == 0 || string.Equals(key, "none", StringComparison.OrdinalIgnoreCase)) continue;
                    List<string> list;
                    if (!used.TryGetValue(key, out list)) { list = new List<string>(); used[key] = list; }
                    if (!list.Contains(row.Key)) list.Add(row.Key);
                }
            }

            // ---- 菜单呼出键：内核自己的、WorldSmith 的、Menyoo 的、LARP 性能面板的、XeSS 外挂菜单的
            var reserved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> item in CollectReservedKeys())
            {
                if (string.IsNullOrEmpty(item.Key)) continue;
                if (!reserved.ContainsKey(item.Key)) reserved[item.Key] = item.Value;
            }

            // ---- 重复绑定：只算生效场景重叠的那几对
            foreach (KeyValuePair<string, List<string>> kv in used)
            {
                if (kv.Value.Count < 2) continue;
                var clashing = new List<string>();
                for (int i = 0; i < kv.Value.Count; i++)
                    for (int j = i + 1; j < kv.Value.Count; j++)
                        if (ContextsOverlap(CtxOf(kv.Value[i]), CtxOf(kv.Value[j])))
                        {
                            if (!clashing.Contains(kv.Value[i])) clashing.Add(kv.Value[i]);
                            if (!clashing.Contains(kv.Value[j])) clashing.Add(kv.Value[j]);
                        }
                if (clashing.Count < 2) continue;

                var names = new List<string>();
                foreach (string key in clashing) names.Add(LabelOf(key));
                string victim = clashing[clashing.Count - 1];
                result.Add(new Conflict
                {
                    Key = kv.Key,
                    Kind = "重复绑定",
                    Detail = "「" + string.Join("」、「", names.ToArray()) + "」在同一个场景下都绑在 " + kv.Key +
                             " 上（" + ContextName(CtxOf(victim)) + "），只有最后生效的那个动作会响应。",
                    BindingKey = victim,
                    BindingLabel = LabelOf(victim),
                    Suggestion = SuggestFree(used, reserved, kv.Key)
                });
            }

            // ---- 占用菜单呼出键
            foreach (KeyValuePair<string, List<string>> kv in used)
            {
                string owner;
                if (!reserved.TryGetValue(kv.Key, out owner)) continue;
                foreach (string actionKey in kv.Value)
                {
                    result.Add(new Conflict
                    {
                        Key = kv.Key,
                        Kind = "占用菜单呼出键",
                        Detail = kv.Key + " 是「" + owner + "」的呼出键；「" + LabelOf(actionKey) + "」也绑在它上面，按下去会先被菜单吃掉。" +
                                 "如果不打算用那个菜单，把它关掉这个冲突就没了；否则把这一项换个键。",
                        BindingKey = actionKey,
                        BindingLabel = LabelOf(actionKey),
                        Suggestion = SuggestFree(used, reserved, kv.Key)
                    });
                }
            }

            return result;
        }

        /// <summary>XeSS 外挂解锁器的菜单键有没有和游戏按键撞上（「自动」档靠它决定关不关）。</summary>
        internal static bool MfgKeyClashes(MainWindow win, string coreId)
        {
            try
            {
                foreach (Conflict c in ScanFor(win, coreId))
                {
                    if (c.Kind != "占用菜单呼出键" || c.Detail == null) continue;
                    if (c.Detail.IndexOf("XeSS 外挂解锁器菜单", StringComparison.Ordinal) >= 0) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        private static string CtxOf(string bindingKey)
        {
            foreach (Binding b in Bindings)
                if (string.Equals(b.Key, bindingKey, StringComparison.OrdinalIgnoreCase)) return b.Ctx;
            return "any";
        }

        private string LabelOf(string bindingKey)
        {
            foreach (Binding b in Bindings)
                if (string.Equals(b.Key, bindingKey, StringComparison.OrdinalIgnoreCase)) return b.Label;
            return bindingKey;
        }

        private static string SuggestFree(Dictionary<string, List<string>> used,
                                          Dictionary<string, string> reserved, string avoid)
        {
            foreach (string candidate in SuggestPool)
            {
                if (string.Equals(candidate, avoid, StringComparison.OrdinalIgnoreCase)) continue;
                if (used.ContainsKey(candidate)) continue;
                if (reserved.ContainsKey(candidate)) continue;
                return candidate;
            }
            return null;
        }

        /// <summary>所有会抢键的菜单呼出键：键 → 是谁的。</summary>
        private List<KeyValuePair<string, string>> CollectReservedKeys()
        {
            var list = new List<KeyValuePair<string, string>>();

            CoreFamily family = CoreKnowledge.FindByBuiltIn(CoreId);
            if (family != null && !string.IsNullOrEmpty(family.MenuKey))
            {
                foreach (Match m in Regex.Matches(family.MenuKey, @"F\d{1,2}"))
                    list.Add(new KeyValuePair<string, string>(m.Value, family.Title + " 菜单"));
            }
            else if (IsLarpFamily)
            {
                list.Add(new KeyValuePair<string, string>("F10", "LARP 菜单"));
            }

            if (IsLarpFamily)
            {
                list.Add(new KeyValuePair<string, string>("F9", "LARP 性能面板"));
            }

            // XeSS 外挂解锁器的菜单键从它自己的配置文件里读，不再写死成 Backspace。
            // 「自动」档就是靠这里报出来的冲突决定关不关，所以除了「关闭」都要列出来。
            if (MfgUnlocker.NormalizeMode(Win.Prefs.Get(UpscalePage.PrefEnvMfgUnlocker)) != MfgUnlocker.ModeOff)
            {
                try
                {
                    MfgUnlocker.Mount mount = MfgUnlocker.Probe(Win.Paths, CoreId);
                    if (mount != null && mount.HasUnlocker)
                        list.Add(new KeyValuePair<string, string>(MfgUnlocker.KeyName(mount.ToggleKey), "XeSS 外挂解锁器菜单"));
                }
                catch (Exception)
                {
                    // 读不到就当作没挂
                }
            }

            try
            {
                WorldSmithState ws = WorldSmith.Probe(Win.Paths);
                if (ws != null && (ws.Installed || ws.Disabled) && !string.IsNullOrEmpty(ws.MenuKeyRaw))
                {
                    string label = WorldSmith.KeyLabel(ws.MenuKeyRaw);
                    if (!string.IsNullOrEmpty(label))
                        list.Add(new KeyValuePair<string, string>(label, "WorldSmith 菜单"));
                }
            }
            catch (Exception)
            {
                // 读不到就当作没装
            }

            try
            {
                string config = Path.Combine(Win.Paths.MenyooStuff, "menyooConfig.ini");
                if (File.Exists(config))
                {
                    IniFile ini = IniFile.Load(config);
                    string raw = ini.Get("controls", "open_key");
                    int code;
                    if (!string.IsNullOrEmpty(raw) && int.TryParse(raw, out code) && code >= 112 && code <= 123)
                        list.Add(new KeyValuePair<string, string>("F" + (code - 111), "Menyoo 菜单"));
                }
            }
            catch (Exception)
            {
                // 读不到就当作没装
            }

            return list;
        }

        // ------------------------------------------------------------------ 按键方案（LARP 系）

        private void BuildProfileCard()
        {
            var file = new SlateCard("按键方案", "terminal");
            var layout = new CardLayout(file);
            _fileValue = layout.Value(string.Empty, Theme.Ink, Theme.Small, 64);
            _fileValue.TextAlign = ContentAlignment.TopLeft;

            IniFile ini = IniFile.Load(FilePath);
            bool exists = File.Exists(FilePath);
            string profile = ini.GetLast(null, "profile", exists ? "custom" : "modern");

            layout.Text("按键方案", layout.X, layout.Y + Theme.Px(3), Theme.Px(110), Theme.Px(24), Theme.Dim, Theme.Small);
            SlateCombo profileCombo = StagedCombo("ctl:profile", "按键方案",
                new[] { "modern", "classic", "custom" },
                new[] { "现代 PC（内置默认）", "经典 PC", "自定义（保留当前绑定）" },
                profile, v => WriteIni("profile", v), true, 240);
            layout.Put(profileCombo, layout.X + Theme.Px(118), layout.Y, Theme.Px(240), Theme.Px(30));
            layout.Gap(38);

            layout.Text("启用自定义按键", layout.X, layout.Y + Theme.Px(3), Theme.Px(130), Theme.Px(24), Theme.Dim, Theme.Small);
            SlateSwitch enabled = StagedSwitch("ctl:enabled", "启用自定义按键",
                ini.GetLast(null, "enabled", "1") != "0" ? "1" : "0", v => WriteIni("enabled", v));
            layout.Put(enabled, layout.X + Theme.Px(136), layout.Y, Theme.Px(40), Theme.Px(26));
            layout.Gap(34);

            layout.Text("键盘驾驶", layout.X, layout.Y + Theme.Px(3), Theme.Px(130), Theme.Px(24), Theme.Dim, Theme.Small);
            SlateSwitch driving = StagedSwitch("ctl:keyboard_driving", "键盘驾驶",
                ini.GetLast(null, "keyboard_driving", "0") == "1" ? "1" : "0", v => WriteIni("keyboard_driving", v));
            layout.Put(driving, layout.X + Theme.Px(136), layout.Y, Theme.Px(40), Theme.Px(26));
            layout.Gap(34);
            layout.Note("打开后：开车时 W / S 是油门 / 刹车，Shift / Ctrl 是重心，鼠标左右键是 LB / RB。", Theme.Faint);

            layout.Text("载具镜头自动回正", layout.X, layout.Y + Theme.Px(3), Theme.Px(130), Theme.Px(24), Theme.Dim, Theme.Small);
            SlateSwitch autoCenter = StagedSwitch("ctl:vehicle_auto_center", "载具镜头自动回正",
                ini.GetLast(null, "vehicle_auto_center", "1") == "1" ? "1" : "0", v => WriteIni("vehicle_auto_center", v));
            layout.Put(autoCenter, layout.X + Theme.Px(136), layout.Y, Theme.Px(40), Theme.Px(26));
            layout.Gap(34);
            layout.Note("关闭后载具镜头停在你松开的位置，不会自己回正。", Theme.Faint);
            layout.Gap(6);

            layout.StartButtons();
            var openFile = layout.Button("打开按键文件", ButtonKind.Ghost, "book", 150, 32);
            var openExample = layout.Button("打开示例文件", ButtonKind.Ghost, "book", 136, 32);
            var openFolder = layout.Button("打开所在文件夹", ButtonKind.Ghost, "folder", 150, 32);
            var reset = layout.Button("恢复内置默认", ButtonKind.Danger, "trash", 138, 32);
            layout.EndButtons();
            layout.Note("「恢复内置默认」会立刻把按键文件备份到 backups 后删除，游戏会回到内置按键方案。", Theme.Faint);
            Stack.AddCard(file, layout.Y);

            openFile.Click += (s, e) => Win.OpenFile(FilePath);
            openExample.Click += (s, e) => Win.OpenFile(ExamplePath);
            openFolder.Click += (s, e) => Win.OpenFolder(Path.GetDirectoryName(FilePath) ?? Win.Paths.LarpRoot);
            reset.Click += (s, e) => ResetToDefault();

            Refresh();
        }

        // ------------------------------------------------------------------ 分组与说明

        private void BuildFilterCard()
        {
            var groups = new List<string> { "全部" };
            foreach (Binding binding in Bindings)
            {
                if (!groups.Contains(binding.Group)) groups.Add(binding.Group);
            }
            if (!groups.Contains(_group)) _group = "全部";

            var filter = new SlateCard("分组", "list");
            var layout = new CardLayout(filter);
            layout.Text("只看", layout.X, layout.Y + Theme.Px(3), Theme.Px(60), Theme.Px(24), Theme.Dim, Theme.Small);
            _groupCombo = new SlateCombo();
            _groupCombo.SetItems(groups.ToArray(), Math.Max(0, groups.IndexOf(_group)));
            layout.Put(_groupCombo, layout.X + Theme.Px(66), layout.Y, Theme.Px(240), Theme.Px(30));
            layout.Gap(38);
            _summary = layout.Value(string.Empty, Theme.Subtext, Theme.Small, 44);
            _summary.TextAlign = ContentAlignment.TopLeft;
            layout.Note("键位写法：字母直接写（W、SPACE、ENTER、TAB、UP…），鼠标键写 MOUSE1（左键）到 MOUSE5，" +
                        "小键盘写 NUM0–NUM9 / NUMADD / NUMSUBTRACT（需要开着 NumLock）。一个动作可以绑多个键，用逗号隔开；" +
                        "写 none 表示不绑定。\r\n" +
                        "同一个键在文件里写了两遍时游戏取最后一行，这一页也读写最后一行。", Theme.Faint);
            Stack.AddCard(filter, layout.Y);

            _groupCombo.SelectedIndexChanged += (s, e) =>
            {
                int index = _groupCombo.SelectedIndex;
                if (index < 0 || index >= groups.Count) return;
                _group = groups[index];
                Rebuild();
            };
        }

        // ------------------------------------------------------------------ 绑定

        private void BuildBindingCards()
        {
            var groups = new List<string> { "全部" };
            foreach (Binding binding in Bindings)
            {
                if (!groups.Contains(binding.Group)) groups.Add(binding.Group);
            }

            IniFile ini = IniFile.Load(FilePath);
            foreach (string group in groups)
            {
                if (group == "全部") continue;
                if (_group != "全部" && _group != group) continue;

                List<Binding> items = Bindings.Where(b => b.Group == group).ToList();
                if (items.Count == 0) continue;

                var card = new SlateCard(group, null);
                var layout = new CardLayout(card);
                foreach (Binding binding in items) AddRow(layout, ini, binding);
                Stack.AddCard(card, layout.Y);
            }
        }

        private void AddRow(CardLayout layout, IniFile ini, Binding binding)
        {
            int fieldWidth = Theme.Px(230);
            int captionWidth = layout.W - fieldWidth - Theme.Px(18);

            layout.Text(binding.Label, layout.X, layout.Y, captionWidth - Theme.Px(150), Theme.Px(20), Theme.Ink, Theme.Ui);
            layout.Text(binding.Key, layout.X + captionWidth - Theme.Px(146), layout.Y + Theme.Px(3),
                Theme.Px(146), Theme.Px(18), Theme.Faint, Theme.Tiny);

            string about = binding.About;
            int aboutHeight = 0;
            if (about.Length > 0)
            {
                aboutHeight = Theme.MeasureHeight(about, Theme.Small, captionWidth);
                layout.Text(about, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);
            }

            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));

            string key = binding.Key;
            SlateField field = StagedField("ctl:" + key, binding.Label, ini.GetLast(null, key, string.Empty),
                value => WriteIni(key, value), true, 230);
            field.SetBounds(layout.X + captionWidth + Theme.Px(18), layout.Y + Math.Max(0, (rowHeight - Theme.Px(30)) / 2),
                fieldWidth, Theme.Px(30));
            layout.Card.Controls.Add(field);

            layout.Y += rowHeight + Theme.Px(12);
        }

        // ------------------------------------------------------------------ 其它内核：直接列文件里的键

        private void BuildRawFileCard()
        {
            var card = new SlateCard("这个内核的按键文件", "terminal");
            var layout = new CardLayout(card);
            _fileValue = layout.Value(string.Empty, Theme.Ink, Theme.Small, 64);
            _fileValue.TextAlign = ContentAlignment.TopLeft;

            string path = FilePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                layout.Note("这个内核目录里没有 bindings.ini。它要么用内置键位，要么要在它自己的游戏内菜单里改。", Theme.Accent);
                layout.StartButtons();
                var openFolder = layout.Button("打开内核目录", ButtonKind.Ghost, "folder", 150, 32);
                layout.EndButtons();
                openFolder.Click += (s, e) =>
                {
                    InstalledCore c = Core;
                    if (c != null && Directory.Exists(c.Root)) Win.OpenFolder(c.Root);
                };
                Stack.AddCard(card, layout.Y);
                Refresh();
                return;
            }

            layout.Note("启动器不认识这个内核的键名，所以直接按文件里的原样列出来：左边是键名，右边是值。", Theme.Subtext);

            IniFile ini = IniFile.Load(path);
            var rows = new List<IniEntry>();
            foreach (IniEntry e in ini.Entries())
            {
                if (!string.IsNullOrEmpty(e.Section)) continue;
                rows.Add(e);
            }

            if (rows.Count == 0)
            {
                layout.Note("文件里没有可编辑的键。", Theme.Faint);
                Stack.AddCard(card, layout.Y);
                Refresh();
                return;
            }

            int fieldWidth = Theme.Px(260);
            int captionWidth = layout.W - fieldWidth - Theme.Px(18);
            foreach (IniEntry entry in rows)
            {
                layout.Text(entry.Key, layout.X, layout.Y + Theme.Px(3), captionWidth, Theme.Px(20), Theme.Ink, Theme.Ui);
                string key = entry.Key;
                SlateField field = StagedField("ctl:" + key, key, entry.Value ?? string.Empty,
                    value => WriteIni(key, value), true, 260);
                field.SetBounds(layout.X + captionWidth + Theme.Px(18), layout.Y, fieldWidth, Theme.Px(30));
                layout.Card.Controls.Add(field);
                layout.Y += Theme.Px(38);
            }

            layout.StartButtons();
            var openFile = layout.Button("打开按键文件", ButtonKind.Ghost, "book", 150, 32);
            var openDir = layout.Button("打开所在文件夹", ButtonKind.Ghost, "folder", 150, 32);
            layout.EndButtons();
            openFile.Click += (s, e) => Win.OpenFile(FilePath);
            openDir.Click += (s, e) => Win.OpenFolder(Path.GetDirectoryName(FilePath));

            Stack.AddCard(card, layout.Y);
            Refresh();
        }

        // ------------------------------------------------------------------ 写盘

        private void WriteIni(string key, string value)
        {
            string path = FilePath;
            if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("这个内核没有按键文件。");
            IniFile file = IniFile.Load(path);
            if (string.IsNullOrEmpty(value)) file.RemoveLast(null, key);
            else file.SetLast(null, key, value);
            file.Save();
        }

        private void StageBinding(string bindingKey, string label, string value)
        {
            string path = FilePath;
            string current = string.Empty;
            try
            {
                if (!string.IsNullOrEmpty(path)) current = IniFile.Load(path).GetLast(null, bindingKey, string.Empty);
            }
            catch (Exception)
            {
                // 读不到就当作空
            }
            Stage("ctl:" + bindingKey, label, current, value, v => WriteIni(bindingKey, v));
        }

        private void ResetToDefault()
        {
            if (SlateDialog.Confirm(this.Root, "恢复内置默认",
                    "会先把按键文件备份到 backups，然后删除它，游戏会回到内置按键方案。\r\n" +
                    "这一页上还没保存的改动也会一起丢掉。",
                    "备份并删除", "取消", true) != DialogResult.Yes) return;

            try
            {
                string path = FilePath;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    string backupDir = Path.Combine(Win.Paths.BackupsRoot, "controls", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                    Fs.EnsureDir(backupDir);
                    File.Copy(path, Path.Combine(backupDir, Path.GetFileName(path)), true);
                    File.Delete(path);
                }
                Win.SetStatus("已恢复内置默认按键（旧文件已备份）。");
            }
            catch (Exception ex)
            {
                Win.SetStatus("恢复失败：" + ex.Message);
            }
            Rebuild();
        }

        // ------------------------------------------------------------------ 刷新

        public override void Refresh()
        {
            if (_fileValue == null) return;

            _resolvedPath = null;
            string path = FilePath;
            bool exists = !string.IsNullOrEmpty(path) && File.Exists(path);
            _fileValue.Text = (path ?? "（这个内核没有按键文件）") +
                              (exists ? string.Empty : "（文件还不存在：游戏会先用内置方案，这里改动会新建它）") +
                              (string.IsNullOrEmpty(_resolveNote) ? string.Empty : "\r\n" + _resolveNote);
            _fileValue.ForeColor = exists ? Theme.Ink : Theme.Accent;

            if (_summary == null || !IsLarpFamily) return;

            IniFile ini = IniFile.Load(path);
            int bound = 0;
            int duplicated = 0;
            foreach (Binding binding in Bindings)
            {
                string value = ini.GetLast(null, binding.Key);
                if (binding.IsKey && !string.IsNullOrEmpty(value) && value != "none") bound++;
                if (ini.CountKeys(null, binding.Key) > 1) duplicated++;
            }
            _duplicateKeys = duplicated;

            int keyTotal = 0;
            foreach (Binding binding in Bindings) if (binding.IsKey) keyTotal++;

            _summary.Text = "已绑定 " + bound + " / " + keyTotal + " 个按键" +
                            "　·　当前显示：" + (_group == "全部" ? "全部" : _group) +
                            (_duplicateKeys == 0
                                ? string.Empty
                                : "　·　⚠ 有 " + _duplicateKeys + " 个键在文件里写了两遍：游戏用的是最后一行，这一页也读写最后一行");
        }
    }
}

