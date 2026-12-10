using System;

namespace DoujieHub.Core;

public static class Gpu
{
	public const uint NvidiaId = 4318u;

	public const uint AmdId = 4098u;

	public const uint IntelId = 32902u;

	public static GpuVendor VendorOf(uint vendorId)
	{
		return vendorId switch
		{
			4318u => GpuVendor.Nvidia, 
			4098u => GpuVendor.Amd, 
			32902u => GpuVendor.Intel, 
			_ => GpuVendor.Unknown, 
		};
	}

	public static string VendorName(GpuVendor vendor)
	{
		return vendor switch
		{
			GpuVendor.Nvidia => "NVIDIA", 
			GpuVendor.Amd => "AMD Radeon", 
			GpuVendor.Intel => "Intel", 
			_ => "未知", 
		};
	}

	public static Channel RecommendedChannel(GpuVendor vendor)
	{
		if (vendor != GpuVendor.Amd)
		{
			return Channel.Nvidia;
		}
		return Channel.Amd;
	}

	public static Channel Resolve(Channel selected, GpuVendor detected)
	{
		if (selected != 0)
		{
			return selected;
		}
		return RecommendedChannel(detected);
	}

	public static string ChannelName(Channel channel)
	{
		return channel switch
		{
			Channel.Amd => "AMD 测试版", 
			Channel.Nvidia => "NVIDIA 稳定版", 
			_ => "自动（按显卡）", 
		};
	}

	public static string ChannelSlug(Channel channel)
	{
		return channel switch
		{
			Channel.Amd => "amd", 
			Channel.Nvidia => "nvidia", 
			_ => "auto", 
		};
	}

	public static Channel ChannelFromSlug(string slug)
	{
		if (slug == null)
		{
			return Channel.Auto;
		}
		if (slug.Equals("amd", StringComparison.OrdinalIgnoreCase))
		{
			return Channel.Amd;
		}
		if (slug.Equals("nvidia", StringComparison.OrdinalIgnoreCase) || slug.Equals("nv", StringComparison.OrdinalIgnoreCase))
		{
			return Channel.Nvidia;
		}
		return Channel.Auto;
	}

	public static bool ScopeMatches(GpuScope scope, Channel channel)
	{
		return scope switch
		{
			GpuScope.AmdOnly => channel == Channel.Amd, 
			GpuScope.NvidiaOnly => channel == Channel.Nvidia, 
			_ => true, 
		};
	}

	public static string ScopeBadge(GpuScope scope)
	{
		return scope switch
		{
			GpuScope.AmdOnly => "AMD 专用", 
			GpuScope.NvidiaOnly => "NVIDIA 专用", 
			_ => "通用", 
		};
	}
}
