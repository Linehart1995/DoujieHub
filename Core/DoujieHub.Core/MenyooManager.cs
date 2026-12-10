using System;
using System.IO;

namespace DoujieHub.Core;

/// <summary>
/// Menyoo 在本启动器里是模组库里的一个模组（mods\MenyooDX12.dll + mods\menyooStuff），
/// 各内核的 mods 目录联接到同一个库，所以不需要再往内核 bin 目录挂 dxgi.dll 代理。
/// 这里只负责报告状态；启用 / 停用 / 备份 / 移除都由启动器的模组管理负责。
/// </summary>
public sealed class MenyooManager
{
	public const string DisabledSuffix = ".disabled";

	private readonly AppPaths _paths;

	public string TargetDll => _paths.MenyooPayload;

	public string TargetStuff => _paths.MenyooStuff;

	public string TargetConfig => Path.Combine(TargetStuff, "menyooConfig.ini");

	public string SourceConfig => TargetConfig;

	public string DisabledDll => TargetDll + DisabledSuffix;

	public string DisabledStuff => TargetStuff + DisabledSuffix;

	public bool PayloadPresent => File.Exists(TargetDll) && Directory.Exists(TargetStuff);

	public bool Disabled => File.Exists(DisabledDll) && Directory.Exists(DisabledStuff);

	/// <summary>模组库里装好了（启用状态）。</summary>
	public bool Installed => PayloadPresent;

	/// <summary>兼容旧调用点：模组库里的模组不需要再挂到内核 bin 目录。</summary>
	public bool Mounted => Installed;

	public bool TargetIsOurs => true;

	public string Status
	{
		get
		{
			if (PayloadPresent)
			{
				return "已安装到模组库（菜单键 F7）";
			}
			if (Disabled)
			{
				return "已停用（mods\\MenyooDX12.dll.disabled）";
			}
			return "模组库里没有 Menyoo 载荷（缺少 " + TargetDll + "）。点「下载并更新」可以直接装上。";
		}
	}

	public MenyooManager(AppPaths paths)
	{
		_paths = paths;
	}
}
