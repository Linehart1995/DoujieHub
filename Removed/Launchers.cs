using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>One mounted launcher: another branch, another mod launcher, any exe you want in the hub.</summary>
    internal sealed class LauncherEntry
    {
        public string Id;
        public string Name;
        public string Kind;        // github | local
        public string Owner;
        public string Repo;
        public string Root;        // absolute folder
        public string Exe;         // absolute, or relative to Root
        public string Version;
        public string InstalledAt;
        public string Notes;

        public string ExePath
        {
            get
            {
                if (string.IsNullOrEmpty(Exe)) return null;
                try
                {
                    return Path.IsPathRooted(Exe) ? Exe : Path.Combine(Root ?? string.Empty, Exe);
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }

        public bool Ready
        {
            get
            {
                string path = ExePath;
                return !string.IsNullOrEmpty(path) && File.Exists(path);
            }
        }

        public bool IsGithub => string.Equals(Kind, "github", StringComparison.OrdinalIgnoreCase);

        public string SourceLabel => IsGithub ? Owner + "/" + Repo : "本地导入";

        public string StatusText => Ready ? "就绪" : "找不到启动程序（" + (Exe ?? "未指定") + "）";

        public string Describe()
        {
            var text = new StringBuilder();
            text.Append(Name).Append("　·　").Append(SourceLabel);
            if (!string.IsNullOrEmpty(Version)) text.Append("　·　").Append(Version);
            text.Append("　·　").Append(StatusText);
            return text.ToString();
        }
    }

    /// <summary>Reads and writes the mounted-launcher list (plain INI, one [launcher] block each).</summary>
    internal static class LauncherStore
    {
        public static string FilePath(AppPaths paths)
        {
            return Path.Combine(paths.StateRoot, "launchers.ini");
        }

        public static string RootDir(AppPaths paths)
        {
            return Path.Combine(paths.ExeDir, "扩展");
        }

        public static List<LauncherEntry> Load(string file)
        {
            var list = new List<LauncherEntry>();
            try
            {
                if (!File.Exists(file)) return list;

                LauncherEntry current = null;
                foreach (string raw in File.ReadAllLines(file))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;

                    if (line.StartsWith("[", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal))
                    {
                        if (current != null && !string.IsNullOrEmpty(current.Id)) list.Add(current);
                        current = line.Substring(1, line.Length - 2).Trim().Equals("launcher", StringComparison.OrdinalIgnoreCase)
                            ? new LauncherEntry()
                            : null;
                        continue;
                    }

                    if (current == null) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    switch (key.ToLowerInvariant())
                    {
                        case "id": current.Id = value; break;
                        case "name": current.Name = value; break;
                        case "kind": current.Kind = value; break;
                        case "owner": current.Owner = value; break;
                        case "repo": current.Repo = value; break;
                        case "root": current.Root = value; break;
                        case "exe": current.Exe = value; break;
                        case "version": current.Version = value; break;
                        case "installed": current.InstalledAt = value; break;
                        case "notes": current.Notes = value; break;
                    }
                }
                if (current != null && !string.IsNullOrEmpty(current.Id)) list.Add(current);
            }
            catch (Exception)
            {
                // a broken file must never stop the launcher
            }
            return list;
        }

        public static void Save(string file, IEnumerable<LauncherEntry> entries)
        {
            var builder = new StringBuilder();
            builder.AppendLine("; LARP 启动器 · 已挂载的启动器（每段一个，可手动编辑）");
            foreach (LauncherEntry entry in entries)
            {
                builder.AppendLine("[launcher]");
                Write(builder, "id", entry.Id);
                Write(builder, "name", entry.Name);
                Write(builder, "kind", entry.Kind);
                Write(builder, "owner", entry.Owner);
                Write(builder, "repo", entry.Repo);
                Write(builder, "root", entry.Root);
                Write(builder, "exe", entry.Exe);
                Write(builder, "version", entry.Version);
                Write(builder, "installed", entry.InstalledAt);
                Write(builder, "notes", entry.Notes);
                builder.AppendLine();
            }
            Fs.EnsureDir(Path.GetDirectoryName(file));
            Fs.WriteAllTextAtomic(file, builder.ToString());
        }

        private static void Write(StringBuilder builder, string key, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            builder.Append(key).Append('=').Append(value.Replace("\r", " ").Replace("\n", " ")).AppendLine();
        }

        public static string SafeId(string name)
        {
            string text = (name ?? "launcher").Trim();
            var builder = new StringBuilder();
            foreach (char c in text)
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_') builder.Append(char.ToLowerInvariant(c));
                else if (c == ' ' || c == '.') builder.Append('-');
            }
            string id = builder.ToString().Trim('-');
            if (id.Length == 0) id = "launcher";
            return id.Length > 40 ? id.Substring(0, 40) : id;
        }

        public static string UniqueId(IEnumerable<LauncherEntry> entries, string wanted)
        {
            var used = new HashSet<string>(entries.Select(e => e.Id ?? string.Empty), StringComparer.OrdinalIgnoreCase);
            if (!used.Contains(wanted)) return wanted;
            for (int i = 2; i < 100; i++)
            {
                string candidate = wanted + "-" + i;
                if (!used.Contains(candidate)) return candidate;
            }
            return wanted + "-" + DateTime.Now.ToString("HHmmss");
        }

        /// <summary>Picks the most plausible launcher exe inside an extracted folder.</summary>
        public static string FindExe(string root)
        {
            try
            {
                if (!Directory.Exists(root)) return null;

                string[] top = Directory.GetFiles(root, "*.exe", SearchOption.TopDirectoryOnly);
                string pick = Pick(top, root);
                if (pick != null) return Relative(root, pick);

                foreach (string dir in Directory.GetDirectories(root))
                {
                    string[] inner = Directory.GetFiles(dir, "*.exe", SearchOption.TopDirectoryOnly);
                    pick = Pick(inner, root);
                    if (pick != null) return Relative(root, pick);
                }
            }
            catch (Exception)
            {
                // fall through
            }
            return null;
        }

        private static string Pick(string[] candidates, string root)
        {
            if (candidates == null || candidates.Length == 0) return null;
            if (candidates.Length == 1) return candidates[0];

            string folder = Path.GetFileName(root) ?? string.Empty;
            foreach (string file in candidates)
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (name.IndexOf("launch", StringComparison.OrdinalIgnoreCase) >= 0) return file;
                if (name.IndexOf("start", StringComparison.OrdinalIgnoreCase) >= 0) return file;
                if (name.Equals(folder, StringComparison.OrdinalIgnoreCase)) return file;
            }
            return candidates[0];
        }

        public static string Relative(string root, string path)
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
    }

    /// <summary>Downloads a release asset into 扩展\&lt;id&gt; and flattens the archive.</summary>
    internal static class LauncherInstaller
    {
        public static GithubSource SourceFor(LauncherEntry entry)
        {
            return GithubSource.FromRepo(entry.Owner, entry.Repo, entry.Name);
        }

        public static List<GithubRelease> LoadReleases(HttpClient http, GithubSource source, int max = 10)
        {
            List<GithubRelease> releases = GithubClient.ListReleases(http, source);
            foreach (GithubRelease release in releases.Take(max))
            {
                try
                {
                    GithubClient.LoadAssets(http, source, release);
                }
                catch (Exception)
                {
                    // a single release without readable assets is skipped
                }
            }
            return releases;
        }

        /// <summary>Installable asset for a generic launcher: any zip or exe that is not a source archive.</summary>
        public static GithubAsset PickAsset(GithubRelease release)
        {
            if (release == null) return null;
            foreach (GithubAsset asset in release.Assets)
            {
                if (asset.Kind == "FULL" || asset.Kind == "EXE") return asset;
            }
            return release.Assets.FirstOrDefault();
        }

        public static string DescribeRelease(GithubRelease release)
        {
            GithubAsset asset = PickAsset(release);
            return release.Tag + "　·　" + release.ShortDate +
                   (asset != null ? "　·　" + asset.Name + "（" + asset.SizeText + "）" : "　·　没有可安装的包");
        }

        public static void Extract(string zipPath, string targetDir)
        {
            Fs.EnsureDir(targetDir);
            string prefix = CommonPrefix(zipPath);

            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;   // directory entry

                    string full = entry.FullName.Replace('\\', '/');
                    if (!string.IsNullOrEmpty(prefix) && full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        full = full.Substring(prefix.Length);
                    }
                    if (full.Length == 0) continue;

                    string destination;
                    try
                    {
                        destination = Path.GetFullPath(Path.Combine(targetDir, full.Replace('/', Path.DirectorySeparatorChar)));
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    if (!Fs.IsInside(targetDir, destination)) continue;   // zip-slip guard

                    string dir = Path.GetDirectoryName(destination);
                    if (!string.IsNullOrEmpty(dir)) Fs.EnsureDir(dir);
                    entry.ExtractToFile(destination, true);
                }
            }
        }

        private static string CommonPrefix(string zipPath)
        {
            try
            {
                using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                {
                    string prefix = null;
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string full = entry.FullName.Replace('\\', '/');
                        int slash = full.IndexOf('/');
                        if (slash <= 0) return null;               // a file sits at the root: no prefix
                        string head = full.Substring(0, slash + 1);
                        if (prefix == null) prefix = head;
                        else if (!prefix.Equals(head, StringComparison.OrdinalIgnoreCase)) return null;
                    }
                    return prefix;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static void Launch(LauncherEntry entry)
        {
            string exe = entry.ExePath;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) throw new FileNotFoundException("找不到启动程序：" + (exe ?? "未指定"));
            var info = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                WorkingDirectory = Directory.Exists(entry.Root) ? entry.Root : Path.GetDirectoryName(exe)
            };
            Process.Start(info);
        }
    }
}
