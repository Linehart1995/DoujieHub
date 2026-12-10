namespace DoujieHub.Core;

public sealed class DownloadResult
{
	public bool Ok { get; set; }

	public string FilePath { get; set; } = string.Empty;

	public string Sha256 { get; set; } = string.Empty;

	public string Message { get; set; } = string.Empty;

	public bool Cancelled { get; set; }
}
