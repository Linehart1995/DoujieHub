using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace DoujieHub.Core;

public sealed class ReleaseClient
{
	public const string Owner = "gamingwithhomie";

	public const string Repo = "larp";

	private readonly HttpClient _http;

	public string LastSource { get; private set; } = string.Empty;

	public string ApiUrl => "https://api.github.com/repos/gamingwithhomie/larp/releases?per_page=30";

	public static string ReleasePageUrl => "https://github.com/gamingwithhomie/larp/releases";

	public ReleaseClient(HttpClient http)
	{
		_http = http;
	}

	public static string TagPageUrl(string tag)
	{
		return ReleasePageUrl + "/tag/" + tag;
	}

	public static string AssetsUrl(string tag)
	{
		return ReleasePageUrl + "/expanded_assets/" + tag;
	}

	public List<ReleaseInfo> ListReleases()
	{
		List<ReleaseInfo> list = ListViaApi();
		if (list.Count > 0)
		{
			LastSource = "GitHub API";
			return list;
		}
		list = ListViaHtml();
		if (list.Count > 0)
		{
			LastSource = "发布页 HTML（API 不可用或被限流）";
		}
		return list;
	}

	public ReleaseInfo GetLatest(Channel channel)
	{
		List<ReleaseInfo> list = (from r in ListReleases()
			where channel == Channel.Auto || r.Channel == channel
			select r).OrderByDescending((ReleaseInfo r) => r.Version, Comparer<string>.Create((string a, string b) => ReleaseParser.Compare(a, 0, b, 0))).ThenByDescending((ReleaseInfo r) => r.Hotfix).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		ReleaseInfo releaseInfo = list[0];
		Fill(releaseInfo);
		return releaseInfo;
	}

	public ReleaseInfo GetByTag(string tag)
	{
		if (!ReleaseParser.TryParseTag(tag, out var channel, out var version, out var hotfix))
		{
			return null;
		}
		ReleaseInfo releaseInfo = new ReleaseInfo
		{
			Tag = tag,
			Channel = channel,
			Version = version,
			Hotfix = hotfix,
			HtmlUrl = TagPageUrl(tag)
		};
		Fill(releaseInfo);
		return releaseInfo;
	}

	private void Fill(ReleaseInfo release)
	{
		if (release.Assets.Count == 0)
		{
			List<ReleaseAsset> list = AssetsFromApi(release.Tag);
			if (list.Count == 0)
			{
				list = AssetsFromHtml(release.Tag);
			}
			release.Assets.AddRange(list);
		}
		if (string.IsNullOrEmpty(release.Notes))
		{
			string text = NotesFromApi(release.Tag);
			if (string.IsNullOrEmpty(text))
			{
				text = NotesFromHtml(release.Tag);
			}
			ReleaseParser.ParseNotes(release, text);
		}
		if (string.IsNullOrEmpty(release.PublishedAt))
		{
			release.PublishedAt = PublishedFromHtml(release.Tag);
		}
	}

	private List<ReleaseInfo> ListViaApi()
	{
		List<ReleaseInfo> list = new List<ReleaseInfo>();
		string result;
		try
		{
			result = _http.GetStringAsync(ApiUrl).GetAwaiter().GetResult();
		}
		catch (Exception)
		{
			return list;
		}
		object value;
		try
		{
			value = MiniJson.Parse(result);
		}
		catch (FormatException)
		{
			return list;
		}
		List<object> list2 = MiniJson.AsArray(value);
		if (list2 == null)
		{
			return list;
		}
		foreach (object item in list2)
		{
			string @string = MiniJson.GetString(item, "tag_name");
			if (!ReleaseParser.TryParseTag(@string, out var channel, out var version, out var hotfix))
			{
				continue;
			}
			ReleaseInfo releaseInfo = new ReleaseInfo
			{
				Tag = @string,
				Name = (MiniJson.GetString(item, "name") ?? @string),
				HtmlUrl = (MiniJson.GetString(item, "html_url") ?? TagPageUrl(@string)),
				PublishedAt = (MiniJson.GetString(item, "published_at") ?? string.Empty),
				Prerelease = MiniJson.GetBool(item, "prerelease"),
				Channel = channel,
				Version = version,
				Hotfix = hotfix
			};
			foreach (object item2 in MiniJson.GetArray(item, "assets"))
			{
				ReleaseAsset releaseAsset = ReleaseParser.ClassifyAsset(MiniJson.GetString(item2, "name"), MiniJson.GetString(item2, "browser_download_url"), MiniJson.GetLong(item2, "size", 0L));
				if (releaseAsset.Kind != "OTHER")
				{
					releaseInfo.Assets.Add(releaseAsset);
				}
			}
			ReleaseParser.ParseNotes(releaseInfo, MiniJson.GetString(item, "body"));
			list.Add(releaseInfo);
		}
		return list;
	}

	private List<ReleaseAsset> AssetsFromApi(string tag)
	{
		List<ReleaseAsset> list = new List<ReleaseAsset>();
		string result;
		try
		{
			result = _http.GetStringAsync("https://api.github.com/repos/gamingwithhomie/larp/releases/tags/" + tag).GetAwaiter().GetResult();
		}
		catch (Exception)
		{
			return list;
		}
		object value;
		try
		{
			value = MiniJson.Parse(result);
		}
		catch (FormatException)
		{
			return list;
		}
		foreach (object item in MiniJson.GetArray(value, "assets"))
		{
			ReleaseAsset releaseAsset = ReleaseParser.ClassifyAsset(MiniJson.GetString(item, "name"), MiniJson.GetString(item, "browser_download_url"), MiniJson.GetLong(item, "size", 0L));
			if (releaseAsset.Kind != "OTHER")
			{
				list.Add(releaseAsset);
			}
		}
		return list;
	}

	private string NotesFromApi(string tag)
	{
		try
		{
			return MiniJson.GetString(MiniJson.Parse(_http.GetStringAsync("https://api.github.com/repos/gamingwithhomie/larp/releases/tags/" + tag).GetAwaiter().GetResult()), "body");
		}
		catch (Exception)
		{
			return null;
		}
	}

	private List<ReleaseInfo> ListViaHtml()
	{
		List<ReleaseInfo> list = new List<ReleaseInfo>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		for (int i = 1; i <= 3; i++)
		{
			string result;
			try
			{
				result = _http.GetStringAsync(ReleasePageUrl + "?page=" + i).GetAwaiter().GetResult();
			}
			catch (Exception)
			{
				break;
			}
			foreach (Match item in Regex.Matches(result, "/releases/tag/(?<tag>[^\"?#]+)"))
			{
				string text = Uri.UnescapeDataString(item.Groups["tag"].Value);
				if (hashSet.Add(text) && ReleaseParser.TryParseTag(text, out var channel, out var version, out var hotfix))
				{
					list.Add(new ReleaseInfo
					{
						Tag = text,
						Name = text,
						HtmlUrl = TagPageUrl(text),
						Channel = channel,
						Version = version,
						Hotfix = hotfix,
						Prerelease = (channel == Channel.Amd)
					});
				}
			}
			if (list.Count >= 12)
			{
				break;
			}
		}
		return list;
	}

	private List<ReleaseAsset> AssetsFromHtml(string tag)
	{
		List<ReleaseAsset> list = new List<ReleaseAsset>();
		string result;
		try
		{
			result = _http.GetStringAsync(AssetsUrl(tag)).GetAwaiter().GetResult();
		}
		catch (Exception)
		{
			return list;
		}
		foreach (Match item in Regex.Matches(result, "href=\"(?<url>/gamingwithhomie/larp/releases/download/[^\"]+)\""))
		{
			string text = "https://github.com" + item.Groups["url"].Value.Replace("&amp;", "&");
			ReleaseAsset releaseAsset = ReleaseParser.ClassifyAsset(Uri.UnescapeDataString(text.Substring(text.LastIndexOf('/') + 1)), text, 0L);
			if (releaseAsset.Kind != "OTHER")
			{
				list.Add(releaseAsset);
			}
		}
		return list;
	}

	private string NotesFromHtml(string tag)
	{
		try
		{
			string result = _http.GetStringAsync(TagPageUrl(tag)).GetAwaiter().GetResult();
			int num = result.IndexOf("markdown-body", StringComparison.OrdinalIgnoreCase);
			string text = ((num > 0) ? result.Substring(num) : result);
			int num2 = text.IndexOf("</div>", StringComparison.OrdinalIgnoreCase);
			return ReleaseParser.StripHtml((num2 > 0) ? text.Substring(0, num2) : text);
		}
		catch (Exception)
		{
			return null;
		}
	}

	private string PublishedFromHtml(string tag)
	{
		try
		{
			Match match = Regex.Match(_http.GetStringAsync(TagPageUrl(tag)).GetAwaiter().GetResult(), "datetime=\"(?<t>[^\"]+)\"");
			return match.Success ? match.Groups["t"].Value : string.Empty;
		}
		catch (Exception)
		{
			return string.Empty;
		}
	}
}
