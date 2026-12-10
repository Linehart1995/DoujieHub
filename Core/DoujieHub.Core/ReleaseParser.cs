using System;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace DoujieHub.Core;

public static class ReleaseParser
{
	private static readonly Regex TagRegex = new Regex("^v?(?<maj>\\d+)\\.(?<min>\\d+)\\.(?<pat>\\d+)(?:-(?<chan>[a-z0-9]+))?(?:\\.(?<hot>\\d+))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex AssetNameRegex = new Regex("^larp-v?(?<ver>[\\d.]+)-windows-(?<chan>amd|nvidia)-(?<kind>FULL|UPDATE)\\.zip$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	public static bool TryParseTag(string tag, out Channel channel, out string version, out int hotfix)
	{
		channel = Channel.Auto;
		version = string.Empty;
		hotfix = 0;
		if (string.IsNullOrWhiteSpace(tag))
		{
			return false;
		}
		Match match = TagRegex.Match(tag.Trim());
		if (!match.Success)
		{
			return false;
		}
		string text = (match.Groups["chan"].Success ? match.Groups["chan"].Value.ToLowerInvariant() : string.Empty);
		if (text == null || text.Length != 0)
		{
			switch (text)
			{
			case "nvidia":
			case "nv":
				break;
			case "amd":
				goto IL_00a4;
			default:
				return false;
			}
		}
		channel = Channel.Nvidia;
		goto IL_00ab;
		IL_00ab:
		version = match.Groups["maj"].Value + "." + match.Groups["min"].Value + "." + match.Groups["pat"].Value;
		if (match.Groups["hot"].Success)
		{
			int.TryParse(match.Groups["hot"].Value, out hotfix);
		}
		return true;
		IL_00a4:
		channel = Channel.Amd;
		goto IL_00ab;
	}

	public static int Compare(string versionA, int hotfixA, string versionB, int hotfixB)
	{
		int[] array = Parts(versionA);
		int[] array2 = Parts(versionB);
		for (int i = 0; i < 3; i++)
		{
			if (array[i] != array2[i])
			{
				return array[i].CompareTo(array2[i]);
			}
		}
		return hotfixA.CompareTo(hotfixB);
	}

	private static int[] Parts(string version)
	{
		int[] array = new int[3];
		if (string.IsNullOrEmpty(version))
		{
			return array;
		}
		string[] array2 = version.Split(new char[1] { '.' });
		for (int i = 0; i < Math.Min(3, array2.Length); i++)
		{
			int.TryParse(array2[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out array[i]);
		}
		return array;
	}

	public static ReleaseAsset ClassifyAsset(string name, string url, long size)
	{
		ReleaseAsset releaseAsset = new ReleaseAsset
		{
			Name = (name ?? string.Empty),
			Url = (url ?? string.Empty),
			Size = size
		};
		Match match = AssetNameRegex.Match(releaseAsset.Name);
		if (match.Success)
		{
			releaseAsset.Channel = ((!match.Groups["chan"].Value.Equals("amd", StringComparison.OrdinalIgnoreCase)) ? Channel.Nvidia : Channel.Amd);
			releaseAsset.Kind = match.Groups["kind"].Value.ToUpperInvariant();
			return releaseAsset;
		}
		if (releaseAsset.Name.IndexOf("-windows-", StringComparison.OrdinalIgnoreCase) < 0)
		{
			releaseAsset.Kind = "OTHER";
			return releaseAsset;
		}
		if (releaseAsset.Name.IndexOf("FULL", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			releaseAsset.Kind = "FULL";
		}
		else if (releaseAsset.Name.IndexOf("UPDATE", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			releaseAsset.Kind = "UPDATE";
		}
		else
		{
			releaseAsset.Kind = "OTHER";
		}
		return releaseAsset;
	}

	public static void ParseNotes(ReleaseInfo release, string notes)
	{
		if (release == null || string.IsNullOrEmpty(notes))
		{
			return;
		}
		release.Notes = notes;
		Match match = Regex.Match(notes, "Shader Cache Impact:\\s*(?<v>[A-Za-z]+)", RegexOptions.IgnoreCase);
		if (!match.Success)
		{
			match = Regex.Match(notes, "Cache:\\s*(?<v>NONE|PARTIAL|FULL)", RegexOptions.IgnoreCase);
		}
		if (match.Success)
		{
			release.CacheImpact = match.Groups["v"].Value.ToUpperInvariant();
		}
		foreach (ReleaseAsset asset in release.Assets)
		{
			if (!string.IsNullOrEmpty(asset.Name))
			{
				Match match2 = new Regex(Regex.Escape(asset.Name) + "[\\s|`*]{1,20}\\d+(?:\\.\\d+)?\\s*(?:KB|MB|GB)[\\s|`*]{1,20}(?<sha>[0-9A-Fa-f]{64})", RegexOptions.IgnoreCase).Match(notes);
				if (match2.Success)
				{
					asset.Sha256 = match2.Groups["sha"].Value.ToUpperInvariant();
				}
			}
		}
		Match match3 = Regex.Match(notes, "larp\\.exe[\\s|`*]{1,20}\\d+(?:\\.\\d+)?\\s*(?:KB|MB|GB)[\\s|`*]{1,20}(?<sha>[0-9A-Fa-f]{64})", RegexOptions.IgnoreCase);
		if (!match3.Success)
		{
			match3 = Regex.Match(notes, "larp\\.exe\\s+SHA-256:\\s*(?<sha>[0-9A-Fa-f]{64})", RegexOptions.IgnoreCase);
		}
		if (match3.Success)
		{
			release.ExeSha256 = match3.Groups["sha"].Value.ToUpperInvariant();
		}
	}

	public static string StripHtml(string html)
	{
		if (string.IsNullOrEmpty(html))
		{
			return string.Empty;
		}
		return Regex.Replace(Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(Regex.Replace(html, "<script[\\s\\S]*?</script>", " ", RegexOptions.IgnoreCase), "<style[\\s\\S]*?</style>", " ", RegexOptions.IgnoreCase), "<[^>]+>", " ")), "[ \\t]+", " "), "(\\r?\\n\\s*){2,}", "\n").Trim();
	}
}
