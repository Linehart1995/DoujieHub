using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace DoujieHub
{
    /// <summary>
    /// 联网列出某个内核有哪些版本、每个版本有哪些可下的包。
    ///
    /// 全部由启动器自己抓接口 / 页面解析，不依赖任何外部工具。认识四种来源：
    ///   · GitHub REST API（api.github.com/repos/…/releases）
    ///   · GitHub 发布页 / Atom（github.com/…/releases、…/releases.atom）
    ///   · Gitea API（/api/v1/repos/…/releases）—— jaxe 用的就是它
    ///   · 直接是一条下载链接（…/releases/download/…zip、…/attachments/…、或者任何 .zip/.exe）
    /// 抓不到就换下一个链接，所以每个内核可以配主链接 + 备用链接 + 不走代理也能连的镜像。
    /// </summary>
    internal static class CoreReleases
    {
        public sealed class Asset
        {
            public string Name = string.Empty;
            public string Url = string.Empty;
            public long Size;

            public string SizeText
            {
                get
                {
                    if (Size <= 0) return string.Empty;
                    double mb = Size / 1024.0 / 1024.0;
                    return mb >= 1024 ? (mb / 1024.0).ToString("0.0") + " GB" : mb.ToString("0.0") + " MB";
                }
            }
        }

        public sealed class Release
        {
            public string Tag = string.Empty;
            public string Title = string.Empty;
            public string Published = string.Empty;
            public string PageUrl = string.Empty;
            public bool Prerelease;
            public string Notes = string.Empty;
            public List<Asset> Assets = new List<Asset>();

            /// <summary>附件页没抓到时的原因（抓到了就是空）。界面要能说清楚为什么「没有可下的包」。</summary>
            public string AssetError = string.Empty;

            /// <summary>这个版本里最合适的那个包（优先 zip，其次 exe）。</summary>
            public Asset Best
            {
                get
                {
                    Asset zip = null, exe = null, any = null;
                    foreach (Asset a in Assets)
                    {
                        string n = a.Name.ToLowerInvariant();
                        if (n.EndsWith(".sig") || n.EndsWith(".sha256") || n.EndsWith(".txt") ||
                            n.EndsWith(".md") || n.EndsWith(".cmd") || n.EndsWith(".ps1") || n.EndsWith(".bat"))
                            continue;
                        // 它自带的那个「启动器」不是内核本体，下载安装它等于装错东西
                        if (n.Contains("launcher") || n.Contains("updater") || n.Contains("installer"))
                            continue;
                        if (any == null) any = a;
                        if (n.EndsWith(".zip") && zip == null) zip = a;
                        else if (n.EndsWith(".exe") && exe == null) exe = a;
                    }
                    return zip ?? exe ?? any;
                }
            }

            public string Display
            {
                get
                {
                    string date = Published;
                    if (date.Length >= 10) date = date.Substring(0, 10);
                    Asset b = Best;
                    string pkg = b == null ? "（没有可下的包）" : b.Name + (b.SizeText.Length > 0 ? "　" + b.SizeText : "");
                    return Tag + (Prerelease ? "　[预发布]" : "") + (date.Length > 0 ? "　" + date : "") + "　·　" + pkg;
                }
            }
        }

        private static string Get(string url, int timeoutMs = 30000)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) DoujieSuperGTA/1.1";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        /// <summary>按内核预设的更新链接逐个尝试（主链接 → 备用链接 → 镜像）。</summary>
        public static List<Release> Fetch(CoreDef def, out string error)
        {
            error = null;
            var all = new List<Release>();
            if (def == null || def.UpdateUrls == null || def.UpdateUrls.Length == 0)
            {
                error = "这个内核没有记录更新地址。在下面「手填链接」里贴一条发布页或直接下载链接也能用。";
                return all;
            }

            var problems = new List<string>();
            foreach (string url in def.UpdateUrls)
            {
                if (string.IsNullOrEmpty(url)) continue;
                try
                {
                    List<Release> got = FetchUrl(url);
                    if (got.Count > 0) { all.AddRange(got); return all; }
                    problems.Add(url + "：没解析出任何版本。");
                }
                catch (Exception ex)
                {
                    problems.Add(url + "：" + ex.Message);
                }
            }

            error = "预设链接都没拿到版本列表：\r\n" + string.Join("\r\n", problems.ToArray()) +
                    "\r\n（如果你开着代理才连得上这些站，换一条不走代理的备用链接，或者在「手填链接」里贴一条镜像地址。）";
            return all;
        }

        /// <summary>解析任意一条链接：接口、发布页、Atom、直接下载链接都认。</summary>
        public static List<Release> FetchUrl(string url)
        {
            var list = new List<Release>();
            if (string.IsNullOrEmpty(url)) return list;

            string low = url.ToLowerInvariant();

            // ---- 直接是一条下载链接：当成「当前版本」这一个条目
            if (LooksLikeDirectDownload(url))
            {
                var a = new Asset { Name = NameFromUrl(url), Url = url };
                var r = new Release
                {
                    Tag = NameFromUrl(url),
                    Title = "直接下载链接",
                    Published = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    PageUrl = url
                };
                r.Assets.Add(a);
                list.Add(r);
                return list;
            }

            // ---- Gitea API（默认只给一条，得多要几页才列得全）
            if (low.Contains("/api/v1/repos/"))
            {
                string u = url.Contains("?") ? url : url + "?limit=50";
                string json = Get(u);
                return ParseGiteaApi(json);
            }

            // ---- GitHub REST API
            if (low.Contains("api.github.com"))
            {
                string json = Get(url);
                return ParseGithubApi(json);
            }

            // ---- GitHub Atom
            if (low.EndsWith(".atom"))
            {
                string xml = Get(url);
                return ParseAtom(xml, url);
            }

            // ---- 发布页（GitHub / Gitea 通用）
            string html = Get(url);
            return ParseReleasesPage(html, url);
        }

        public static bool LooksLikeDirectDownload(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            string low = url.ToLowerInvariant();
            if (low.Contains("/releases/download/") || low.Contains("/attachments/") ||
                low.Contains("/archive/") || low.Contains("download?"))
                return true;
            foreach (string ext in new[] { ".zip", ".7z", ".rar", ".exe", ".msi", ".tar.gz", ".tgz" })
                if (low.EndsWith(ext)) return true;
            return false;
        }

        private static string NameFromUrl(string url)
        {
            try
            {
                string path = new Uri(url).AbsolutePath;
                string name = path.Substring(path.LastIndexOf('/') + 1);
                return Uri.UnescapeDataString(name);
            }
            catch (Exception) { return url; }
        }

        // ---------------------------------------------------------------- JSON 对象切分

        /// <summary>
        /// 把 JSON 数组里每个顶层对象的原文切出来（按大括号配对，跳过字符串里的括号）。
        /// 以前是拿 tag_name 往前截 600 个字符当窗口，结果窗口里先出现的是上一个版本作者块的
        /// html_url，发布页地址就被认成 https://github.com/&lt;作者&gt;，附件页永远抓不到。
        /// </summary>
        private static List<string> SplitObjects(string json)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(json)) return list;
            int depth = 0, start = -1;
            bool inStr = false, esc = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr)
                {
                    if (esc) { esc = false; continue; }
                    if (c == '\\') { esc = true; continue; }
                    if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') { inStr = true; continue; }
                if (c == '{')
                {
                    if (depth == 0) start = i;
                    depth++;
                    continue;
                }
                if (c == '}')
                {
                    depth--;
                    if (depth == 0 && start >= 0)
                    {
                        list.Add(json.Substring(start, i - start + 1));
                        start = -1;
                    }
                }
            }
            return list;
        }

        private static string JsonStr(string obj, string key)
        {
            Match m = Regex.Match(obj, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static bool? JsonBool(string obj, string key)
        {
            Match m = Regex.Match(obj, "\"" + key + "\"\\s*:\\s*(true|false)");
            return m.Success ? (bool?)(m.Groups[1].Value == "true") : null;
        }

        // ---------------------------------------------------------------- GitHub REST

        private static List<Release> ParseGithubApi(string json)
        {
            var list = new List<Release>();
            foreach (string obj in SplitObjects(json))
            {
                string tag = JsonStr(obj, "tag_name");
                if (string.IsNullOrEmpty(tag)) continue;
                var r = new Release { Tag = tag };
                r.Title = JsonStr(obj, "name") ?? string.Empty;
                r.Published = JsonStr(obj, "published_at") ?? string.Empty;
                r.PageUrl = JsonStr(obj, "html_url") ?? string.Empty;
                bool? pre = JsonBool(obj, "prerelease");
                if (pre.HasValue) r.Prerelease = pre.Value;
                list.Add(r);
            }

            foreach (Release r in list) FillGithubAssets(r);
            return list;
        }

        private static void FillGithubAssets(Release r)
        {
            string repo = RepoRootOf(r.PageUrl);
            if (repo == null) { r.AssetError = "发布页地址解析不出仓库根：" + r.PageUrl; return; }
            string page;
            try { page = Get(repo + "/releases/expanded_assets/" + r.Tag); }
            catch (Exception ex) { r.AssetError = "附件页抓取失败：" + ex.Message; return; }

            int before = r.Assets.Count;
            foreach (Match m in Regex.Matches(page, "href=\"(/[^\"]*/releases/download/[^\"]+)\""))
            {
                string rel = m.Groups[1].Value;
                string full = rel.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? rel
                    : new Uri(new Uri(repo), rel).ToString();
                string name = Uri.UnescapeDataString(rel.Substring(rel.LastIndexOf('/') + 1));
                if (name.EndsWith(".sig", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase)) continue;
                r.Assets.Add(new Asset { Name = name, Url = full, Size = SizeFromHtml(page, name) });
            }
            if (r.Assets.Count == before)
                r.AssetError = "附件页里没有 releases/download 链接（页面 " + page.Length + " 字节）";
        }

        private static long SizeFromHtml(string page, string name)
        {
            try
            {
                int at = page.IndexOf(name, StringComparison.OrdinalIgnoreCase);
                if (at < 0) return 0;
                // 大小写在附件名后面很远（中间夹着一大段 SVG），以前只看前后 1200 字符所以一直取不到。
                // 边界取到下一个附件链接为止，免得把下一个包的大小算到这一个头上。
                int next = page.IndexOf("/releases/download/", at + name.Length, StringComparison.OrdinalIgnoreCase);
                int end = next > 0 ? next : Math.Min(page.Length, at + 8000);
                if (end <= at) return 0;
                Match m = Regex.Match(page.Substring(at, end - at), "([0-9]+(?:[.,][0-9]+)?)\\s*(KB|MB|GB)");
                if (!m.Success) return 0;
                double v = double.Parse(m.Groups[1].Value.Replace(",", "."), CultureInfo.InvariantCulture);
                switch (m.Groups[2].Value.ToUpperInvariant())
                {
                    case "KB": return (long)(v * 1024);
                    case "MB": return (long)(v * 1024 * 1024);
                    case "GB": return (long)(v * 1024 * 1024 * 1024);
                }
            }
            catch (Exception) { }
            return 0;
        }

        // ---------------------------------------------------------------- Gitea

        private static List<Release> ParseGiteaApi(string json)
        {
            var list = new List<Release>();
            foreach (string obj in SplitObjects(json))
            {
                string tag = JsonStr(obj, "tag_name");
                if (string.IsNullOrEmpty(tag)) continue;
                var r = new Release { Tag = tag };
                r.Title = JsonStr(obj, "name") ?? string.Empty;
                r.Published = JsonStr(obj, "published_at") ?? string.Empty;
                r.PageUrl = JsonStr(obj, "html_url") ?? string.Empty;
                bool? pre = JsonBool(obj, "prerelease");
                if (pre.HasValue) r.Prerelease = pre.Value;

                foreach (Match am in Regex.Matches(obj,
                    "\"name\"\\s*:\\s*\"([^\"]+)\"\\s*,\\s*\"size\"\\s*:\\s*([0-9]+)[^}]*?\"browser_download_url\"\\s*:\\s*\"([^\"]+)\""))
                {
                    r.Assets.Add(new Asset
                    {
                        Name = am.Groups[1].Value,
                        Url = am.Groups[3].Value.Replace("\\/", "/"),
                        Size = long.Parse(am.Groups[2].Value, CultureInfo.InvariantCulture)
                    });
                }
                if (r.Assets.Count == 0)
                {
                    foreach (Match am in Regex.Matches(obj, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\""))
                    {
                        string u = am.Groups[1].Value.Replace("\\/", "/");
                        r.Assets.Add(new Asset { Name = NameFromUrl(u), Url = u });
                    }
                }
                list.Add(r);
            }
            return list;
        }

        // ---------------------------------------------------------------- Atom

        /// <summary>
        /// 有的发布说明里会带 XML 1.0 不允许的控制字符（larp 的 releases.atom 里就有 0x0C），
        /// 直接解析会整个失败，先把这些字符剔掉。
        /// </summary>
        private static string StripInvalidXml(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c == '\t' || c == '\n' || c == '\r') { sb.Append(c); continue; }
                if (c < 0x20 || (c >= 0xFFFE && c <= 0xFFFF)) continue;
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static List<Release> ParseAtom(string xmlText, string feedUrl)
        {
            var list = new List<Release>();
            System.Xml.Linq.XDocument doc;
            try { doc = System.Xml.Linq.XDocument.Parse(StripInvalidXml(xmlText)); }
            catch (Exception) { return list; }

            System.Xml.Linq.XNamespace atom = "http://www.w3.org/2005/Atom";
            string repo = RepoRootOf(feedUrl.Replace(".atom", string.Empty));
            foreach (System.Xml.Linq.XElement entry in doc.Descendants(atom + "entry"))
            {
                string link = null;
                foreach (System.Xml.Linq.XElement l in entry.Elements(atom + "link"))
                {
                    string rel = (string)l.Attribute("rel");
                    if (rel == null || rel == "alternate") { link = (string)l.Attribute("href"); break; }
                }
                string tag = null;
                if (!string.IsNullOrEmpty(link))
                {
                    int at = link.LastIndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
                    if (at >= 0) tag = Uri.UnescapeDataString(link.Substring(at + "/releases/tag/".Length));
                }
                if (string.IsNullOrEmpty(tag)) continue;

                var r = new Release
                {
                    Tag = tag,
                    Title = (string)entry.Element(atom + "title") ?? tag,
                    Published = (string)entry.Element(atom + "updated") ?? string.Empty,
                    PageUrl = repo != null ? repo + "/releases/tag/" + tag : link
                };
                string lower = (r.Tag + " " + r.Title).ToLowerInvariant();
                r.Prerelease = lower.Contains("rc") || lower.Contains("beta") || lower.Contains("alpha") || lower.Contains("test");
                list.Add(r);
            }
            foreach (Release r in list) FillGithubAssets(r);
            return list;
        }

        // ---------------------------------------------------------------- 发布页

        private static List<Release> ParseReleasesPage(string html, string pageUrl)
        {
            var list = new List<Release>();
            string repo = RepoRootOf(pageUrl);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Match m in Regex.Matches(html, "releases/tag/([^\"'\\s<>]+)"))
            {
                string tag = Uri.UnescapeDataString(m.Groups[1].Value);
                if (!seen.Add(tag)) continue;
                list.Add(new Release
                {
                    Tag = tag,
                    Title = tag,
                    PageUrl = repo != null ? repo + "/releases/tag/" + tag : pageUrl
                });
            }

            // Gitea 的发布页把附件直接写在页面上，先在这里找一遍
            foreach (Release r in list)
            {
                foreach (Match am in Regex.Matches(html,
                    "href=\"([^\"]*/releases/download/" + Regex.Escape(r.Tag) + "/[^\"]+)\""))
                {
                    string rel = am.Groups[1].Value;
                    string full = rel.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                        ? rel
                        : new Uri(new Uri(pageUrl), rel).ToString();
                    string name = Uri.UnescapeDataString(rel.Substring(rel.LastIndexOf('/') + 1));
                    if (name.EndsWith(".sig", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase)) continue;
                    r.Assets.Add(new Asset { Name = name, Url = full });
                }
            }

            // GitHub 的附件在 expanded_assets 里
            foreach (Release r in list)
                if (r.Assets.Count == 0) FillGithubAssets(r);

            return list;
        }

        // ---------------------------------------------------------------- 工具

        private static string RepoRootOf(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            Match m = Regex.Match(url, "(https?://[^/]+/[^/]+/[^/]+)/releases");
            if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(url, "(https?://[^/]+/[^/]+/[^/]+)/?$");
            return m.Success ? m.Groups[1].Value : null;
        }

        // ---------------------------------------------------------------- 下载登记

        /// <summary>下载好的包放在哪（downloads\cores\&lt;内核ID&gt;\）。</summary>
        public static string DownloadDir(DoujieHub.Core.AppPaths paths, string coreId)
        {
            string dir = Path.Combine(paths.ExeDir, "downloads", "cores", DoujieHub.Core.Fs.SafeName(coreId));
            DoujieHub.Core.Fs.EnsureDir(dir);
            return dir;
        }

        public static bool IsDownloaded(DoujieHub.Core.AppPaths paths, string coreId, Release r)
        {
            Asset b = r == null ? null : r.Best;
            if (b == null) return false;
            string p = Path.Combine(DownloadDir(paths, coreId), DoujieHub.Core.Fs.SafeName(b.Name));
            return File.Exists(p);
        }

        public static string DownloadedPath(DoujieHub.Core.AppPaths paths, string coreId, Release r)
        {
            Asset b = r == null ? null : r.Best;
            if (b == null) return null;
            return Path.Combine(DownloadDir(paths, coreId), DoujieHub.Core.Fs.SafeName(b.Name));
        }
    }
}
