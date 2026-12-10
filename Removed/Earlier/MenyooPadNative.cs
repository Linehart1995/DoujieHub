using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// Menyoo v3.3.2 起原生支持改手柄呼出键，写在 menyooConfig.ini 的 [controls] 段：
    ///   pad_open_combo_enabled = true|false
    ///   pad_open_combo_mask    = 0x....   （XInput 位掩码）
    ///   controller_glyphs      = auto|...
    /// 有了它就不需要再往 dxgi.dll 里打门控补丁了。这里负责读写这三项。
    /// </summary>
    internal static class MenyooPadNative
    {
        private const string Section = "controls";
        private const string KeyEnabled = "pad_open_combo_enabled";
        private const string KeyMask = "pad_open_combo_mask";
        private const string KeyGlyphs = "controller_glyphs";

        /// <summary>上游给的 8 个双键预设（v3.3.2 起）。</summary>
        public sealed class Preset
        {
            public string Name;
            public uint Mask;
            public Preset(string name, uint mask) { Name = name; Mask = mask; }
        }

        public static readonly Preset[] Presets =
        {
            new Preset("RB + 十字键下（上游默认）", 0x0800 | 0x0080),
            new Preset("LB + RB",                 0x0400 | 0x0800),
            new Preset("LB + 十字键下",           0x0400 | 0x0080),
            new Preset("LB + 十字键右",           0x0400 | 0x0200),
            new Preset("RB + 十字键右",           0x0800 | 0x0200),
            new Preset("LB + Back/View",          0x0400 | 0x0002),
            new Preset("RB + Back/View",          0x0800 | 0x0002),
            new Preset("RB + 十字键左（旧默认）", 0x0800 | 0x0100)
        };

        public static string ConfigPath(AppPaths paths)
        {
            return MenyooUpdate.ConfigPath(paths);
        }

        /// <summary>这个版本的 dxgi.dll 支不支持原生改键。看它里面有没有那个配置键名。</summary>
        public static bool Supported(AppPaths paths)
        {
            try
            {
                string dll = MenyooPad.DllPath(paths);
                if (string.IsNullOrEmpty(dll) || !File.Exists(dll)) return false;
                byte[] data = File.ReadAllBytes(dll);
                return MenyooPad.IndexOf(data, Encoding.ASCII.GetBytes(KeyMask), 0) >= 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool ReadEnabled(AppPaths paths, bool fallback)
        {
            try
            {
                string path = ConfigPath(paths);
                if (!File.Exists(path)) return fallback;
                string v = IniFile.Load(path).Get(Section, KeyEnabled, null);
                if (string.IsNullOrWhiteSpace(v)) return fallback;
                v = v.Trim().ToLowerInvariant();
                return v == "true" || v == "1" || v == "yes" || v == "on";
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        /// <summary>读当前的掩码。没写过就返回 null（表示「用上游默认」）。</summary>
        public static uint? ReadMask(AppPaths paths)
        {
            try
            {
                string path = ConfigPath(paths);
                if (!File.Exists(path)) return null;
                string v = IniFile.Load(path).Get(Section, KeyMask, null);
                if (string.IsNullOrWhiteSpace(v)) return null;
                v = v.Trim();
                if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) v = v.Substring(2);
                uint mask;
                return uint.TryParse(v, System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out mask) ? (uint?)mask : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string ReadGlyphs(AppPaths paths, string fallback)
        {
            try
            {
                string path = ConfigPath(paths);
                if (!File.Exists(path)) return fallback;
                string v = IniFile.Load(path).Get(Section, KeyGlyphs, null);
                return string.IsNullOrWhiteSpace(v) ? fallback : v.Trim();
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        public static void Write(AppPaths paths, bool enabled, uint mask, string glyphs, Action<string> log)
        {
            string path = ConfigPath(paths);
            Fs.EnsureParent(path);
            IniFile ini = File.Exists(path) ? IniFile.Load(path) : IniFile.Load(CreateEmpty(path));
            ini.Set(Section, KeyEnabled, enabled ? "true" : "false");
            ini.Set(Section, KeyMask, "0x" + mask.ToString("X4"));
            if (!string.IsNullOrWhiteSpace(glyphs)) ini.Set(Section, KeyGlyphs, glyphs);
            ini.Save();
            if (log != null)
                log("手柄呼出键已写进 menyooConfig.ini：" + (enabled ? "启用" : "停用") +
                    "，组合 = " + Describe(mask) + "（0x" + mask.ToString("X4") + "）");
        }

        private static string CreateEmpty(string path)
        {
            File.WriteAllText(path, "; Menyoo DX12 Configuration\r\n[settings]\r\n", new UTF8Encoding(false));
            return path;
        }

        /// <summary>把掩码说成人话，例如「RB + 十字键上」。</summary>
        public static string Describe(uint mask)
        {
            var names = new List<string>();
            foreach (MenyooPad.PadButton b in MenyooPad.Buttons)
                if ((mask & b.Bit) != 0) names.Add(b.Name);
            return names.Count == 0 ? "（没选任何键）" : string.Join(" + ", names.ToArray());
        }

        /// <summary>找出和这个掩码对应的预设序号，找不到返回 -1。</summary>
        public static int PresetIndex(uint mask)
        {
            for (int i = 0; i < Presets.Length; i++)
                if (Presets[i].Mask == mask) return i;
            return -1;
        }
    }
}
