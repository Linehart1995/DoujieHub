namespace DoujieHub.Core;

public sealed class GameDirCheck
{
	public string GameDir { get; set; } = string.Empty;

	public bool Exists { get; set; }

	public bool HasTitleExe { get; set; }

	public bool HasGraphics { get; set; }

	public bool GraphicsVerified { get; set; }

	public long GraphicsSize { get; set; }

	public bool Ok { get; set; }

	public string Message { get; set; } = string.Empty;
}
