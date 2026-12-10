using System.Collections.Generic;

namespace DoujieHub.Core;

public sealed class ApplyResult
{
	public bool Ok { get; set; }

	public string Message { get; set; } = string.Empty;

	public Channel Channel { get; set; }

	public string Version { get; set; } = string.Empty;

	public string Tag { get; set; } = string.Empty;

	public int FilesCopied { get; set; }

	public bool IsFullInstall { get; set; }

	public bool ExeVerified { get; set; }

	public string BackupDir { get; set; } = string.Empty;

	public List<string> Notes { get; } = new List<string>();
}
