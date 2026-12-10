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
    /// 启动参数：启动器在启动那一刻替内核准备好的东西 —— 主机档位、预算、附加命令行参数，
    /// 以及 LARP_* 环境变量。全部按内核分开存：换一个内核，这一页就换成那个内核自己的参数。
    /// </summary>
    internal sealed class GameOptionsPage : CoreScopedPage
    {
        private sealed class EnvOption
        {
            public string Key;
            public string Label;
            public string About;
            public string[] Values;
            public string[] Labels;

            public static EnvOption Make(string key, string label, string about, params string[] pairs)
            {
                var option = new EnvOption { Key = key, Label = label, About = about };
                var values = new List<string> { string.Empty };
                var labels = new List<string> { "不设置" };
                for (int i = 0; i + 1 < pairs.Length; i += 2)
                {
                    values.Add(pairs[i]);
                    labels.Add(pairs[i + 1]);
                }
                option.Values = values.ToArray();
                option.Labels = labels.ToArray();
                return option;
            }
        }

        private sealed class EnvText
        {
            public string Key;
            public string Label;
            public string About;
            public string Hint;

            public static EnvText Make(string key, string label, string about, string hint)
            {
                return new EnvText { Key = key, Label = label, About = about, Hint = hint };
            }
        }

        /// <summary>只有 AMD 分支或官方测试分支才认识的变量；不认识的版本会直接忽略。</summary>
        private static readonly EnvOption[] ForkVariables =
        {
            EnvOption.Make("LARP_VIEW_HEAP", "描述符堆（黑屏修复）",
                "把描述符堆固定为 1,000,000 个视图，修复替换着色器后画面全黑的问题。官方正式版不识别该变量。",
                "uncapped", "不限制（保持 2,097,152）"),
            EnvOption.Make("LARP_HOST_MAX_WAVE", "着色器波宽假设",
                "着色器翻译器假定的 wave 宽度，32 或 64；不设置时按显卡最宽值。",
                "32", "32", "64", "64"),
            EnvOption.Make("LARP_MNK", "Darner 键鼠（1:1 鼠标）",
                "鼠标 1:1 直接转视角，鼠标按键跟随座位（徒步/驾驶/飞行）。开启后不再使用内置键鼠。",
                "1", "开"),
            EnvOption.Make("LARP_BORDERLESS", "无边框全屏",
                "启动即无边框全屏（游戏内菜单里也可切换）。",
                "1", "开"),
            EnvOption.Make("LARP_FSR_VERSION", "FSR 超分版本",
                "把 FSR 超分固定到某个版本；不设置就用驱动提供的最新版本。填了显卡不提供的版本会回退到最新并给一条警告。",
                "3.1", "3.1", "4.0", "4.0", "4.1", "4.1"),
            EnvOption.Make("LARP_FSR_FG_VERSION", "FSR 补帧版本",
                "把 FSR 帧生成钉在某个版本；不设就用驱动提供的最新。RDNA 4 开帧生成后黑屏 / 丢卡时可设为 3.1。",
                "3.1", "3.1", "4.0", "4.0"),
            EnvOption.Make("LARP_BVH_FENCES", "BVH 构建原子栅栏",
                "BVH builder 的 atomic UAV fences。",
                "0", "关", "1", "开"),
            EnvOption.Make("LARP_D3D12_DRED", "GPU 调试（崩溃定位）",
                "记录每条命令列表执行到哪一步，崩溃时在 logs\\play.log 里点名；略有性能开销，仅在排查崩溃时开启。",
                "1", "开")
        };

        /// <summary>官方正式版就认识、文档里写清楚用途的变量。</summary>
        private static readonly EnvOption[] OfficialVariables =
        {
            EnvOption.Make("LARP_DLSS_PRESET", "DLSS 模型预设",
                "向 NGX 请求的 DLSS 渲染预设：A–O 或 0–15，0 是 NGX 自己的默认。官方把 A–I、N、O 标为已移除 / 弃用 / 回退，实用的是 J–M。" +
                "不设置或留空 = M；写错的值也会回退到 M，并在日志里警告一次。启动时读一次，改完要重启。",
                "J", "J", "K", "K", "L", "L", "M", "M（官方默认）", "0", "0（NGX 默认）"),
            EnvOption.Make("LARP_MAP_MOUSE", "地图滚轮缩放",
                "设为 wheel 后，在大地图上鼠标保持被捕获（不出光标），方向键移动地图，每格滚轮缩放一档；鼠标按键在地图上的作用与游玩时一致。默认行为不变。",
                "wheel", "滚轮缩放地图"),
            EnvOption.Make("LARP_DS_LIGHTBAR", "手柄灯条颜色",
                "动态灯条与颜色设置，DualSense 与 DualShock 4（USB 与蓝牙）都认。",
                "1", "开"),
            EnvOption.Make("LARP_DESCRIPTOR_STRIPES", "描述符堆锁分散（测试用）",
                "把描述符堆的加锁分散到更多锁上（1 = 最多 1,024 个，2 = 最多 16,384 个）。默认行为完全不变，只给追查超繁忙场景卡顿的人用。",
                "1", "1,024 个锁", "2", "16,384 个锁"),
            EnvOption.Make("LARP_NO_TEARING", "撕裂覆盖",
                "游戏内菜单里同步设成 1–4 时仍然撕裂的话，用这个强制覆盖。",
                "1", "开"),
            EnvOption.Make("LARP_PERF_OVERLAY", "F9 性能面板大小",
                "F9 性能面板可以指定小面板的尺寸。",
                "mini", "mini", "small", "small"),
            EnvOption.Make("LARP_CARD_TIMES", "FSR 与拷贝队列分区计时",
                "诊断用：把 FSR 与拷贝队列的时间单独分区统计。",
                "1", "开"),
            EnvOption.Make("LARP_TEXTURE_AT_CACHE", "纹理走缓存（可选性能项）",
                "可选性能开关，默认关闭。",
                "1", "开"),
            EnvOption.Make("LARP_COPY_MEMO", "拷贝记忆化（可选性能项）",
                "可选性能开关，默认关闭。",
                "1", "开"),
            EnvOption.Make("LARP_QUAD_VARIANT_WAIT", "quad 变体等待",
                "关闭「未就绪的 quad_mask 变体先回退到基础版」的行为，改为等编译完成；默认是回退（避免多秒卡顿）。",
                "1", "等编译完成（关闭回退）"),
            EnvOption.Make("LARP_WAIT_SPIN_US", "等待自旋微秒数",
                "自旋等待的微秒数，默认关闭；用来减少等待抖动。",
                "50", "50 µs", "200", "200 µs"),
            EnvOption.Make("LARP_HOST_NAME", "主机名",
                "指定主机名。",
                "SeriesX", "SeriesX", "SeriesS", "SeriesS"),
            EnvOption.Make("LARP_CORES", "CPU 核绑定",
                "双 CCD 的 Ryzen 9（5950X / 7950X / 9950X 等）默认用满所有核心；设成 ccd 可以恢复旧的「只绑一半」行为。" +
                "官方实测：绑一半反而多出约 58% 的 50 ms 以上长帧，没有收益。X3D 与 Intel 混合架构不受影响。",
                "ccd", "ccd（恢复旧行为）")
        };

        /// <summary>取值是数字或哈希列表的变量，用输入框而不是下拉框。</summary>
        private static readonly EnvText[] OfficialTextVariables =
        {
            EnvText.Make("LARP_KEPT_MIPS_MB", "未用 mip 纹理保留上限",
                "最多保留多少 MiB 暂时不用的 mip 纹理；默认是显卡目标显存的 1/24，限制在 128–512 MiB 之间。填 0 关闭这个缓存。",
                "填 MiB 数字，例如 256；留空＝按显卡自动"),
            EnvText.Make("LARP_NATIVE_SHADERS", "改回原版着色器的替换项（哈希列表，未确认）",
                "用空格分隔的着色器哈希（16 位十六进制）：列出的替换着色器不再使用，改回游戏原版着色器的翻译结果。" +
                "官方文档没有收录这个变量；取值格式是按公开 fork 源码里同名文件的用法推断的，官方未确认。改动后着色器缓存会重建。",
                "填空格分隔的哈希，例如 191ecaed66eea3b1；留空＝不设置"),
            EnvText.Make("LARP_DSTORAGE_FILE_READS", "DirectStorage 并发读取上限",
                "限制同时进行的文件读取数，给慢盘用。仅 AMD 分支认这个变量，其它版本会直接忽略。",
                "填并发读取数；留空＝分支默认")
        };

        private readonly CustomEnv _env = new CustomEnv();
        private SlateField _customEnvBox;

        public GameOptionsPage(MainWindow win) : base(win)
        {
        }

        protected override string PageTitle { get { return "启动参数"; } }

        protected override string PageAbout
        {
            get
            {
                return "这里是启动器在启动那一刻替内核准备好的东西：主机档位、预算、附加命令行参数和环境变量。\r\n" +
                       "换了内核，这一页就只显示那个内核自己支持的参数。";
            }
        }

        /// <summary>附加命令行参数按内核分开存；LARP 用原来的键，别的内核各存各的。</summary>
        private string ExtraArgsKey
        {
            get { return UsesCatalog ? "extra_args" : "extra_args_" + CoreId; }
        }

        protected override void BuildCoreContent()
        {
            _env.Load(Win.Settings.Get("custom_env"));

            if (UsesCatalog) BuildLarpContent();
            else BuildForeignContent();

            BuildExtraArgsCard();
            if (UsesCatalog) BuildCustomEnvCard();
        }

        // ------------------------------------------------------------------ LARP 系

        private void BuildLarpContent()
        {
            // ---------------- 主机档位与预算
            var tier = new SlateCard("主机档位与预算", "gpu");
            var layout = new CardLayout(tier);

            layout.Text("主机档位", layout.X, layout.Y + Theme.Px(2), Theme.Px(120), Theme.Px(24), Theme.Dim, Theme.Small);
            var console = StagedCombo("console", "主机档位",
                new[] { "series-x", "series-s" },
                new[] { "Series X（默认）", "Series S（省显存）" },
                Win.Settings.Get("console") == "series-s" ? "series-s" : "series-x",
                value => Win.Settings.Set("console", value), true, 300);
            layout.Put(console, layout.X + Theme.Px(126), layout.Y, Theme.Px(300), Theme.Px(30));
            layout.Gap(38);
            layout.Note("以哪台主机的身份运行：Series X 画质与显存预算更高；显存不足 8 GB 建议 Series S。", Theme.Faint);

            layout.Text("流送预算", layout.X, layout.Y + Theme.Px(3), Theme.Px(120), Theme.Px(24), Theme.Dim, Theme.Small);
            var stream = StagedField("stream_budget", "流送预算", Win.Settings.Get("stream_budget") ?? string.Empty,
                value => WriteOrClear("stream_budget", value), true, 200, true);
            layout.Put(stream, layout.X + Theme.Px(126), layout.Y, Theme.Px(200), Theme.Px(30));
            layout.Text("MB（留空＝游戏自身）", layout.X + Theme.Px(336), layout.Y + Theme.Px(3), Theme.Px(220), Theme.Px(24), Theme.Faint, Theme.Small);
            layout.Gap(38);
            layout.Note("游戏给流式纹理与几何体的显存预算（MB）。Series X 约 6236、Series S 约 3977；显存吃紧时调低，例如 2000。", Theme.Faint);

            layout.Text("卡侧预算", layout.X, layout.Y + Theme.Px(3), Theme.Px(120), Theme.Px(24), Theme.Dim, Theme.Small);
            var card = StagedField("card_budget", "卡侧预算", Win.Settings.Get("card_budget") ?? string.Empty,
                value => WriteOrClear("card_budget", value), true, 200, true);
            layout.Put(card, layout.X + Theme.Px(126), layout.Y, Theme.Px(200), Theme.Px(30));
            layout.Text("MB（留空＝由 LARP 决定）", layout.X + Theme.Px(336), layout.Y + Theme.Px(3), Theme.Px(240), Theme.Px(24), Theme.Faint, Theme.Small);
            layout.Gap(38);

            layout.Text("跳过开场动画", layout.X, layout.Y + Theme.Px(3), Theme.Px(120), Theme.Px(24), Theme.Dim, Theme.Small);
            var skip = StagedSwitch("skip_intro", "跳过开场动画",
                Win.Settings.Get("skip_intro") == "0" ? "0" : "1",
                value => Win.Settings.Set("skip_intro", value));
            layout.Put(skip, layout.X + Theme.Px(126), layout.Y, Theme.Px(40), Theme.Px(26));
            layout.Gap(34);
            layout.Note("跳过开场的 4K 影片直接进菜单。", Theme.Faint);

            Stack.AddCard(tier, layout.Y);

            // ---------------- 官方变量
            var official = new SlateCard("官方环境变量", "sparkle");
            layout = new CardLayout(official);
            layout.Note("LARP 官方文档里写清楚用途的变量。不认识的旧版本会直接忽略，不会报错。", Theme.Faint);
            foreach (EnvOption option in OfficialVariables) AddEnvRow(layout, option);
            foreach (EnvText option in OfficialTextVariables) AddEnvTextRow(layout, option);
            Stack.AddCard(official, layout.Y);

            // ---------------- 分支扩展变量
            var fork = new SlateCard("分支扩展变量", "memory");
            layout = new CardLayout(fork);
            layout.Note("只有 AMD 分支或官方测试分支才认识的变量；不认识的版本会直接忽略，不会报错。", Theme.Faint);
            foreach (EnvOption option in ForkVariables) AddEnvRow(layout, option);
            Stack.AddCard(fork, layout.Y);

            // ---------------- NVIDIA 着色器堆
            if (CoreId.IndexOf("nvidia", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var nv = new SlateCard("NVIDIA 着色器堆", "gpu");
                layout = new CardLayout(nv);
                layout.Note("给 NVIDIA 驱动配置着色器堆大小（需要管理员权限）。", Theme.Faint);
                layout.StartButtons();
                var setHeap = layout.Button("配置为 4096 MB", ButtonKind.Secondary, "memory", 160, 30);
                var removeHeap = layout.Button("移除配置", ButtonKind.Ghost, "trash", 110, 30);
                layout.EndButtons();
                setHeap.Click += (s, e) => RunNvProfile(4096, false);
                removeHeap.Click += (s, e) => RunNvProfile(0, true);
                Stack.AddCard(nv, layout.Y);
            }
        }

        private void WriteOrClear(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) Win.Settings.Clear(key);
            else Win.Settings.Set(key, value);
        }

        // ------------------------------------------------------------------ 其它内核

        private void BuildForeignContent()
        {
            CoreDef def = Def;

            if (def != null && !string.IsNullOrEmpty(def.LaunchNote))
            {
                var card = new SlateCard("启动方式", "warn");
                var layout = new CardLayout(card);
                layout.Note("⚠ " + def.LaunchNote, Theme.Amber);
                Stack.AddCard(card, layout.Y);
            }

            BuildCoreOptionsCard(CoreOption.CatLaunch, "这个内核的启动参数",
                "「" + (def != null ? def.Title : CoreId) + "」不用 LARP 的主机档位和 LARP_* 变量，" +
                "所以这里列的是它自己那一套启动相关的开关。");
        }

        // ------------------------------------------------------------------ 附加命令行参数（每个内核一份）

        private void BuildExtraArgsCard()
        {
            var extra = new SlateCard("附加命令行参数", "terminal");
            var layout = new CardLayout(extra);
            layout.Note("加进这个内核主程序的启动参数。只填它文档里有的，写错会导致启动失败。", Theme.Faint);

            string key = ExtraArgsKey;
            var box = StagedField(key, "附加命令行参数", Win.Prefs.Get(key) ?? string.Empty,
                value => Win.Prefs.Set(key, value ?? string.Empty), true, 0);
            box.Size = new Size(layout.W, Theme.Px(30));
            layout.Put(box, layout.X, layout.Y, layout.W, Theme.Px(30));
            layout.Gap(38);

            layout.StartButtons();
            var langZh = layout.Button("填入 --lang zh-CN", ButtonKind.Ghost, "edit", 170, 30);
            var clearArgs = layout.Button("清空", ButtonKind.Ghost, "trash", 90, 30);
            layout.EndButtons();
            if (UsesCatalog)
                layout.Note("game_taa / compile_threads / fg_hudless / wave_lanes 在「画质与性能」页设，不用在这里填。", Theme.Faint);

            langZh.Click += (s, e) =>
            {
                string text = (box.Text ?? string.Empty).Trim();
                if (text.IndexOf("--lang", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Win.SetStatus("附加参数里已经有 --lang 了。");
                    return;
                }
                box.Text = text.Length == 0 ? "--lang zh-CN" : text + " --lang zh-CN";
            };
            clearArgs.Click += (s, e) => box.Text = string.Empty;

            Stack.AddCard(extra, layout.Y);
        }

        // ------------------------------------------------------------------ 自定义 LARP_* 覆盖

        private void BuildCustomEnvCard()
        {
            var custom = new SlateCard("自定义 LARP_* 覆盖", "edit");
            var layout = new CardLayout(custom);
            _customEnvBox = new SlateField(true, true, false) { Text = Win.Settings.Get("custom_env") ?? string.Empty };
            layout.Put(_customEnvBox, layout.X, layout.Y, layout.W, Theme.Px(120));
            layout.Gap(128);
            layout.Note("每行一条 KEY=VALUE，只接受 LARP_ 开头的变量；其它行会被忽略并在日志里提示。\r\n" +
                        "上面那些下拉改的也是这份内容，这里可以直接手写覆盖。", Theme.Faint);

            _customEnvBox.TextChanged += (s, e) =>
            {
                string text = (_customEnvBox.Text ?? string.Empty).Trim();
                Stage("custom_env", "自定义环境变量", Win.Settings.Get("custom_env") ?? string.Empty, text,
                    value => CustomEnvStore.Save(Win.Paths, Win.Settings, value));
            };

            Stack.AddCard(custom, layout.Y);
        }

        // ------------------------------------------------------------------ 行

        private void AddEnvRow(CardLayout layout, EnvOption option)
        {
            int controlWidth = Theme.Px(260);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            layout.Text(option.Label, layout.X, layout.Y, captionWidth, Theme.Px(20), Theme.Ink, Theme.Ui);
            var badge = Widgets.Badge(option.Key, Theme.BorderHot);
            badge.TextColor = Theme.Dim;
            layout.Put(badge, layout.X + captionWidth - badge.Width - Theme.Px(4), layout.Y - Theme.Px(1), badge.Width, badge.Height);

            int aboutHeight = Theme.MeasureHeight(option.About, Theme.Small, captionWidth);
            layout.Text(option.About, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);

            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));

            string key = "env:" + option.Key;
            string envKey = option.Key;
            SlateCombo combo = StagedCombo(key, option.Label, option.Values, option.Labels,
                _env.Get(option.Key) ?? string.Empty, value => WriteEnvFor(envKey, value), true, 260);
            layout.Put(combo, layout.X + captionWidth + Theme.Px(18), layout.Y + Math.Max(0, (rowHeight - combo.Height) / 2), controlWidth, combo.Height);

            layout.Y += rowHeight + Theme.Px(12);
        }

        private void AddEnvTextRow(CardLayout layout, EnvText option)
        {
            int controlWidth = Theme.Px(260);
            int captionWidth = layout.W - controlWidth - Theme.Px(18);

            layout.Text(option.Label, layout.X, layout.Y, captionWidth, Theme.Px(20), Theme.Ink, Theme.Ui);
            var badge = Widgets.Badge(option.Key, Theme.BorderHot);
            badge.TextColor = Theme.Dim;
            layout.Put(badge, layout.X + captionWidth - badge.Width - Theme.Px(4), layout.Y - Theme.Px(1), badge.Width, badge.Height);

            int aboutHeight = Theme.MeasureHeight(option.About, Theme.Small, captionWidth);
            layout.Text(option.About, layout.X, layout.Y + Theme.Px(21), captionWidth, aboutHeight, Theme.Dim, Theme.Small);

            int rowHeight = Math.Max(Theme.Px(30), Theme.Px(21) + aboutHeight + Theme.Px(4));

            string key = "env:" + option.Key;
            string envKey = option.Key;
            SlateField field = StagedField(key, option.Label, _env.Get(option.Key) ?? string.Empty,
                value => WriteEnvFor(envKey, value), true, 260);
            layout.Put(field, layout.X + captionWidth + Theme.Px(18), layout.Y + Math.Max(0, (rowHeight - Theme.Px(30)) / 2),
                controlWidth, Theme.Px(30));
            layout.Y += rowHeight + Theme.Px(4);
            layout.Note(option.Hint, Theme.Faint);
        }

        /// <summary>把一个 LARP_* 变量写进 custom_env（整份重写，保存时才落盘）。</summary>
        private void WriteEnvFor(string envKey, string value)
        {
            _env.Set(envKey, value ?? string.Empty);
            CustomEnvStore.Save(Win.Paths, Win.Settings, _env.Serialize());
        }

        private void RunNvProfile(int mb, bool remove)
        {
            try
            {
                LaunchPlan plan = Planner.BuildNvProfile(Win.Paths, mb, remove);
                Win.AppendLog("== " + plan.Title + " ==");
                Win.AppendLog(plan.CommandLine);
                int code = LarpRunner.RunElevated(plan);
                Win.SetStatus("NVIDIA 着色器堆配置完成，退出码 " + code + "。");
            }
            catch (Exception ex)
            {
                Win.SetStatus("执行失败：" + ex.Message);
            }
        }
    }
}

