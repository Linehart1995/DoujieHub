using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    internal sealed class WorldSmithState
    {
        public string DllPath;
        public string DisabledPath;
        public string ModsDir;
        public string DataDir;      // Larp\mods\worldsmith  (older builds)
        public string SharedDir;    // %LOCALAPPDATA%\worldsmith (newer builds)
        public string SettingsPath;
        public string LogPath;
        public bool Installed;
        public bool Disabled;
        public long Size;
        public DateTime Modified;
        public string MenuKeyRaw;
        public string Language;
    }

    /// <summary>
    /// WorldSmith Trainer VI: a mods-folder DLL (not a dxgi proxy), so it can sit beside Menyoo.
    /// Everything here works without starting the game.
    /// </summary>
    internal static class WorldSmith
    {
        /// <summary>项目主页已经搬到 git.gtahub.st，GitHub 上那份不再更新。</summary>
        public const string ProjectUrl = "https://git.gtahub.st/WorldSmith/WorldSmithTrainerVI/releases";

        /// <summary>
        /// 更新地址：主链接走 git.gtahub.st（Gitea），后面两条是同一个站上不用代理也能连的备用写法。
        /// 读不到再退到 GitHub 上那份旧地址（Source）。
        /// </summary>
        public static readonly string[] UpdateUrls =
        {
            "https://git.gtahub.st/api/v1/repos/WorldSmith/WorldSmithTrainerVI/releases",
            "https://git.gtahub.st/WorldSmith/WorldSmithTrainerVI/releases"
        };

        /// <summary>GitHub 上那份旧地址，只当兜底。</summary>
        public static readonly GithubSource Source =
            GithubSource.FromRepo("worldsmithh", "WorldSmithTrainerVI", "WorldSmith Trainer VI");

        /// <summary>
        /// 按 UpdateUrls 顺序读发布列表（CoreReleases 认 Gitea 接口和发布页），
        /// 都读不到就返回空表，调用方再退到 GitHub。
        /// </summary>
        public static List<CoreReleases.Release> FetchReleases()
        {
            foreach (string url in UpdateUrls)
            {
                try
                {
                    List<CoreReleases.Release> got = CoreReleases.FetchUrl(url);
                    if (got != null && got.Count > 0) return got;
                }
                catch (Exception)
                {
                    // 换下一条
                }
            }
            return new List<CoreReleases.Release>();
        }

        public const string DllName = "worldsmith.dll";
        public const string DisabledName = "worldsmith.dll.disabled";

        /// <summary>F-keys the menu can be bound to; settings.txt stores 69 + the F number.</summary>
        public static readonly string[] FKeys =
        {
            "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12"
        };

        public static readonly string[] Languages = { "en", "zh-CN", "ru", "tr" };

        public static WorldSmithState Probe(AppPaths paths)
        {
            var state = new WorldSmithState
            {
                ModsDir = paths.ModsDir,
                DllPath = Path.Combine(paths.ModsDir, DllName),
                DisabledPath = Path.Combine(paths.ModsDir, DisabledName),
                DataDir = Path.Combine(paths.ModsDir, "worldsmith"),
                SharedDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "worldsmith")
            };

            state.Installed = File.Exists(state.DllPath);
            state.Disabled = !state.Installed && File.Exists(state.DisabledPath);

            string probe = state.Installed ? state.DllPath : state.DisabledPath;
            if (File.Exists(probe))
            {
                try
                {
                    var info = new FileInfo(probe);
                    state.Size = info.Length;
                    state.Modified = info.LastWriteTime;
                }
                catch (Exception)
                {
                    // size is cosmetic
                }
            }

            // newer builds keep one settings folder for every launcher, older ones write beside the DLL
            string shared = Path.Combine(state.SharedDir, "settings.txt");
            string local = Path.Combine(state.DataDir, "settings.txt");
            state.SettingsPath = File.Exists(shared) ? shared : local;

            string sharedLog = Path.Combine(state.SharedDir, "worldsmith.log");
            string localLog = Path.Combine(state.DataDir, "worldsmith.log");
            state.LogPath = File.Exists(sharedLog) ? sharedLog : localLog;

            if (File.Exists(state.SettingsPath))
            {
                List<KeyValuePair<string, string>> items = ReadSettings(state.SettingsPath);
                state.MenuKeyRaw = Get(items, "key_open");
                state.Language = Get(items, "lang");
            }

            return state;
        }

        public static List<KeyValuePair<string, string>> ReadSettings(string path)
        {
            var items = new List<KeyValuePair<string, string>>();
            if (!File.Exists(path)) return items;

            try
            {
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    items.Add(new KeyValuePair<string, string>(line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim()));
                }
            }
            catch (Exception)
            {
                // a broken file must not break the page
            }
            return items;
        }

        public static void SaveSettings(string path, IEnumerable<KeyValuePair<string, string>> items)
        {
            var builder = new StringBuilder();
            foreach (KeyValuePair<string, string> item in items)
                builder.Append(item.Key).Append('=').Append(item.Value).Append("\r\n");
            Fs.EnsureParent(path);
            File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
        }

        public static string Get(List<KeyValuePair<string, string>> items, string key)
        {
            foreach (KeyValuePair<string, string> item in items)
                if (string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase)) return item.Value;
            return null;
        }

        public static void Set(List<KeyValuePair<string, string>> items, string key, string value)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (!string.Equals(items[i].Key, key, StringComparison.OrdinalIgnoreCase)) continue;
                items[i] = new KeyValuePair<string, string>(items[i].Key, value);
                return;
            }
            items.Add(new KeyValuePair<string, string>(key, value));
        }

        // ------------------------------------------------------------------ keys

        public static bool IsFKey(string key)
        {
            return string.Equals(key, "key_open", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "key_act", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(key, "key_fp", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsLanguage(string key)
        {
            return string.Equals(key, "lang", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>"77" is F8: the file stores the virtual key code in hex (F1 = 70 … F12 = 7b).</summary>
        public static string KeyLabel(string raw)
        {
            int value;
            if (!TryKeyCode(raw, out value)) return raw ?? "—";
            int n = value - 0x70 + 1;
            return n >= 1 && n <= 12 ? "F" + n : raw;
        }

        public static string RawForFKey(int n)
        {
            return (0x6F + n).ToString("x", CultureInfo.InvariantCulture);
        }

        public static int FKeyIndex(string raw)
        {
            int value;
            if (!TryKeyCode(raw, out value)) return -1;
            int n = value - 0x70 + 1;
            return n >= 1 && n <= 12 ? n - 1 : -1;
        }

        /// <summary>settings.txt 里的键是十六进制的虚拟键码（WorldSmith 自己按 16 进制读）。</summary>
        private static bool TryKeyCode(string raw, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(raw)) return false;
            return int.TryParse(raw.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }

        public static string LanguageLabel(string code)
        {
            if (string.IsNullOrEmpty(code)) return "（未设置）";
            switch (code.ToLowerInvariant())
            {
                case "en": return "English";
                case "zh-cn": return "简体中文";
                case "ru": return "Русский";
                case "tr": return "Türkçe";
                default: return code;
            }
        }

        // ------------------------------------------------------------------ labels

        public static string Label(string key)
        {
            switch (key.ToLowerInvariant())
            {
                case "key_open": return "打开菜单的键";
                case "key_act": return "执行提示动作的键";
                case "key_fp": return "第一人称切换键";
                case "pad_first_person": return "手柄第一人称";
                case "pad_fp": return "手柄第一人称（旧版键名）";
                case "lang": return "菜单语言";
                case "lang_chosen": return "已选过语言";
                case "toggles": return "功能开关位图";
                case "people": return "路人数量";
                case "traffic": return "车流数量";
                case "guards": return "保镖数量";
                case "god": return "无敌";
                case "ammo": return "无限弹药";
                case "stamina": return "无限体力";
                case "never_wanted": return "永不被通缉";
                case "menu_corner": return "菜单位置";
                case "fly_speed": return "飞行速度";
                case "body_physics": return "胸部物理";
                case "body_physics2": return "臀部物理";
                case "vignette": return "屏幕边缘色";
                case "bond": return "关系状态";
                case "bond_orig": return "原始关系状态";
                case "temper": return "犯罪档案";
                case "temper_orig": return "原始犯罪档案";
                default:
                    if (key.StartsWith("slot", StringComparison.OrdinalIgnoreCase)) return "保存的位置 " + key.Substring(4);
                    return key;
            }
        }

        public static string About(string key)
        {
            switch (key.ToLowerInvariant())
            {
                case "key_open": return "游戏里按这个键开菜单。文件里存的是十六进制的虚拟键码（F1 = 70，F8 = 77，F12 = 7b）。";
                case "key_act": return "菜单底部提示的动作，用这个键执行。";
                case "key_fp": return "第一人称开关（键盘）。新版默认手柄是 RB + 十字键下。";
                case "pad_first_person": return "老版本留下的键名，新版已经不读了（新版用 pad_fp_combo，存十六进制的手柄按钮掩码）。这一行可以删掉。";
                case "pad_fp": return "旧版的手柄第一人称按钮编号。新版已经改名叫 pad_first_person，这一行会被忽略并用新默认值。";
                case "lang": return "菜单语言。翻译由玩家提供，发布包里自带全部语言。";
                case "lang_chosen": return "1 = 已经选过一次语言，不再弹语言选择。";
                case "toggles": return "游戏内所有开关的位图，十六进制。只能在游戏里开关，这里只显示。";
                case "people":
                case "traffic":
                case "guards":
                case "menu_corner":
                case "fly_speed":
                case "body_physics":
                case "body_physics2":
                case "vignette":
                    return "游戏内用左右键调的数值，这里直接改数字也一样（进游戏生效）。";
                case "god":
                case "ammo":
                case "stamina":
                case "never_wanted":
                    return "游戏内的开关状态（1 = 开，0 = 关）。也可以在游戏里直接切换，这里改完进游戏生效。";
                case "bond":
                case "bond_orig":
                case "temper":
                case "temper_orig":
                    return "剧情人物的关系状态 / 犯罪档案，游戏内选「Natural」以外的值时写在这里。";
                default:
                    if (key.StartsWith("slot", StringComparison.OrdinalIgnoreCase)) return "保存的传送位置（坐标 + 朝向）。";
                    return "修改器自己写的键值，原样保留。";
            }
        }

        // ------------------------------------------------------------------ clash

        /// <summary>Static compatibility notes between WorldSmith and Menyoo (no game start needed).</summary>
        public static List<string> ClashLines(WorldSmithState state, bool menyooOn)
        {
            var lines = new List<string>();

            if (state == null || (!state.Installed && !state.Disabled))
            {
                lines.Add("· WorldSmith 没有安装（mods 目录里没有 worldsmith.dll）。");
                return lines;
            }

            lines.Add("✓ WorldSmith 和 Menyoo 都是 mods 目录里的 DLL（Menyoo 是改名成 MenyooDX12.dll 的那份，官方 mods 文件夹模式）：可以同时存在。");
            lines.Add("✓ 文件不重叠：WorldSmith 用 %LOCALAPPDATA%\\worldsmith，Menyoo 用 mods\\menyooStuff。");

            string wsKey = KeyLabel(state.MenuKeyRaw);
            lines.Add("✓ 键盘热键不冲突：WorldSmith 是 " + wsKey + "，Menyoo 是 F7。");

            if (menyooOn)
            {
                lines.Add("⚠ 手柄热键有一处撞车：WorldSmith 用 RB + 十字键左开菜单；Menyoo 的菜单呼出默认是 RB/R1 + 十字键下（可在设置里改），" +
                          "但它的「键盘开关热键」手柄对应键是 RB/R1 + 十字键左，两个菜单可能同时打开。键盘玩家不受影响。");
                lines.Add("⚠ 同类功能别同时开：无敌 / 无限弹药 / 永不被通缉 / 刷车 / 刷人 / 天气 / 时间 / 传送 / 钱，两个修改器都有，" +
                          "同时开同一项容易互相覆盖状态。");
                lines.Add("⚠ 不要在两个都启用时用 WorldSmith 菜单里的「Unload worldsmith」：Menyoo 的注入还在，卸载时容易出乱子。");
                lines.Add("· WorldSmith 官方说明：它只用游戏自己的脚本命令，不改游戏代码；真出问题也只停那一项，不会拖垮游戏。");
            }

            return lines;
        }
    }
}
