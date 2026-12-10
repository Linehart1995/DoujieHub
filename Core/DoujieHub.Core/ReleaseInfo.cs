using System;
using System.Collections.Generic;
using System.Linq;

namespace DoujieHub.Core;

public sealed class ReleaseInfo
{
	public string Tag { get; set; } = string.Empty;

	public string Name { get; set; } = string.Empty;

	public string HtmlUrl { get; set; } = string.Empty;

	public string PublishedAt { get; set; } = string.Empty;

	public string Notes { get; set; } = string.Empty;

	public bool Prerelease { get; set; }

	public Channel Channel { get; set; }

	public string Version { get; set; } = string.Empty;

	public int Hotfix { get; set; }

	public string CacheImpact { get; set; } = string.Empty;

	public string ExeSha256 { get; set; } = string.Empty;

	public List<ReleaseAsset> Assets { get; } = new List<ReleaseAsset>();

	public string CacheText => (CacheImpact ?? string.Empty).ToUpperInvariant() switch
	{
		"NONE" => "缓存不受影响", 
		"PARTIAL" => "部分着色器需重新编译", 
		"FULL" => "首次启动需完整重新编译着色器", 
		_ => "未知（见发布说明）", 
	};

	public ReleaseAsset Find(Channel channel, string kind)
	{
		return Assets.FirstOrDefault((ReleaseAsset a) => a.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase) && (channel == Channel.Auto || a.Channel == channel));
	}

	public string Describe()
	{
		string text = Gpu.ChannelName(Channel) + " " + Version;
		if (Hotfix > 0)
		{
			text = text + "（热修 " + Hotfix + "）";
		}
		return text;
	}
}
