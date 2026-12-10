using System;
using System.Collections.Generic;
using System.IO;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// Explains a game folder verdict in words the user can act on.
    /// DoujieHub.Core only reports "缺少 ttdb_graphics.ttpf"; this adds what was expected, what was
    /// actually found and what can be done about it.
    /// </summary>
    internal sealed class GameDiag
    {
        public string GameDir;
        public bool Exists;
        public bool HasTitleExe;
        public bool HasGraphics;
        public bool GraphicsVerified;
        public long GraphicsSize;
        public bool Ok;
        public bool CoreOk;
        public bool GraphicsAnywhere;
        public string CoreMessage;

        public string ExpectedPath;
        public long ExpectedMin;
        public long ExpectedMax;
        public readonly List<string> Found = new List<string>();

        public bool Ignored;
        public bool CanLaunch;
        public string Headline;
        public string Detail;

        public static GameDiag Inspect(AppPaths paths, string gameDir, bool ignoreGraphics)
        {
            var diag = new GameDiag
            {
                GameDir = gameDir,
                Ignored = ignoreGraphics,
                ExpectedMin = AppPaths.GraphicsVerifiedMin,
                ExpectedMax = AppPaths.GraphicsVerifiedMax
            };
            diag.ExpectedPath = string.IsNullOrEmpty(gameDir)
                ? AppPaths.GraphicsFileName
                : Path.Combine(gameDir, AppPaths.GraphicsFileName);

            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
            {
                diag.Headline = "尚未设置游戏目录（需要包含 " + AppPaths.TitleExeName + " 的文件夹）。";
                diag.Detail = string.Empty;
                return diag;
            }

            diag.Exists = true;

            GameDirCheck check = null;
            try
            {
                check = paths.CheckGameDir(gameDir);
            }
            catch (Exception ex)
            {
                diag.CoreMessage = "检测失败：" + ex.Message;
            }

            if (check != null)
            {
                diag.HasTitleExe = check.HasTitleExe;
                diag.HasGraphics = check.HasGraphics;
                diag.GraphicsVerified = check.GraphicsVerified;
                diag.GraphicsSize = check.GraphicsSize;
                diag.CoreOk = check.Ok;
                diag.CoreMessage = check.Message;
            }
            else
            {
                diag.HasTitleExe = File.Exists(Path.Combine(gameDir, AppPaths.TitleExeName));
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string candidate in Candidates(gameDir))
            {
                if (!seen.Add(candidate)) continue;
                try
                {
                    var info = new FileInfo(candidate);
                    if (!info.Exists) continue;
                    diag.Found.Add(Relative(gameDir, candidate) + "　·　" + Fs.HumanBytes(info.Length));
                }
                catch (Exception)
                {
                    // unreadable candidate, ignore
                }
            }

            diag.GraphicsAnywhere = diag.Found.Count > 0;
            // LARP's own check wants ttdb_graphics.ttpf in the game root with a very specific size, but
            // several legitimate builds ship it deeper (data\ttdb\graphics\) and launch perfectly well.
            // Accept any copy that lives inside the game folder instead of blocking the launch on it.
            diag.Ok = diag.CoreOk || (diag.HasTitleExe && diag.GraphicsAnywhere);
            diag.CanLaunch = diag.HasTitleExe && (diag.Ok || ignoreGraphics);
            diag.Headline = BuildHeadline(diag);
            diag.Detail = BuildDetail(diag);
            return diag;
        }

        private static IEnumerable<string> Candidates(string root)
        {
            string name = AppPaths.GraphicsFileName;
            var direct = new[]
            {
                Path.Combine(root, name),
                Path.Combine(root, "data", "ttdb", "graphics", name),
                Path.Combine(root, "data", "ttdb", name),
                Path.Combine(root, "ttdb", "graphics", name)
            };
            foreach (string path in direct) yield return path;

            // Depth-limited walk: a full game folder is ~100 GB, so only follow folders that can
            // plausibly hold the pack (data / ttdb / graphics) below the top level.
            var queue = new Queue<KeyValuePair<string, int>>();
            queue.Enqueue(new KeyValuePair<string, int>(root, 0));
            while (queue.Count > 0)
            {
                KeyValuePair<string, int> current = queue.Dequeue();
                if (current.Value >= 4) continue;

                string[] dirs;
                try
                {
                    dirs = Directory.GetDirectories(current.Key);
                }
                catch (Exception)
                {
                    continue;
                }

                foreach (string dir in dirs)
                {
                    string leaf = Path.GetFileName(dir);
                    if (leaf.StartsWith(".", StringComparison.Ordinal)) continue;
                    bool relevant = current.Value == 0 ||
                                    leaf.IndexOf("ttdb", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    leaf.Equals("graphics", StringComparison.OrdinalIgnoreCase) ||
                                    leaf.Equals("data", StringComparison.OrdinalIgnoreCase);
                    if (!relevant) continue;

                    queue.Enqueue(new KeyValuePair<string, int>(dir, current.Value + 1));
                    string candidate = Path.Combine(dir, name);
                    if (File.Exists(candidate)) yield return candidate;
                }
            }
        }

        private static string Relative(string root, string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                string baseDir = Path.GetFullPath(root).TrimEnd('\\') + "\\";
                if (full.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase)) return full.Substring(baseDir.Length);
                return full;
            }
            catch (Exception)
            {
                return path;
            }
        }

        private static string BuildHeadline(GameDiag diag)
        {
            if (diag.Ok && diag.CoreOk)
                return "✓ " + (string.IsNullOrEmpty(diag.CoreMessage) ? "游戏目录可用。" : diag.CoreMessage);
            if (diag.Ok)
                return "✓ 游戏目录可用（图形数据包位置与 LARP 预期不同，但游戏可以正常启动）。";
            if (!diag.HasTitleExe) return "✗ 没有找到 " + AppPaths.TitleExeName + "，这个文件夹不是游戏目录。";
            if (diag.Ignored) return "⚠ 图形数据包校验未通过（已按你的设置忽略），可以尝试启动。";
            return "✗ " + (string.IsNullOrEmpty(diag.CoreMessage) ? "游戏目录校验未通过。" : diag.CoreMessage);
        }

        private static string BuildDetail(GameDiag diag)
        {
            var text = new System.Text.StringBuilder();

            if (diag.Ok && !diag.CoreOk)
            {
                text.AppendLine("LARP 自带的校验要求 " + AppPaths.GraphicsFileName + " 放在游戏根目录，且大小在 " +
                                Gb(diag.ExpectedMin) + " ~ " + Gb(diag.ExpectedMax) + " 之间。");
                text.AppendLine("你的游戏里它在下面这个位置：");
                foreach (string found in diag.Found) text.AppendLine("　· " + found);
                text.AppendLine("LARP 的判断写死了路径和大小，所以会报「缺少」，但游戏本身照常能进、能玩。");
                text.AppendLine("启动器已经改成「只要游戏目录里找得到就算合格」，不需要再打开下面的忽略开关。");
                text.AppendLine("如果你换了游戏版本后真的启动失败，再回到这里点「图形包诊断」看看。");
            }
            else if (!diag.Ok)
            {
                text.AppendLine("LARP 要求游戏根目录里有 " + AppPaths.GraphicsFileName +
                                "（图形数据包），大小在 " + Gb(diag.ExpectedMin) + " ~ " +
                                Gb(diag.ExpectedMax) + " 之间。");
                text.AppendLine("期望路径：" + diag.ExpectedPath);
                if (diag.Found.Count > 0)
                {
                    text.AppendLine("实际找到：");
                    foreach (string found in diag.Found) text.AppendLine("　· " + found);
                    text.AppendLine("路径或大小都对不上，所以被判为不合格。");
                }
                else
                {
                    text.AppendLine("实际找到：没有（整个游戏目录里都没有这个文件）。");
                }
                text.AppendLine("可以这样处理：① 换成 LARP 预期的那种游戏版本；② 打开下面的「忽略图形数据包校验」先试着启动；③ 到「内核管理」页的更新区装最新版（LARP 官方现在也带 AMD 包）试试。");
            }
            else if (diag.Found.Count > 0)
            {
                text.AppendLine("图形数据包：" + diag.Found[0]);
            }

            return text.ToString().TrimEnd();
        }

        private static string Gb(long bytes)
        {
            return (bytes / 1073741824.0).ToString("0.00") + " GB";
        }
    }

    /// <summary>Launcher-only settings that DoujieHub.Core's LauncherSettings has no slot for.</summary>
    internal sealed class LauncherPrefs
    {
        private readonly Dictionary<string, string> _values =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string FilePath { get; private set; }

        public void Load(string path)
        {
            FilePath = path;
            _values.Clear();
            try
            {
                if (!File.Exists(path)) return;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("[")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    _values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch (Exception)
            {
                // a broken prefs file must never stop the launcher
            }
        }

        public void Save()
        {
            if (string.IsNullOrEmpty(FilePath)) return;
            try
            {
                var builder = new System.Text.StringBuilder();
                builder.AppendLine("; LARP 启动器自己的设置（与 DoujieHub.Core 的 launcher.ini 分开）");
                foreach (KeyValuePair<string, string> item in _values)
                {
                    builder.Append(item.Key).Append('=').Append(item.Value.Replace("\r", " ").Replace("\n", " ")).AppendLine();
                }
                Fs.WriteAllTextAtomic(FilePath, builder.ToString());
            }
            catch (Exception)
            {
                // ignore
            }
        }

        public string Get(string key, string fallback = null)
        {
            string value;
            return _values.TryGetValue(key, out value) ? value : fallback;
        }

        public void Set(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) _values.Remove(key);
            else _values[key] = value;
        }

        public bool GetBool(string key, bool fallback = false)
        {
            string value = Get(key);
            if (string.IsNullOrEmpty(value)) return fallback;
            return value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                   value.Equals("yes", StringComparison.OrdinalIgnoreCase);
        }

        public void SetBool(string key, bool value)
        {
            Set(key, value ? "1" : "0");
        }
    }
}
