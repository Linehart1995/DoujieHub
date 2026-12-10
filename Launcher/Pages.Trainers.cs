using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// Trainer management. Menyoo is only the built-in one: other trainers can be added, switched and
    /// checked for clashes, and every setting that lives in a config file can be edited here.
    /// </summary>
    internal sealed class TrainersPage : PageBase
    {
        private sealed class Cfg
        {
            public string Section;
            public string Key;
            public string Label;
            public string About;
        }

        private static Cfg C(string section, string key, string label, string about = null)
        {
            return new Cfg { Section = section, Key = key, Label = label, About = about };
        }

        private static readonly Cfg[] Config =
        {
            // ---- settings
            C("settings", "open_key", "打开修改器的按键", "默认 118 = F7。"),
            C("settings", "modern_ui", "使用新样式界面", "关掉就是经典的老式文本菜单。"),
            C("settings", "mouse_support", "鼠标支持", "关掉后只能用键盘操作菜单。"),
            C("settings", "category_banners", "显示分类横幅", ""),
            C("settings", "show_previews", "显示预览图", "载具 / 武器 / 人物等条目的预览。"),
            C("settings", "quick_hotkeys", "启用快捷热键", ""),
            C("settings", "centre_title", "标题居中", ""),
            C("settings", "centre_options", "选项居中", ""),
            C("settings", "centre_breaks", "分隔线居中", ""),
            C("settings", "Titlebox_Globe", "标题栏显示地球图标", ""),
            C("settings", "keep_spawned_vehicles", "保留生成的载具", "关掉后离开载具它就会消失。"),
            C("settings", "spawn_inside_vehicle", "生成后直接坐进载具", ""),
            C("settings", "sync_with_config_at_intervals", "定时重新读取本配置", "游戏里改的设置会写回这个文件。"),
            C("settings", "proxy_log_enabled", "记录代理日志", "写 menyoo_proxy.log，排查问题时才需要。"),
            C("settings", "menuPosX", "菜单位置 X", "0 = 居中。"),
            C("settings", "menuPosY", "菜单位置 Y", "0 = 居中。"),

            // ---- audio
            C("audio", "enabled", "启用菜单音效", ""),
            C("audio", "volume", "音效音量", "0–100。"),

            // ---- hud
            C("hud", "display_fps", "显示帧率", ""),
            C("hud", "display_telemetry", "显示性能遥测", ""),
            C("hud", "display_clock", "显示时钟", ""),
            C("hud", "display_analogue_clock", "显示指针时钟", ""),
            C("hud", "clock_24h", "24 小时制", ""),
            C("hud", "display_speedo", "显示速度表", ""),
            C("hud", "speedo_kph", "速度表用 km/h", "关掉是 mph。"),
            C("hud", "display_compass", "显示指南针", ""),
            C("hud", "display_xyzh", "显示坐标", ""),
            C("hud", "cinematic_bars", "电影黑边", ""),
            C("hud", "crosshair_style", "准星样式", "0 = 默认。"),
            C("hud", "show_notifications", "显示通知", ""),
            C("hud", "startup_toast", "启动提示", ""),
            C("hud", "show_instructional", "显示操作提示", ""),
            C("hud", "show_description_bar", "显示底部说明条", ""),
            C("hud", "uptime_badge", "显示运行时长", ""),

            // ---- freecam
            C("freecam", "forward", "自由镜头：前进", ""),
            C("freecam", "backward", "自由镜头：后退", ""),
            C("freecam", "left", "自由镜头：左移", ""),
            C("freecam", "right", "自由镜头：右移", ""),
            C("freecam", "up", "自由镜头：上升", ""),
            C("freecam", "down", "自由镜头：下降", ""),
            C("freecam", "turbo", "自由镜头：加速", ""),
            C("freecam", "toggle", "自由镜头：开关", "None = 不绑定。"),

            // ---- world
            C("world", "disable_all_npcs", "禁用所有 NPC", ""),
            C("world", "disable_all_traffic", "禁用所有交通", ""),
            C("world", "ped_density", "人物密度", "1.00 = 正常。"),
            C("world", "veh_density", "载具密度", "1.00 = 正常。"),
            C("world", "reveal_full_map", "解锁整张地图", ""),

            // ---- weapons
            C("weapons", "gravity_gun_dist", "重力枪距离", ""),
            C("weapons", "gravity_gun_force", "重力枪力度", ""),
            C("weapons", "gravity_gun_include_props", "重力枪可抓道具", ""),
            C("weapons", "car_launch_speed", "载具弹射速度", ""),
            C("weapons", "car_launch_random", "载具弹射随机化", ""),

            // ---- player / vehicle
            C("player", "permanent_skin_enabled", "永久外观", ""),
            C("player", "permanent_skin_hash64", "永久外观哈希", "一般不用手改。"),
            C("vehicle", "disable_clone_key", "禁用克隆按键", ""),

            // ---- gameplay
            C("gameplay", "keep_weapons_on_model_change", "换模型时保留武器", ""),
            C("gameplay", "npc_animal_attack_hotkey", "动物攻击热键", ""),
            C("gameplay", "animal_jump", "动物跳跃", ""),
            C("gameplay", "r3_random_voice", "R3 随机语音", ""),
            C("gameplay", "no_hit_reactions", "无受击反应", "被打中不再出现硬直动作。"),
            C("gameplay", "disable_cinematic_slowmo", "关闭过场慢动作", ""),
            C("gameplay", "block_all_game_input_while_open", "菜单打开时屏蔽游戏输入", "开着时菜单一开，游戏就完全收不到键盘鼠标和手柄输入，很容易误以为是手柄坏了。关掉后菜单开着也能操作游戏。"),
            C("gameplay", "god_keep_dirt_blood", "无敌时保留污渍与血迹", ""),
            C("gameplay", "hold_crouch_prone", "长按蹲下进入匍匐", "按住蹲键约 0.3 秒进入匍匐（Commando）。"),
            C("gameplay", "telekinesis_unarmed_lt", "徒手念力用 LT 触发", ""),
            C("gameplay", "npc_health_mult", "NPC 生命倍率", "1.00 = 原版。"),

            // ---- camera
            C("camera", "freecam_mouse_look", "自由镜头用鼠标转向", ""),
            C("camera", "freecam_mouse_sens", "自由镜头鼠标灵敏度", ""),

            // ---- misc
            C("plugins", "enabled", "启用插件", "对应 menyooStuff\\plugins。"),
            C("controls", "controller_glyphs", "按键图标", "auto = 自动按输入设备。"),
            C("startup_preset", "auto_apply", "启动时自动应用预设", ""),
            C("ui", "language", "界面语言", "zh-CN = 简体中文。"),
            C("coop", "player_name", "联机昵称", ""),
            C("coop", "port", "联机端口", ""),
            C("coop", "last_peer", "上次连接的节点", "形如 [::1]:7788，加入房间后会自动回填。"),
            C("coop", "relay_addr", "中继服务器地址", "直连打不通时走这个中继，默认 127.0.0.1:27019。"),
            C("coop", "auto_tp_host", "加入后自动传送到房主", ""),
            C("coop", "friendly_fire", "友军伤害（真实 PvP）", "开启后好友之间可以互相造成伤害。"),
            C("coop", "story_sync", "剧情模式同步", "同步房主的剧情任务状态。"),
            C("coop", "show_compass", "显示好友罗盘指针", "屏幕外好友的方向指示。"),
            C("coop", "show_chat", "显示游戏内聊天", "按 T 打开聊天。")
        };

        private static readonly string[] SectionTitles =
        {
            "settings", "audio", "hud", "freecam", "world", "weapons", "gameplay", "camera",
            "player", "vehicle", "plugins", "controls", "startup_preset", "ui", "coop"
        };

        private static readonly Dictionary<string, string> SectionNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "settings", "界面与菜单" },
            { "audio", "音效" },
            { "hud", "屏幕信息（HUD）" },
            { "freecam", "自由镜头按键" },
            { "world", "世界" },
            { "weapons", "武器与重力枪" },
            { "gameplay", "玩法" },
            { "camera", "镜头" },
            { "player", "玩家" },
            { "vehicle", "载具" },
            { "plugins", "插件" },
            { "controls", "输入设备" },
            { "startup_preset", "启动预设" },
            { "ui", "语言" },
            { "coop", "联机" }
        };

        private Label _menyooValue;
        private Label _configValue;
        private Label _scriptsValue;
        private Label _langValue;
        private Label _langReport;

        /// <summary>自检只跑一次：页面被重建时不要再起一个定时器（否则会装两遍 Menyoo）。</summary>
        private static bool _autotestStarted;
        private Label _clashValue;
        private Label _wsValue;
        private Label _wsUpdate;
        private string _wsAssetUrl;
        private string _wsAssetSha;
        private string _wsLatestTag;
        private SlateCard _wsCard;
        private Label _menyooUpdate;
        private string _menyooAssetUrl;
        private string _menyooAssetSha;
        private string _menyooAssetName;
        private string _menyooLatestTag;
        private CardLayout _wsLayout;
        private Panel _trainerList;
        private Panel _scriptList;
        private SlateCard _trainerCard;
        private SlateCard _scriptCard;
        private SlateCard _clashCard;
        private CardLayout _trainerLayout;
        private CardLayout _scriptLayout;
        private CardLayout _clashLayout;
        private List<Control> _trainerTail;
        private List<int> _trainerTailTops;
        private List<Control> _scriptTail;
        private List<int> _scriptTailTops;

        public TrainersPage(MainWindow win) : base(win)
        {
        }

        private string ConfigPath => Path.Combine(Win.Paths.MenyooStuff, "menyooConfig.ini");

        private string ScriptsDir => Path.Combine(Win.Paths.MenyooStuff, "scripts");

        private string PluginsDir => Path.Combine(Win.Paths.MenyooStuff, "plugins");

        private string TrainersIni => Path.Combine(Win.Paths.StateRoot, "trainers.ini");

        protected override void BuildContent()
        {
            Watch(Win.Paths.MenyooRoot);
            Watch(Win.Paths.MenyooStuff);
            Watch(ScriptsDir);
            Watch(PluginsDir);
            Watch(ConfigPath);
            AddHeader("内置修改器",
                "两个内置修改器的启用状态与更新在这里管；删除到「模组管理」里做（删除会自动备份）。\r\n" +
                "下面列出的都是写回配置文件、进游戏就生效的项目。");

            // ---------------- menyoo（跟 WorldSmith 同一套：状态 + 更新 + 停用）
            var my = new SlateCard("Menyoo Trainer DX12", "gamepad");
            var layout = new CardLayout(my);
            _menyooValue = layout.Value("", Theme.Ink, Theme.Small, 22);
            _menyooUpdate = layout.Block("", Theme.Subtext, Theme.Small, 10);
            layout.StartButtons();
            var myCheck = layout.Button("检查更新", ButtonKind.Secondary, "refresh", 118, 32);
            var myInstall = layout.Button("下载并更新", ButtonKind.Secondary, "download", 132, 32);
            var myToggle = layout.Button("停用 / 启用", ButtonKind.Ghost, "swap", 122, 32);
            layout.EndButtons();
            layout.StartButtons();
            var myMods = layout.Button("打开 mods 目录", ButtonKind.Ghost, "folder", 148, 32);
            var myConfig = layout.Button("打开设置文件", ButtonKind.Ghost, "book", 138, 32);
            var myLog = layout.Button("打开日志", ButtonKind.Ghost, "terminal", 118, 32);
            var myPage = layout.Button("项目主页", ButtonKind.Ghost, "external", 118, 32);
            var myMirror = layout.Button("镜像页", ButtonKind.Ghost, "external", 96, 32);
            layout.EndButtons();
            layout.Note("Menyoo 是 mods 目录里的模组（MenyooDX12.dll + menyooStuff），各内核的 mods 目录联接到同一个库。" +
                        "更新会先备份旧的到 backups\\menyoo，并保留你自己的 menyooConfig.ini。删除去「模组管理」做。", Theme.Faint);
            UiTiming.Mark("训练器页：第 2 段结束");
            Stack.AddCard(my, layout.Y);

            myCheck.Click += (s, e) => CheckMenyooUpdate();
            myInstall.Click += (s, e) => UpdateMenyooFromUpstream();
            myToggle.Click += (s, e) => ToggleMenyoo();
            myMods.Click += (s, e) => Win.OpenFolder(Win.Paths.ModLibraryRoot);
            myConfig.Click += (s, e) => Win.OpenFile(ConfigPath);
            myLog.Click += (s, e) => Win.OpenFolder(Win.Paths.MenyooStuff);
            myPage.Click += (s, e) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(MenyooUpdate.UpstreamPage) { UseShellExecute = true }); }
                catch (Exception ex) { Win.SetStatus("打不开项目主页：" + ex.Message); }
            };
            myMirror.Click += (s, e) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(MenyooUpdate.MirrorPage) { UseShellExecute = true }); }
                catch (Exception ex) { Win.SetStatus("打不开镜像页：" + ex.Message); }
            };

            // ---------------- worldsmith
            var ws = new SlateCard("WorldSmith Trainer VI", "gpu");
            layout = new CardLayout(ws);
            _wsValue = layout.Value("", Theme.Ink, Theme.Small, 22);
            _wsUpdate = layout.Block("", Theme.Subtext, Theme.Small, 10);
            layout.StartButtons();
            var wsCheck = layout.Button("检查更新", ButtonKind.Secondary, "refresh", 118, 32);
            var wsInstall = layout.Button("下载并更新", ButtonKind.Secondary, "download", 132, 32);
            var wsToggle = layout.Button("停用 / 启用", ButtonKind.Ghost, "swap", 122, 32);
            layout.EndButtons();
            layout.StartButtons();
            var wsMods = layout.Button("打开 mods 目录", ButtonKind.Ghost, "folder", 148, 32);
            var wsSettings = layout.Button("打开设置文件", ButtonKind.Ghost, "book", 138, 32);
            var wsLog = layout.Button("打开日志", ButtonKind.Ghost, "terminal", 118, 32);
            var wsPage = layout.Button("项目主页", ButtonKind.Ghost, "external", 118, 32);
            layout.EndButtons();
            layout.Note("WorldSmith 是 mods 目录里的 DLL（不是 dxgi 代理），所以能和 Menyoo 共存；它只用游戏自己的脚本命令，不改游戏代码。" +
                        "更新会先备份旧的 worldsmith.dll 到 backups。", Theme.Faint);
            UiTiming.Mark("训练器页：第 3 段结束");
            Stack.AddCard(ws, layout.Y);
            _wsCard = ws;
            _wsLayout = layout;

            wsCheck.Click += (s, e) => CheckWorldSmithUpdate();
            wsInstall.Click += (s, e) => UpdateWorldSmith();
            wsToggle.Click += (s, e) => ToggleWorldSmith();
            wsMods.Click += (s, e) => Win.OpenFolder(Win.Paths.ModsDir);
            wsSettings.Click += (s, e) => Win.OpenFile(WorldSmith.Probe(Win.Paths).SettingsPath);
            wsLog.Click += (s, e) => Win.OpenFile(WorldSmith.Probe(Win.Paths).LogPath);
            wsPage.Click += (s, e) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(WorldSmith.ProjectUrl) { UseShellExecute = true }); }
                catch (Exception ex) { Win.SetStatus("打不开项目主页：" + ex.Message); }
            };
            myMirror.Click += (s, e) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(MenyooUpdate.MirrorPage) { UseShellExecute = true }); }
                catch (Exception ex) { Win.SetStatus("打不开镜像页：" + ex.Message); }
            };


            // ---------------- worldsmith settings
            var wsCfg = new SlateCard("WorldSmith 设置（写回 settings.txt）", "gear");
            layout = new CardLayout(wsCfg);
            layout.Note("菜单呼出键就在这张卡下面改：找到「打开菜单的键」，在下拉里选一个 F 键即可，" +
                         "写回 %LOCALAPPDATA%\\worldsmith\\settings.txt 的 key_open（文件里存的是十六进制的虚拟键码，F8 = 77，F12 = 7b）。", Theme.Subtext);
            layout.Note("为什么默认不用 F8：F8 已经被 LARP 自己的「镜头自动回中」占用（日志里是 " +
                         "camera auto-center cycled (F8)），WorldSmith 抢不到这个键，所以按 F8 永远呼不出菜单。" +
                         "现在默认是 F4（73）。F6 = 执行动作、F5 = 第一人称，都没被占用。", Theme.Accent);
            layout.Note("手柄开菜单默认是 RB + 十字键左；新版 WorldSmith 可以在游戏里 Menu > Keys 换组合键。", Theme.Faint);
            BuildWorldSmithSettings(layout);
            layout.StartButtons();
            var wsReload = layout.Button("重新读取", ButtonKind.Ghost, "refresh", 110, 32);
            var wsOpenRaw = layout.Button("打开设置文件", ButtonKind.Ghost, "book", 138, 32);
            layout.EndButtons();
            UiTiming.Mark("训练器页：第 8 段结束");
            Stack.AddCard(wsCfg, layout.Y);

            wsReload.Click += (s, e) => Rebuild();
            wsOpenRaw.Click += (s, e) => Win.OpenFile(WorldSmith.Probe(Win.Paths).SettingsPath);

            // ---------------- config editor
            var config = new SlateCard("Menyoo 配置（写回 menyooConfig.ini）", "gear");
            layout = new CardLayout(config);
            _configValue = layout.Value("", Theme.Subtext, Theme.Small, 22);
            layout.Note("这里改的和游戏里改的是同一份文件。颜色与字体（[colours] / [fonts]）项太多，直接打开配置文件改。", Theme.Faint);
            layout.StartButtons();
            var reloadConfig = layout.Button("重新读取", ButtonKind.Ghost, "refresh", 110, 32);
            var openRaw = layout.Button("打开配置文件", ButtonKind.Ghost, "book", 138, 32);
            layout.EndButtons();
            UiTiming.Mark("训练器页：第 9 段结束");
            Stack.AddCard(config, layout.Y);

            reloadConfig.Click += (s, e) => Rebuild();
            openRaw.Click += (s, e) => Win.OpenFile(ConfigPath);

            IniFile ini = IniFile.Load(ConfigPath);
            foreach (string section in SectionTitles)
            {
                List<Cfg> items = Config.Where(c => string.Equals(c.Section, section, StringComparison.OrdinalIgnoreCase))
                    .Where(c => ini.Get(c.Section, c.Key) != null)
                    .ToList();
                if (items.Count == 0) continue;

                string title;
                if (!SectionNames.TryGetValue(section, out title)) title = section;

                var card = new SlateCard(title, null);
                layout = new CardLayout(card);
                foreach (Cfg item in items) AddConfigRow(layout, ini, item);
                UiTiming.Mark("训练器页：第 10 段结束");
                Stack.AddCard(card, layout.Y);
            }

            // ---------------- official language pack
            var lang = new SlateCard("界面语言与汉化补全", "book");
            layout = new CardLayout(lang);
            _langValue = layout.Block("", Theme.Ink, Theme.Small, 8);
            _langReport = layout.Block("", Theme.Subtext, Theme.Small, 10);
            layout.StartButtons();
            var langZh = layout.Button("简体中文", ButtonKind.Primary, "check", 116, 32);
            var langEn = layout.Button("English", ButtonKind.Secondary, null, 116, 32);
            var openLangDir = layout.Button("打开 languages", ButtonKind.Ghost, "folder", 148, 32);
            var openLangCfg = layout.Button("打开配置文件", ButtonKind.Ghost, "book", 138, 32);
            layout.EndButtons();
            layout.StartButtons();
            var langSup = layout.Button("外挂汉化补全", ButtonKind.Secondary, "layers", 142, 32);
            var langRev = layout.Button("还原官方包", ButtonKind.Ghost, "refresh", 132, 32);
            layout.EndButtons();
            layout.Note("官方语言包只翻了菜单项；页脚提示词（Change / Search / Close …）和一大批开关、结果消息它没有，"
                        + "「外挂汉化补全」会把启动器自带的汉化表合并进去，只补官方缺的键，官方已有的翻译不动。", Theme.Faint);
            layout.Note("游戏内 Settings → Menu Language 改的是同一个设置，Ctrl+F7 可以热重载语言包。", Theme.Faint);
            UiTiming.Mark("训练器页：第 12 段结束");
            Stack.AddCard(lang, layout.Y);

            langZh.Click += (s, e) => ApplyUiLanguage("zh-CN");
            langEn.Click += (s, e) => ApplyUiLanguage("en-US");
            langSup.Click += (s, e) => ApplyLangSupplement();
            langRev.Click += (s, e) => RevertLangSupplement();
            openLangDir.Click += (s, e) => Win.OpenFolder(MenyooUpdate.LanguageDir(Win.Paths));
            openLangCfg.Click += (s, e) => Win.OpenFile(MenyooUpdate.ConfigPath(Win.Paths));

            // ---------------- 手柄呼出组合键
            var pad = new SlateCard("手柄呼出组合键", "layers");
            layout = new CardLayout(pad);
            Label padValue = layout.Block("", Theme.Ink, Theme.Small, 8);
            layout.Note("和游戏里 Settings → Controller Open Combo / Controller Open Preset 改的是同一份配置"
                        + "（menyooConfig.ini 的 [controls] pad_open_combo_enabled / pad_open_combo_mask）。"
                        + "改完进游戏生效；上游默认是 RB + 十字键下。", Theme.Faint);

            void ShowPad()
            {
                bool on = MenyooUpdate.ReadPadComboEnabled(Win.Paths);
                int m = MenyooUpdate.ReadPadComboMask(Win.Paths);
                padValue.Text = "当前：" + (on ? "开启" : "已关掉（只能用键盘 F7 呼出）") +
                                "　·　" + MenyooUpdate.DescribePadMask(m) + "（0x" + m.ToString("X4") + "）";
                CardLayout.Measure(padValue);
            }
            ShowPad();

            layout.StartButtons();
            var padToggle = layout.Button("开关手柄呼出", ButtonKind.Secondary, null, 150, 32);
            var padDefault = layout.Button("恢复默认", ButtonKind.Ghost, "refresh", 120, 32);
            layout.EndButtons();

            int[] padMasks = MenyooUpdate.PadPresetMasks;
            string[] padLabels = MenyooUpdate.PadPresetLabels();
            int padIndex = Array.IndexOf(padMasks, MenyooUpdate.ReadPadComboMask(Win.Paths));
            var padCombo = new SlateCombo();
            padCombo.SetItems(padLabels, padIndex < 0 ? 0 : padIndex);
            padCombo.Width = Theme.Px(300);
            padCombo.Height = Theme.Px(30);
            layout.Put(padCombo, layout.X, layout.Y, padCombo.Width, padCombo.Height);
            layout.Y += Theme.Px(40);
            if (padIndex < 0)
                layout.Note("当前掩码不在上面的预设里（可能是你在游戏里自己绑的）；选一个就会覆盖它。", Theme.Amber);
            layout.Note("这 8 个预设就是游戏里 Settings → Controller Open Preset 的那 8 个（顺序和取值都取自 Menyoo 本体）。"
                        + "对称组合（LB + RB、L3 + R3）两个键先按哪个都行；非对称组合要先按住第一个键再按触发键。"
                        + "想要别的组合请在游戏里 Settings → Rebind Controller Open Combo 绑，启动器会照着读。", Theme.Faint);
            Stack.AddCard(pad, layout.Y);

            padToggle.Click += (s, e) =>
            {
                bool on = !MenyooUpdate.ReadPadComboEnabled(Win.Paths);
                MenyooUpdate.Result r = MenyooUpdate.SetPadCombo(Win.Paths, on,
                    MenyooUpdate.ReadPadComboMask(Win.Paths), Win.AppendLog);
                Win.SetStatus(r.Message);
                ShowPad();
            };
            padDefault.Click += (s, e) =>
            {
                MenyooUpdate.Result r = MenyooUpdate.SetPadCombo(Win.Paths, true, MenyooUpdate.PadPresetMasks[0], Win.AppendLog);
                Win.SetStatus(r.Message);
                ShowPad();
            };
            padCombo.SelectedIndexChanged += (s, e) =>
            {
                int i = padCombo.SelectedIndex;
                if (i < 0 || i >= padMasks.Length) return;
                MenyooUpdate.Result r = MenyooUpdate.SetPadCombo(Win.Paths, true, padMasks[i], Win.AppendLog);
                Win.SetStatus(r.Message);
                ShowPad();
            };
        }

        /// <summary>
        /// Every control of a card that sits below <paramref name="skip"/>, with the tops they were
        /// built at. Anything above the panel (the status line, for one) has to stay where it is.
        /// </summary>
        private static List<Control> CaptureTail(SlateCard card, Control skip, out List<int> tops)
        {
            var tail = new List<Control>();
            tops = new List<int>();
            int from = skip.Bottom;
            foreach (Control c in card.Controls)
            {
                if (ReferenceEquals(c, skip)) continue;
                if (c.Top < from) continue;
                tail.Add(c);
                tops.Add(c.Top);
            }
            return tail;
        }

        /// <summary>
        /// Moves the controls captured by <see cref="CaptureTail"/> so the first one starts at
        /// <paramref name="newTop"/>. Setting CardLayout.Y alone only moves the cursor: the buttons
        /// were already placed, so they stayed on top of the list panel they are supposed to follow.
        /// </summary>
        private static void Reflow(List<Control> tail, List<int> tops, int newTop)
        {
            if (tail == null || tops == null || tail.Count == 0) return;
            int delta = newTop - tops[0];
            if (delta == 0) return;
            for (int i = 0; i < tail.Count; i++) tail[i].Top = tops[i] + delta;
        }

        /// <summary>The lists are filled after the cards were fitted, so the cards have to grow with them.</summary>
        private void Refit()
        {
            if (_trainerLayout != null && _trainerList != null)
            {
                int top = _trainerList.Bottom + Theme.Px(12);
                Reflow(_trainerTail, _trainerTailTops, top);
                _trainerLayout.Y = top;
                _trainerLayout.FitTo(_trainerList);
            }
            if (_scriptLayout != null && _scriptList != null)
            {
                int top = _scriptList.Bottom + Theme.Px(12);
                Reflow(_scriptTail, _scriptTailTops, top);
                _scriptLayout.Y = top;
                _scriptLayout.FitTo(_scriptList);
            }
            if (_clashLayout != null && _clashValue != null)
            {
                _clashLayout.Y = _clashValue.Bottom + Theme.Px(12);
                // CardLayout.Measure already pushed whatever follows the block down and refitted the
                // card; fitting to the cursor alone would cut those controls off again.
                _clashLayout.FitTo(_clashValue);
            }
            Stack.Relayout();
        }

        public override void Refresh()
        {
            if (_menyooValue == null) return;

            RefreshMenyoo();

            _configValue.Text = ConfigPath + (File.Exists(ConfigPath) ? string.Empty : "（文件不存在，先装上 Menyoo）");

            string code = MenyooUpdate.ReadUiLanguage(Win.Paths);
            string langText = "当前界面语言：" +
                              (string.IsNullOrEmpty(code) ? "（配置文件里没设，上游默认英文）" : code) +
                              "　·　语言包目录：" + MenyooUpdate.LanguageDir(Win.Paths);
            _langValue.Text = langText;
            CardLayout.Measure(_langValue, langText);

            RefreshWorldSmith();
            Refit();
        }

        private void RefreshMenyoo()
        {
            bool installed = Win.Menyoo.Installed;
            bool disabled = Win.Menyoo.Disabled;

            if (installed || disabled)
            {
                string size = Fs.HumanBytes(Fs.DirectorySize(Win.Menyoo.TargetStuff)) + " + " +
                              Fs.HumanBytes(new FileInfo(Win.Menyoo.TargetDll).Length);
                _menyooValue.Text = (installed ? "已安装" : "已停用（MenyooDX12.dll.disabled）") +
                                    "　·　" + size +
                                    "　·　菜单键 " + ReadMenuKey() +
                                    "　·　语言 " + MenyooUpdate.DescribeLanguage(Win.Paths, MenyooUpdate.ReadUiLanguage(Win.Paths));
                _menyooValue.ForeColor = installed ? Theme.Good : Theme.Accent;
            }
            else
            {
                _menyooValue.Text = "mods 目录里没有 Menyoo。点「下载并更新」可以直接装上。";
                _menyooValue.ForeColor = Theme.Subtext;
            }

            if (string.IsNullOrEmpty(_menyooUpdate.Text))
                _menyooUpdate.Text = "点「检查更新」看最新版；「下载并更新」会备份旧文件后覆盖。";
            CardLayout.Measure(_menyooUpdate);
        }

        private string ReadMenuKey()
        {
            try
            {
                if (!File.Exists(ConfigPath)) return "F7";
                IniFile ini = IniFile.Load(ConfigPath);
                string v = ini.Get("controls", "open_key");
                if (string.IsNullOrEmpty(v)) return "F7";
                int code;
                if (int.TryParse(v, out code) && code >= 112 && code <= 123) return "F" + (code - 111);
                return v;
            }
            catch (Exception)
            {
                return "F7";
            }
        }

        private void ToggleMenyoo()
        {
            try
            {
                if (Win.Menyoo.Installed)
                {
                    File.Move(Win.Menyoo.TargetDll, Win.Menyoo.DisabledDll);
                    Directory.Move(Win.Menyoo.TargetStuff, Win.Menyoo.DisabledStuff);
                    Win.SetStatus("Menyoo 已停用（文件改名为 .disabled，启动器不会加载它）。");
                }
                else if (Win.Menyoo.Disabled)
                {
                    File.Move(Win.Menyoo.DisabledDll, Win.Menyoo.TargetDll);
                    Directory.Move(Win.Menyoo.DisabledStuff, Win.Menyoo.TargetStuff);
                    Win.SetStatus("Menyoo 已启用。");
                }
                else
                {
                    Win.SetStatus("mods 目录里没有 Menyoo。");
                    return;
                }
            }
            catch (Exception ex)
            {
                Win.SetStatus("切换失败：" + ex.Message);
            }
            Win.RefreshAll();
            Rebuild();
        }

        private void RefreshWorldSmith()
        {
            if (_wsValue == null) return;

            WorldSmithState state = WorldSmith.Probe(Win.Paths);
            if (state.Installed || state.Disabled)
            {
                _wsValue.Text = (state.Installed ? "已安装" : "已停用（worldsmith.dll.disabled）") +
                                "　·　" + Fs.HumanBytes(state.Size) +
                                "　·　菜单键 " + WorldSmith.KeyLabel(state.MenuKeyRaw) +
                                "　·　语言 " + WorldSmith.LanguageLabel(state.Language);
                _wsValue.ForeColor = state.Installed ? Theme.Good : Theme.Accent;
            }
            else
            {
                _wsValue.Text = "mods 目录里没有 worldsmith.dll。点「下载并更新」可以直接装上。";
                _wsValue.ForeColor = Theme.Subtext;
            }

            if (string.IsNullOrEmpty(_wsUpdate.Text)) _wsUpdate.Text = "点「检查更新」看最新版；「下载并更新」会备份旧文件后覆盖。";
            CardLayout.Measure(_wsUpdate);
        }

        private static int CountFiles(string dir)
        {
            try
            {
                return Directory.Exists(dir) ? Directory.GetFiles(dir).Length : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        // ------------------------------------------------------------------ trainer list

        private void AddConfigRow(CardLayout layout, IniFile ini, Cfg item)
        {
            string value = ini.Get(item.Section, item.Key);
            if (value == null) return;

            int controlWidth = Theme.Px(220);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            layout.Text(item.Label, layout.X, layout.Y, captionWidth, Theme.Px(20), Theme.Ink, Theme.Ui);
            int aboutHeight = 0;
            if (!string.IsNullOrEmpty(item.About))
            {
                aboutHeight = Theme.MeasureHeight(item.About, Theme.Small, captionWidth);
                layout.Text(item.About, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);
            }

            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));
            bool isBool = value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("false", StringComparison.OrdinalIgnoreCase);
            bool isKey = string.Equals(item.Key, "open_key", StringComparison.OrdinalIgnoreCase);

            if (isKey)
            {
                var names = new List<string>();
                var codes = new List<string>();
                for (int i = 0; i < 12; i++)
                {
                    names.Add("F" + (i + 1));
                    codes.Add((112 + i).ToString(CultureInfo.InvariantCulture));
                }
                if (!codes.Contains(value))
                {
                    names.Add("其它（" + value + "）");
                    codes.Add(value);
                }

                var combo = new SlateCombo();
                combo.SetItems(names, Math.Max(0, codes.IndexOf(value)));
                layout.Put(combo, layout.X + captionWidth + Theme.Px(18),
                    layout.Y + Math.Max(0, (rowHeight - Theme.Px(30)) / 2), controlWidth, Theme.Px(30));
                combo.SelectedIndexChanged += (s, e) =>
                {
                    int index = combo.SelectedIndex;
                    if (index < 0 || index >= codes.Count) return;
                    WriteConfig(item, codes[index]);
                };
            }
            else if (isBool)
            {
                var toggle = new SlateSwitch { Checked = value.Equals("true", StringComparison.OrdinalIgnoreCase) };
                layout.Put(toggle, layout.X + captionWidth + Theme.Px(18), layout.Y + Math.Max(0, (rowHeight - Theme.Px(26)) / 2),
                    Theme.Px(40), Theme.Px(26));
                toggle.CheckedChanged += (s, e) => WriteConfig(item, toggle.Checked ? "true" : "false");
            }
            else
            {
                var field = new SlateField(false, false, false) { Text = value };
                layout.Put(field, layout.X + captionWidth + Theme.Px(18),
                    layout.Y + Math.Max(0, (rowHeight - Theme.Px(30)) / 2), controlWidth, Theme.Px(30));

                Action commit = () =>
                {
                    string text = field.Text.Trim();
                    if (string.Equals(text, value, StringComparison.Ordinal)) return;
                    WriteConfig(item, text);
                };
                field.Box.LostFocus += (s, e) => commit();
                field.Box.KeyDown += (s, e) =>
                {
                    if (e.KeyCode != Keys.Enter) return;
                    e.SuppressKeyPress = true;
                    commit();
                };
            }

            layout.Y += rowHeight + Theme.Px(12);
        }

        private void WriteConfig(Cfg item, string value)
        {
            try
            {
                IniFile ini = IniFile.Load(ConfigPath);
                ini.Set(item.Section, item.Key, value);
                ini.Save();
                Win.SetStatus("已写入 menyooConfig.ini：" + item.Label + " = " + value);
            }
            catch (Exception ex)
            {
                Win.SetStatus("写入失败：" + ex.Message);
            }
        }

        // ------------------------------------------------------------------ scripts

        /// <summary>把 menyooConfig.ini 的 [ui] language 写成官方语言代码。</summary>
        private async void ApplyUiLanguage(string code)
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再试。");
                return;
            }

            Win.BeginRun("正在写入界面语言…");
            try
            {
                MenyooUpdate.Result result = await Task.Run(() => MenyooUpdate.SetUiLanguage(Win.Paths, code, Win.AppendLog));
                _langReport.Text = result.Ok ? result.LangNote : result.Message;
                _langReport.ForeColor = result.Ok ? Theme.Good : Theme.Danger;
                CardLayout.Measure(_langReport);
                Win.SetStatus(result.Message);
                Win.AppendLog("Menyoo 界面语言：" + result.Message);
                Refit();
            }
            catch (Exception ex)
            {
                Win.SetStatus("设置界面语言失败：" + ex.Message);
                Win.AppendLog("设置界面语言失败：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
            }
        }

        /// <summary>
        /// 外挂汉化补全：把启动器自带的汉化表合并进游戏实际读的那份 languages\zh-CN.json。
        /// </summary>
        private async void ApplyLangSupplement()
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再试。");
                return;
            }

            Win.BeginRun("正在合并外挂汉化…");
            try
            {
                int added = await Task.Run(() => MenyooUpdate.ApplyLangExt(Win.Paths, Win.AppendLog));
                int applied = MenyooUpdate.LangExtApplied(Win.Paths);
                string msg = added > 0
                    ? "已补 " + added + " 条汉化进语言包（当前共 " + applied + " 条来自外挂表）。进游戏按 Ctrl+F7 可热重载。"
                    : "没有可补的词条（官方包已经都有，或外挂表已经合并过了）。当前共 " + applied + " 条来自外挂表。";
                _langReport.Text = msg;
                _langReport.ForeColor = Theme.Good;
                CardLayout.Measure(_langReport);
                Win.SetStatus(msg);
                Win.AppendLog("Menyoo 外挂汉化：" + msg);
                Refit();
            }
            catch (Exception ex)
            {
                Win.SetStatus("外挂汉化失败：" + ex.Message);
                Win.AppendLog("外挂汉化失败：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
            }
        }

        /// <summary>还原官方语言包（去掉外挂汉化补进去的词条）。</summary>
        private async void RevertLangSupplement()
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再试。");
                return;
            }

            Win.BeginRun("正在还原官方语言包…");
            try
            {
                bool ok = await Task.Run(() => MenyooUpdate.RevertLangExt(Win.Paths, Win.AppendLog));
                string msg = ok ? "已还原官方语言包（外挂汉化的词条都去掉了）。" : "没有找到官方包备份，没法还原。";
                _langReport.Text = msg;
                _langReport.ForeColor = ok ? Theme.Good : Theme.Danger;
                CardLayout.Measure(_langReport);
                Win.SetStatus(msg);
                Win.AppendLog("Menyoo 外挂汉化：" + msg);
                Refit();
            }
            catch (Exception ex)
            {
                Win.SetStatus("还原失败：" + ex.Message);
                Win.AppendLog("还原官方语言包失败：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
            }
        }

        // ================================================================== 与其他修改器共存（mods\ 注入）

        // ------------------------------------------------------------------ worldsmith
        private void BuildWorldSmithSettings(CardLayout layout)
        {
            WorldSmithState state = WorldSmith.Probe(Win.Paths);
            if (!File.Exists(state.SettingsPath))
            {
                layout.Note("没有找到 settings.txt（进一次游戏并开一次菜单后才会生成）。新版 WorldSmith 会把它放在 %LOCALAPPDATA%\\worldsmith。", Theme.Faint);
                return;
            }

            List<KeyValuePair<string, string>> items = WorldSmith.ReadSettings(state.SettingsPath);
            layout.Note("文件：" + state.SettingsPath, Theme.Faint);
            layout.Gap(6);

            foreach (KeyValuePair<string, string> item in items.ToList())
            {
                string key = item.Key;
                string about = WorldSmith.About(key);
                bool readOnly = string.Equals(key, "toggles", StringComparison.OrdinalIgnoreCase) ||
                                key.StartsWith("slot", StringComparison.OrdinalIgnoreCase) ||
                                key.EndsWith("_orig", StringComparison.OrdinalIgnoreCase);

                int controlWidth = Theme.Px(220);
                int captionWidth = layout.W - controlWidth - Theme.Px(18);

                layout.Text(WorldSmith.Label(key), layout.X, layout.Y, captionWidth, Theme.Px(20), Theme.Ink, Theme.Ui);
                int aboutHeight = Theme.MeasureHeight(about, Theme.Small, captionWidth);
                layout.Text(about, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);

                int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));

                if (readOnly)
                {
                    layout.Text(item.Value.Length > 46 ? item.Value.Substring(0, 46) + "…" : item.Value,
                        layout.X + captionWidth + Theme.Px(18), layout.Y + Math.Max(0, (rowHeight - Theme.Px(18)) / 2),
                        controlWidth, Theme.Px(18), Theme.Faint, Theme.Small);
                }
                else
                {
                    Control control = BuildWorldSmithControl(state, items, key, item.Value, controlWidth);
                    layout.Put(control, layout.X + captionWidth + Theme.Px(18),
                        layout.Y + Math.Max(0, (rowHeight - control.Height) / 2), controlWidth, control.Height);
                }

                layout.Y += rowHeight + Theme.Px(12);
            }
        }

        private Control BuildWorldSmithControl(WorldSmithState state, List<KeyValuePair<string, string>> items,
            string key, string value, int width)
        {
            if (WorldSmith.IsFKey(key))
            {
                var combo = new SlateCombo();
                combo.SetItems(WorldSmith.FKeys.ToList(), Math.Max(0, WorldSmith.FKeyIndex(value)));
                combo.Width = width;
                combo.Height = Theme.Px(30);
                combo.SelectedIndexChanged += (s, e) =>
                {
                    int index = combo.SelectedIndex;
                    if (index < 0 || index >= WorldSmith.FKeys.Length) return;
                    string raw = WorldSmith.RawForFKey(index + 1);
                    WorldSmith.Set(items, key, raw);
                    SaveWorldSmithSettings(state, items, WorldSmith.Label(key) + " = " + WorldSmith.FKeys[index]);
                };
                return combo;
            }

            if (WorldSmith.IsLanguage(key))
            {
                var labels = WorldSmith.Languages.Select(WorldSmith.LanguageLabel).ToList();
                int selected = Array.IndexOf(WorldSmith.Languages, value ?? string.Empty);
                var combo = new SlateCombo();
                combo.SetItems(labels, Math.Max(0, selected));
                combo.Width = width;
                combo.Height = Theme.Px(30);
                combo.SelectedIndexChanged += (s, e) =>
                {
                    int index = combo.SelectedIndex;
                    if (index < 0 || index >= WorldSmith.Languages.Length) return;
                    WorldSmith.Set(items, key, WorldSmith.Languages[index]);
                    SaveWorldSmithSettings(state, items, "菜单语言 = " + labels[index]);
                };
                return combo;
            }

            var field = new SlateField(false, false, false) { Text = value };
            field.Size = new Size(width, Theme.Px(30));
            field.Location = new Point(0, 0);

            Action commit = () =>
            {
                string text = field.Text.Trim();
                if (string.Equals(text, value, StringComparison.Ordinal)) return;
                WorldSmith.Set(items, key, text);
                SaveWorldSmithSettings(state, items, WorldSmith.Label(key) + " = " + text);
            };
            field.Box.LostFocus += (s, e) => commit();
            field.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                commit();
            };
            return field;
        }

        private void SaveWorldSmithSettings(WorldSmithState state, List<KeyValuePair<string, string>> items, string what)
        {
            try
            {
                WorldSmith.SaveSettings(state.SettingsPath, items);
                Win.SetStatus("已写入 settings.txt：" + what + "（进游戏生效）");
                Win.AppendLog("WorldSmith：" + what);
            }
            catch (Exception ex)
            {
                Win.SetStatus("写入 settings.txt 失败：" + ex.Message);
            }
        }

        /// <summary>Reads the upstream release list and remembers the Windows x64 zip.</summary>
        private async void CheckMenyooUpdate()
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再试。");
                return;
            }
            try
            {
                Win.SetStatus("正在检查 Menyoo 上游版本…");
                List<GithubRelease> releases = await Task.Run(() => GithubClient.ListReleases(Win.Http, MenyooUpdate.Source));
                if (releases.Count == 0)
                {
                    _menyooUpdate.Text = "没有读到上游发布列表。";
                    _menyooUpdate.ForeColor = Theme.Accent;
                    CardLayout.Measure(_menyooUpdate);
                    Win.SetStatus("没有读到 Menyoo 上游的发布列表。");
                    return;
                }

                GithubRelease latest = releases[0];
                await Task.Run(() => GithubClient.LoadAssets(Win.Http, MenyooUpdate.Source, latest));
                GithubAsset zip = MenyooUpdate.PickAsset(latest);

                _menyooLatestTag = latest.Tag;
                _menyooAssetUrl = zip != null ? zip.Url : null;
                _menyooAssetSha = zip != null ? zip.Sha256 : null;
                _menyooAssetName = zip != null ? zip.Name : null;

                _menyooUpdate.Text = "上游最新：" + latest.Tag + "　·　" +
                                     (zip != null ? zip.Name + " " + zip.SizeText : "没有找到 Windows x64 压缩包") +
                                     Environment.NewLine + "本机：" + LocalMenyooVersion() + "　·　" + latest.HtmlUrl;
                _menyooUpdate.ForeColor = Theme.Good;
                CardLayout.Measure(_menyooUpdate);
                Win.SetStatus("Menyoo 上游最新版本：" + latest.Tag);
            }
            catch (Exception ex)
            {
                _menyooUpdate.Text = "检查上游版本失败：" + ex.Message;
                _menyooUpdate.ForeColor = Theme.Danger;
                CardLayout.Measure(_menyooUpdate);
                Win.SetStatus("检查 Menyoo 上游版本失败：" + ex.Message);
            }
        }

        private string LocalMenyooVersion()
        {
            string tag = MenyooUpdate.InstalledTag(Win.Paths);
            if (!string.IsNullOrEmpty(tag)) return tag + "（启动器安装记录）";
            return "版本未知（启动器没装过上游版）";
        }

        /// <summary>Downloads the upstream build and installs it into the shared mods library.</summary>
        private async void UpdateMenyooFromUpstream()
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再试。");
                return;
            }
            if (string.IsNullOrEmpty(_menyooAssetUrl))
            {
                CheckMenyooUpdate();
                Win.SetStatus("先检查上游版本，拿到下载地址后再点一次。");
                return;
            }

            if (SlateDialog.Confirm(this.Root, "换成上游最新版",
                    "会下载 " + _menyooLatestTag + " 的 Windows x64 压缩包，按官方的 mods 文件夹模式装进模组库：" +
                    "dxgi.dll 改名成 mods\\MenyooDX12.dll，menyooStuff 放到 mods\\menyooStuff（各内核的 mods 都指向这里）。" +
                    "保留你自己的 menyooConfig.ini（含界面语言）和你自己放进 menyooStuff 的文件，补齐新版本新增的配置键。" +
                    "旧文件先备份到 backups\\menyoo。游戏必须没在运行。",
                    "更新", "取消", false) != DialogResult.Yes)
                return;

            CancellationToken token = Win.BeginRun("正在下载 Menyoo " + _menyooLatestTag + " …");
            try
            {
                string name = _menyooAssetName ?? "menyoo-upstream.zip";
                DownloadResult download = await Task.Run(() => Win.Updater.Download(
                    _menyooAssetUrl, name, _menyooAssetSha,
                    (done, total) => Win.ReportProgress(total > 0 ? (double)done / total : 0,
                        "正在下载 " + name + " " + Fs.HumanBytes(done) + " / " + Fs.HumanBytes(total),
                        done, total),
                    () => token.IsCancellationRequested), token);

                if (!download.Ok)
                {
                    Win.SetStatus(download.Cancelled ? "下载已取消。" : "下载失败：" + download.Message);
                    Win.AppendLog("Menyoo 上游下载失败：" + download.Message);
                    return;
                }

                Win.ReportProgress(1, "正在安装并保留你的配置…");
                MenyooUpdate.Result result = await Task.Run(() =>
                    MenyooUpdate.Install(Win.Paths, download.FilePath, _menyooLatestTag, Win.Prefs, Win.AppendLog));

                if (!result.Ok)
                {
                    _menyooUpdate.Text = result.Message;
                    _menyooUpdate.ForeColor = Theme.Danger;
                    CardLayout.Measure(_menyooUpdate);
                    Win.SetStatus(result.Message);
                    Win.AppendLog("Menyoo 更新失败：" + result.Message);
                    return;
                }

                _menyooUpdate.Text = result.Message +
                                     (string.IsNullOrEmpty(result.LangNote)
                                         ? string.Empty
                                         : Environment.NewLine + "语言：" + result.LangNote) +
                                     (result.ConfigKeysAdded > 0
                                         ? Environment.NewLine + "配置：补齐了新版本新增的键 " + result.ConfigKeysAdded + " 个"
                                         : string.Empty) +
                                     (result.ExtrasKept > 0
                                         ? Environment.NewLine + "保留：你自己放进 menyooStuff 的文件 " + result.ExtrasKept + " 个"
                                         : string.Empty) +
                                     (result.Parked.Count > 0
                                         ? Environment.NewLine + "清理：" + string.Join("；", result.Parked)
                                         : string.Empty) +
                                     (string.IsNullOrEmpty(result.PadNote)
                                         ? string.Empty
                                         : Environment.NewLine + "手柄：" + result.PadNote) +
                                     Environment.NewLine + "备份：" + result.BackupDir;
                _menyooUpdate.ForeColor = Theme.Good;
                CardLayout.Measure(_menyooUpdate);
                Win.SetStatus(result.Message);
                Rebuild();
            }
            catch (Exception ex)
            {
                Win.SetStatus("更新 Menyoo 失败（游戏可能在运行）：" + ex.Message);
                Win.AppendLog("Menyoo 更新失败：" + ex.Message);
            }
            finally
            {
                // 旧版本这里只把进度条文字清零，占用标志一直留着：取消按钮不消失、启动游戏变灰、
                // 之后所有带进度条的功能都被 Busy 挡住。现在一定解除占用。
                Win.EndRun();
            }
        }

        /// <summary>Restores the newest backup.</summary>
        private async void RollbackMenyoo()
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再试。");
                return;
            }

            if (SlateDialog.Confirm(this.Root, "回滚 Menyoo",
                    "会用最近一次备份的 dxgi.dll 与 menyooStuff 覆盖当前安装（备份在 backups\\menyoo）。游戏必须没在运行。",
                    "回滚", "取消", false) != DialogResult.Yes)
                return;

            Win.BeginRun("正在回滚 Menyoo…");
            try
            {
                MenyooUpdate.Result result = await Task.Run(() => MenyooUpdate.Rollback(Win.Paths, Win.AppendLog));
                _menyooUpdate.Text = result.Message;
                _menyooUpdate.ForeColor = result.Ok ? Theme.Good : Theme.Danger;
                CardLayout.Measure(_menyooUpdate);
                Win.SetStatus(result.Message);
                Rebuild();
            }
            catch (Exception ex)
            {
                Win.SetStatus("回滚失败：" + ex.Message);
                Win.AppendLog("回滚失败：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
            }
        }

        private async void CheckWorldSmithUpdate()
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再试。");
                return;
            }
            try
            {
                Win.SetStatus("正在检查 WorldSmith 更新…");

                string tag, assetName, assetSize, pageUrl, assetUrl, assetSha;

                // 项目已经搬到 git.gtahub.st：先读那边（认 Gitea），读不到再退到 GitHub 上那份旧地址。
                List<CoreReleases.Release> mirror = await Task.Run(() => WorldSmith.FetchReleases());
                if (mirror.Count > 0)
                {
                    CoreReleases.Release latest = mirror[0];
                    CoreReleases.Asset dll = latest.Assets.FirstOrDefault(a =>
                        string.Equals(a.Name, WorldSmith.DllName, StringComparison.OrdinalIgnoreCase));
                    tag = latest.Tag;
                    assetName = dll != null ? dll.Name : null;
                    assetSize = dll != null ? dll.SizeText : null;
                    pageUrl = latest.PageUrl;
                    assetUrl = dll != null ? dll.Url : null;
                    assetSha = null;     // Gitea 这条路不给哈希，下载时不校验
                }
                else
                {
                    List<GithubRelease> releases = await Task.Run(() => GithubClient.ListReleases(Win.Http, WorldSmith.Source));
                    if (releases.Count == 0)
                    {
                        _wsUpdate.Text = "没有读到发布列表。";
                        _wsUpdate.ForeColor = Theme.Accent;
                        CardLayout.Measure(_wsUpdate);
                        Win.SetStatus("没有读到 WorldSmith 的发布列表。");
                        return;
                    }

                    GithubRelease latest = releases[0];
                    await Task.Run(() => GithubClient.LoadAssets(Win.Http, WorldSmith.Source, latest));

                    GithubAsset dll = latest.Assets.FirstOrDefault(a =>
                        string.Equals(a.Name, WorldSmith.DllName, StringComparison.OrdinalIgnoreCase));
                    tag = latest.Tag;
                    assetName = dll != null ? dll.Name : null;
                    assetSize = dll != null ? dll.SizeText : null;
                    pageUrl = latest.HtmlUrl;
                    assetUrl = dll != null ? dll.Url : null;
                    assetSha = dll != null ? dll.Sha256 : null;
                }

                _wsLatestTag = tag;
                _wsAssetUrl = assetUrl;
                _wsAssetSha = assetSha;

                WorldSmithState state = WorldSmith.Probe(Win.Paths);
                string local = state.Installed || state.Disabled
                    ? "本地文件 " + Fs.HumanBytes(state.Size) + "（" + state.Modified.ToString("yyyy-MM-dd HH:mm") + "）"
                    : "本地未安装";

                _wsUpdate.Text = "最新版本：" + tag + "　·　" + (assetName != null ? assetName + " " + assetSize : "没有 worldsmith.dll 资产") +
                                 Environment.NewLine + local + "　·　" + pageUrl;
                _wsUpdate.ForeColor = Theme.Good;
                CardLayout.Measure(_wsUpdate);
                Win.SetStatus("WorldSmith 最新版本：" + tag);
            }
            catch (Exception ex)
            {
                _wsUpdate.Text = "检查更新失败：" + ex.Message;
                _wsUpdate.ForeColor = Theme.Danger;
                CardLayout.Measure(_wsUpdate);
                Win.SetStatus("检查 WorldSmith 更新失败：" + ex.Message);
            }
        }

        private async void UpdateWorldSmith()
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再试。");
                return;
            }
            if (string.IsNullOrEmpty(_wsAssetUrl))
            {
                CheckWorldSmithUpdate();
                Win.SetStatus("先检查更新，拿到下载地址后再点一次「下载并更新」。");
                return;
            }

            WorldSmithState state = WorldSmith.Probe(Win.Paths);
            if (SlateDialog.Confirm(this.Root, "更新 WorldSmith",
                    "会下载最新的 worldsmith.dll 并覆盖 " + state.DllPath + "。旧文件先备份到 backups。游戏必须没在运行。",
                    "更新", "取消", false) != DialogResult.Yes)
                return;

            CancellationToken token = Win.BeginRun("正在下载 worldsmith.dll …");
            try
            {
                DownloadResult download = await Task.Run(() => Win.Updater.Download(
                    _wsAssetUrl, WorldSmith.DllName, _wsAssetSha,
                    (done, total) => Win.ReportProgress(total > 0 ? (double)done / total : 0,
                        "正在下载 worldsmith.dll " + Fs.HumanBytes(done) + " / " + Fs.HumanBytes(total),
                        done, total),
                    () => token.IsCancellationRequested), token);

                if (!download.Ok)
                {
                    Win.SetStatus(download.Cancelled ? "下载已取消。" : "下载失败：" + download.Message);
                    Win.AppendLog("WorldSmith 下载失败：" + download.Message);
                    return;
                }

                Win.ReportProgress(1, "正在安装 worldsmith.dll …");

                string backupDir = Path.Combine(Win.Paths.BackupsRoot, "worldsmith", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                Fs.EnsureDir(backupDir);
                if (File.Exists(state.DllPath)) File.Copy(state.DllPath, Path.Combine(backupDir, WorldSmith.DllName), true);
                if (File.Exists(state.DisabledPath)) File.Copy(state.DisabledPath, Path.Combine(backupDir, WorldSmith.DisabledName), true);

                string target = state.Disabled ? state.DisabledPath : state.DllPath;
                File.Copy(download.FilePath, target, true);

                Win.SetStatus("WorldSmith 已更新到 " + (_wsLatestTag ?? "最新版") + "，旧文件备份在 " + backupDir);
                Win.AppendLog("WorldSmith 已更新：" + (_wsLatestTag ?? "最新版") + " → " + target);
                Rebuild();
            }
            catch (Exception ex)
            {
                Win.SetStatus("更新 WorldSmith 失败（游戏可能在运行）：" + ex.Message);
                Win.AppendLog("WorldSmith 更新失败：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
            }
        }

        private void ToggleWorldSmith()
        {
            WorldSmithState state = WorldSmith.Probe(Win.Paths);
            if (!state.Installed && !state.Disabled)
            {
                Win.SetStatus("mods 目录里没有 worldsmith.dll。");
                return;
            }

            try
            {
                if (state.Installed)
                {
                    File.Move(state.DllPath, state.DisabledPath);
                    Win.SetStatus("WorldSmith 已停用（文件改名为 worldsmith.dll.disabled，启动器不会加载它）。");
                }
                else
                {
                    File.Move(state.DisabledPath, state.DllPath);
                    Win.SetStatus("WorldSmith 已启用。");
                }
            }
            catch (Exception ex)
            {
                Win.SetStatus("切换失败（游戏可能在运行）：" + ex.Message);
            }
            Rebuild();
        }

        private static string Stamp(string path)
        {
            if (string.IsNullOrEmpty(path)) return "|";
            try
            {
                var file = new FileInfo(path);
                if (file.Exists) return "|" + file.Length + ":" + file.LastWriteTimeUtc.Ticks;
                var dir = new DirectoryInfo(path);
                if (dir.Exists) return "|d" + dir.LastWriteTimeUtc.Ticks;
            }
            catch (Exception)
            {
                // an unreadable path just contributes nothing to the fingerprint
            }
            return "|";
        }
    }
}
