using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DoujieHub.Core;

namespace DoujieHub
{
    // ------------------------------------------------------------------ sources

    internal sealed class GithubSource
    {
        public string Id;
        public string Title;
        public string Owner;
        public string Repo;
        public bool Fork;
        public string Blurb;

        public static readonly GithubSource Official = new GithubSource
        {
            Id = "official",
            Title = "官方 LARP",
            // The project moved from gamingwithhomie/larp to larpcity/larp; the old URL only redirects.
            Owner = "larpcity",
            Repo = "larp",
            Fork = false,
            Blurb = "larpcity/larp · 官方渠道：Windows NVIDIA 正式版、windows-amd 测试版，另有 Linux 包（启动器不装）"
        };

        public static readonly GithubSource AmdFork = new GithubSource
        {
            Id = "amd-fork",
            Title = "AMD 分支",
            Owner = "iceboerg00",
            Repo = "larp-amd",
            Fork = true,
            Blurb = "iceboerg00/larp-amd · AMD 修复分支（黑屏修复、RDNA2 测试版、更多 AMD 选项）"
        };

        public static readonly GithubSource[] All = { Official, AmdFork };

        /// <summary>Any other GitHub repo with releases, so the hub can mount more launchers later.</summary>
        public static GithubSource FromRepo(string owner, string repo, string title = null)
        {
            return new GithubSource
            {
                Id = (owner + "-" + repo).ToLowerInvariant(),
                Title = string.IsNullOrEmpty(title) ? repo : title,
                Owner = owner,
                Repo = repo,
                Fork = false,
                Blurb = owner + "/" + repo
            };
        }

        public string ReleasesPage => "https://github.com/" + Owner + "/" + Repo + "/releases";

        public string AtomUrl => ReleasesPage + ".atom";

        public string AssetsUrl(string tag) => ReleasesPage + "/expanded_assets/" + tag;

        public string TagPage(string tag) => ReleasesPage + "/tag/" + tag;

        public override string ToString() => Title;
    }

    internal sealed class GithubAsset
    {
        public string Name;
        public string Url;
        public string Sha256;
        public string SizeText;
        public long Size;
        public string Kind;      // FULL / UPDATE / EXE / OTHER
        public Channel Channel;

        public bool Matches(Channel channel)
        {
            return Channel == Channel.Auto || Channel == channel;
        }
    }

    internal sealed class GithubRelease
    {
        public string Tag;
        public string Title;
        public string HtmlUrl;
        public string Updated;
        public string Notes;
        public bool Prerelease;
        public bool AssetsLoaded;
        /// <summary>Linux / Proton / Steam Deck / macOS releases. Never installable on Windows.</summary>
        public bool NonWindows;
        /// <summary>
        /// Channel the whole release belongs to, read from the tag and title. Official NVIDIA builds are
        /// named <c>larp-v1.2.3-windows-FULL.zip</c> — the word NVIDIA is not in the file name — so the
        /// asset name alone cannot tell the two channels apart; the release tag can.
        /// </summary>
        public Channel ReleaseChannel = Channel.Auto;
        public readonly List<GithubAsset> Assets = new List<GithubAsset>();

        public GithubAsset Find(string kind, Channel channel)
        {
            foreach (GithubAsset asset in Assets)
            {
                if (string.Equals(asset.Kind, kind, StringComparison.OrdinalIgnoreCase) && asset.Matches(channel))
                    return asset;
            }
            return null;
        }

        public bool HasChannel(Channel channel)
        {
            if (NonWindows) return false;
            foreach (GithubAsset asset in Assets)
            {
                if (asset.Kind == "OTHER") continue;
                if (asset.Matches(channel)) return true;
            }
            return false;
        }

        /// <summary>Reads the platform and channel out of the release tag and title.</summary>
        public void DetectPlatform()
        {
            string text = ((Tag ?? string.Empty) + " " + (Title ?? string.Empty)).ToLowerInvariant();
            NonWindows = text.Contains("linux") || text.Contains("proton") ||
                         text.Contains("steam deck") || text.Contains("steamdeck") ||
                         text.Contains("macos") || text.Contains("darwin") ||
                         HasArcToken(text);
            if (NonWindows)
            {
                ReleaseChannel = Channel.Auto;
                return;
            }
            // "v1.2.3-amd", "v1.1.12-amd.2" → AMD; a plain "v1.2.3" on the official repo is Windows NVIDIA.
            ReleaseChannel = text.Contains("amd") ? Channel.Amd : Channel.Nvidia;
        }

        /// <summary>
        /// Intel Arc builds ("v1.3.1-arc-rc.1") are Windows packages, but this launcher only installs the
        /// NVIDIA and AMD channels. Match the whole word so titles such as "architecture" do not trip it.
        /// </summary>
        internal static bool HasArcToken(string lowerText)
        {
            return Regex.IsMatch(lowerText ?? string.Empty, @"(^|[^a-z])arc([^a-z]|$)");
        }

        public string ShortDate
        {
            get
            {
                if (DateTime.TryParse(Updated, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime parsed))
                {
                    return parsed.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                }
                return Updated ?? string.Empty;
            }
        }

        public string Describe()
        {
            return (Prerelease ? "[预发布] " : string.Empty) + Tag + "  ·  " + ShortDate;
        }
    }

    // ------------------------------------------------------------------ client

    /// <summary>
    /// Reads GitHub releases without the REST API (which is rate limited to 60/h and blocked on many
    /// networks): the Atom feed gives the release list, expanded_assets gives the file list.
    /// </summary>
    internal static class GithubClient
    {
        private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";

        private static readonly Regex HrefRegex = new Regex("href=\"([^\"]*/releases/download/[^\"]+)\"", RegexOptions.IgnoreCase);
        private static readonly Regex ShaRegex = new Regex("sha256:([0-9a-fA-F]{64})");
        private static readonly Regex SizeRegex = new Regex("([0-9]+(?:[.,][0-9]+)?\\s*(?:KB|MB|GB))");
        private static readonly Regex DateRegex = new Regex("(\\d{4}-\\d{2}-\\d{2}T[0-9:]+Z)");

        /// <summary>
        /// 发布说明里会带 XML 1.0 不允许的控制字符（larp 的 releases.atom 里就有 0x0C），
        /// 直接 Parse 会整个抛掉，先剔干净。
        /// </summary>
        private static string StripInvalidXml(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var sb = new System.Text.StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c == '\t' || c == '\n' || c == '\r') { sb.Append(c); continue; }
                if (c < 0x20 || (c >= 0xFFFE && c <= 0xFFFF)) continue;
                sb.Append(c);
            }
            return sb.ToString();
        }

        public static List<GithubRelease> ListReleases(HttpClient http, GithubSource source)
        {
            var releases = new List<GithubRelease>();
            string xml = http.GetStringAsync(source.AtomUrl).GetAwaiter().GetResult();
            XDocument doc = XDocument.Parse(StripInvalidXml(xml));
            foreach (XElement entry in doc.Descendants(Atom + "entry"))
            {
                string link = entry.Elements(Atom + "link")
                    .Where(l => (string)l.Attribute("rel") == "alternate")
                    .Select(l => (string)l.Attribute("href"))
                    .FirstOrDefault(h => !string.IsNullOrEmpty(h));

                string tag = null;
                if (!string.IsNullOrEmpty(link))
                {
                    int at = link.LastIndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
                    if (at >= 0) tag = link.Substring(at + "/releases/tag/".Length);
                }
                if (string.IsNullOrEmpty(tag)) continue;

                string title = (string)entry.Element(Atom + "title") ?? tag;
                string content = (string)entry.Element(Atom + "content") ?? string.Empty;

                var release = new GithubRelease
                {
                    Tag = tag,
                    Title = title,
                    HtmlUrl = source.TagPage(tag),
                    Updated = (string)entry.Element(Atom + "updated") ?? string.Empty,
                    Notes = ReleaseParser.StripHtml(content),
                    Prerelease = LooksPrerelease(tag) || LooksPrerelease(title)
                };
                release.DetectPlatform();
                releases.Add(release);
            }
            return releases;
        }

        private static bool LooksPrerelease(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string lower = text.ToLowerInvariant();
            return lower.Contains("test") || lower.Contains("beta") || lower.Contains("alpha") ||
                   lower.Contains("rc") || lower.Contains("pre-release") || lower.Contains("prerelease");
        }

        public static void LoadAssets(HttpClient http, GithubSource source, GithubRelease release)
        {
            if (release.AssetsLoaded) return;
            string html = http.GetStringAsync(source.AssetsUrl(release.Tag)).GetAwaiter().GetResult();
            release.Assets.Clear();
            release.DetectPlatform();

            foreach (string chunk in html.Split(new[] { "<li" }, StringSplitOptions.RemoveEmptyEntries))
            {
                Match href = HrefRegex.Match(chunk);
                if (!href.Success) continue;

                string relative = href.Groups[1].Value;
                string name = relative.Substring(relative.LastIndexOf('/') + 1);
                name = Uri.UnescapeDataString(name);
                if (name.StartsWith("Source code", StringComparison.OrdinalIgnoreCase)) continue;

                var asset = new GithubAsset
                {
                    Name = name,
                    Url = relative.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                        ? relative
                        : "https://github.com" + relative
                };

                Match sha = ShaRegex.Match(chunk);
                if (sha.Success) asset.Sha256 = sha.Groups[1].Value.ToLowerInvariant();

                Match size = SizeRegex.Match(chunk);
                if (size.Success)
                {
                    asset.SizeText = size.Groups[1].Value.Trim();
                    asset.Size = ParseSize(asset.SizeText);
                }

                Match date = DateRegex.Match(chunk);
                if (date.Success && string.IsNullOrEmpty(release.Updated)) release.Updated = date.Groups[1].Value;

                Classify(asset, release);
                if (asset.Kind == "OTHER") continue;
                release.Assets.Add(asset);
            }
            release.AssetsLoaded = true;
        }

        private static long ParseSize(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            string[] parts = text.Replace(",", ".").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return 0;
            if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double value)) return 0;
            switch (parts[1].ToUpperInvariant())
            {
                case "KB": return (long)(value * 1024);
                case "MB": return (long)(value * 1024 * 1024);
                case "GB": return (long)(value * 1024 * 1024 * 1024);
                default: return 0;
            }
        }

        private static void Classify(GithubAsset asset, GithubRelease release)
        {
            string name = asset.Name;
            string upper = name.ToUpperInvariant();

            if (upper.EndsWith(".SHA256") || upper.EndsWith(".SIG") || upper.EndsWith(".TXT") ||
                upper.EndsWith(".PS1") || upper.EndsWith(".MD") || upper.EndsWith(".BAT") || upper.EndsWith(".CMD"))
            {
                asset.Kind = "OTHER";
                return;
            }

            // Linux/Proton and macOS builds are never installable on Windows: keep them out of the
            // installable set so they cannot be picked for the wrong channel. This is checked on the
            // file name and on the whole release, because a Linux release may ship assets whose own
            // name says nothing about the platform.
            if (release != null && release.NonWindows)
            {
                asset.Kind = "OTHER";
                asset.Channel = Channel.Auto;
                return;
            }
            if (upper.Contains("LINUX") || upper.Contains("PROTON") || upper.Contains("MACOS") || upper.Contains("DARWIN") ||
                GithubRelease.HasArcToken(name.ToLowerInvariant()))
            {
                asset.Kind = "OTHER";
                asset.Channel = Channel.Auto;
                return;
            }

            if (upper.Contains("FULL")) asset.Kind = "FULL";
            else if (upper.Contains("UPDATE")) asset.Kind = "UPDATE";
            else if (upper.EndsWith(".EXE")) asset.Kind = "EXE";
            else if (upper.EndsWith(".ZIP")) asset.Kind = "FULL";
            else asset.Kind = "OTHER";

            // Official NVIDIA assets are named larp-vX-windows-FULL.zip with no "NVIDIA" in them, so the
            // release tag is what tells the two channels apart. Only fall back to Auto when neither the
            // file name nor the release says anything.
            if (upper.Contains("AMD")) asset.Channel = Channel.Amd;
            else if (upper.Contains("NVIDIA")) asset.Channel = Channel.Nvidia;
            else asset.Channel = release != null ? release.ReleaseChannel : Channel.Auto;
        }
    }

    // ------------------------------------------------------------------ zip inspection

    internal sealed class ZipLayout
    {
        public bool Ok;
        public string Prefix;
        public int Entries;
        public long UncompressedBytes;
        public bool HasData;
        public string Message;

        public static ZipLayout Inspect(string zipPath)
        {
            var layout = new ZipLayout();
            try
            {
                using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                {
                    layout.Entries = archive.Entries.Count;
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        layout.UncompressedBytes += entry.Length;
                        string full = entry.FullName.Replace('\\', '/');
                        if (full.StartsWith("data/", StringComparison.OrdinalIgnoreCase)) layout.HasData = true;
                        if (full.EndsWith("bin/larp.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            layout.Prefix = full.Substring(0, full.Length - "bin/larp.exe".Length);
                            layout.Ok = true;
                        }
                    }
                }
                layout.Message = layout.Ok
                    ? "包含 bin\\larp.exe" + (string.IsNullOrEmpty(layout.Prefix) ? "（包根目录）" : "（位于 " + layout.Prefix + "）") +
                      "，" + layout.Entries + " 个文件，解压后约 " + Fs.HumanBytes(layout.UncompressedBytes) +
                      (layout.HasData ? "，包内自带 data\\（会覆盖现有存档）" : "，包内不含 data\\")
                    : "压缩包里没有 bin\\larp.exe，看起来不是 LARP 运行时包。";
            }
            catch (Exception ex)
            {
                layout.Message = "无法读取压缩包：" + ex.Message;
            }
            return layout;
        }
    }

    // ------------------------------------------------------------------ user data guard

    /// <summary>
    /// LARP packages are meant to be unpacked into a fresh folder; saves, settings and the shader
    /// cache live beside the runtime. This snapshots them before an install and puts back whatever
    /// the new package dropped.
    /// </summary>
    internal static class UserDataGuard
    {
        private static readonly string[] Directories = { "data", "cache" };
        // v1.3.x lets players keep their own launch switches in Larp\user.ps1 / Larp\user.env; no zip
        // ships those two, so they must be snapshotted like the ini files.
        private static readonly string[] Files = { "options.ini", "controls.ini", "bindings.ini", "game-dir.txt", "user.ps1", "user.env" };

        public static string Snapshot(AppPaths paths, out List<string> notes)
        {
            notes = new List<string>();
            string root = paths.LarpRoot;
            if (!Directory.Exists(root)) return null;

            string target = Path.Combine(paths.BackupsRoot, "userdata-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Fs.EnsureDir(target);

            foreach (string name in Directories)
            {
                string source = Path.Combine(root, name);
                if (!Directory.Exists(source)) continue;
                long size = Fs.DirectorySize(source);
                if (name == "cache" && size > 8L * 1024 * 1024 * 1024)
                {
                    notes.Add("cache 目录超过 8 GB，未纳入快照（更新后可能需要重新编译着色器）。");
                    continue;
                }
                try
                {
                    Fs.CopyDirectory(source, Path.Combine(target, name), true);
                    notes.Add("已快照 " + name + "\\（" + Fs.HumanBytes(size) + "）");
                }
                catch (Exception ex)
                {
                    notes.Add("快照 " + name + " 失败：" + ex.Message);
                }
            }

            foreach (string name in Files)
            {
                string source = Path.Combine(root, name);
                if (!File.Exists(source)) continue;
                try
                {
                    File.Copy(source, Path.Combine(target, name), true);
                    notes.Add("已快照 " + name);
                }
                catch (Exception ex)
                {
                    notes.Add("快照 " + name + " 失败：" + ex.Message);
                }
            }
            return target;
        }

        public static void Restore(AppPaths paths, string snapshotDir, List<string> notes)
        {
            if (string.IsNullOrEmpty(snapshotDir) || !Directory.Exists(snapshotDir)) return;
            string root = paths.LarpRoot;

            foreach (string name in Directories)
            {
                string source = Path.Combine(snapshotDir, name);
                if (!Directory.Exists(source)) continue;
                string target = Path.Combine(root, name);
                bool needsRestore = !Directory.Exists(target);
                if (!needsRestore && name == "data")
                {
                    needsRestore = !Directory.Exists(Path.Combine(target, AppPaths.TitleId));
                }
                if (!needsRestore && name == "cache")
                {
                    needsRestore = Fs.DirectorySize(target) < 1024;
                }
                if (!needsRestore) continue;
                try
                {
                    Fs.CopyDirectory(source, target, true);
                    notes.Add("已恢复 " + name + "\\");
                }
                catch (Exception ex)
                {
                    notes.Add("恢复 " + name + " 失败：" + ex.Message);
                }
            }

            foreach (string name in Files)
            {
                string source = Path.Combine(snapshotDir, name);
                if (!File.Exists(source)) continue;
                string target = Path.Combine(root, name);
                try
                {
                    if (!File.Exists(target))
                    {
                        File.Copy(source, target, true);
                        notes.Add("已恢复 " + name);
                    }
                    else if (name == "options.ini")
                    {
                        string merged = MergeIni(File.ReadAllText(target), File.ReadAllText(source));
                        if (merged != null)
                        {
                            Fs.WriteAllTextAtomic(target, merged);
                            notes.Add("已把你的 options.ini 自定义键合并进新包。");
                        }
                    }
                }
                catch (Exception ex)
                {
                    notes.Add("恢复 " + name + " 失败：" + ex.Message);
                }
            }
        }

        /// <summary>Keeps every key of the new file and appends the keys only the old file had.</summary>
        private static string MergeIni(string current, string previous)
        {
            var currentKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in current.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith(";") || trimmed.StartsWith("#")) continue;
                int eq = trimmed.IndexOf('=');
                if (eq <= 0) continue;
                currentKeys.Add(trimmed.Substring(0, eq).Trim());
            }

            var extra = new List<string>();
            foreach (string line in previous.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith(";") || trimmed.StartsWith("#")) continue;
                int eq = trimmed.IndexOf('=');
                if (eq <= 0) continue;
                string key = trimmed.Substring(0, eq).Trim();
                if (currentKeys.Contains(key)) continue;
                currentKeys.Add(key);
                extra.Add(key + " = " + trimmed.Substring(eq + 1).Trim());
            }

            if (extra.Count == 0) return null;
            var builder = new StringBuilder(current.TrimEnd());
            builder.AppendLine();
            builder.AppendLine();
            builder.AppendLine("; 由启动器保留的自定义项");
            foreach (string line in extra) builder.AppendLine(line);
            return builder.ToString();
        }
    }

    // ------------------------------------------------------------------ custom env

    /// <summary>The LARP_* overrides the launcher passes through Planner's custom_env option.</summary>
    internal sealed class CustomEnv
    {
        private readonly List<KeyValuePair<string, string>> _items = new List<KeyValuePair<string, string>>();

        public void Load(string text)
        {
            _items.Clear();
            if (string.IsNullOrEmpty(text)) return;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string value = line.Substring(eq + 1).Trim();
                if (key.Length == 0) continue;
                Set(key, value);
            }
        }

        public string Get(string key)
        {
            foreach (KeyValuePair<string, string> item in _items)
            {
                if (string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase)) return item.Value;
            }
            return null;
        }

        public void Set(string key, string value)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (!string.Equals(_items[i].Key, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrEmpty(value)) _items.RemoveAt(i);
                else _items[i] = new KeyValuePair<string, string>(_items[i].Key, value);
                return;
            }
            if (!string.IsNullOrEmpty(value)) _items.Add(new KeyValuePair<string, string>(key, value));
        }

        public string Serialize()
        {
            var builder = new StringBuilder();
            foreach (KeyValuePair<string, string> item in _items)
            {
                builder.Append(item.Key).Append('=').Append(item.Value).Append('\n');
            }
            return builder.ToString().TrimEnd('\n');
        }

        public int Count => _items.Count;

        /// <summary>现在有哪些变量名（给「一档预设要清掉表外的自定义变量」用）。</summary>
        public IEnumerable<string> Keys
        {
            get
            {
                foreach (KeyValuePair<string, string> item in _items) yield return item.Key;
            }
        }
    }
}
