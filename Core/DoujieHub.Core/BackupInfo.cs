namespace DoujieHub.Core;

public sealed class BackupInfo
{
	public string Directory { get; set; } = string.Empty;

	public string Created { get; set; } = string.Empty;

	public Channel Channel { get; set; }

	public string Version { get; set; } = string.Empty;

	public string Tag { get; set; } = string.Empty;

	public bool HasExe { get; set; }

	public string Describe()
	{
		string text = Created;
		if (Channel != 0 || !string.IsNullOrEmpty(Version))
		{
			text = text + " · " + Gpu.ChannelName(Channel) + " " + Version;
		}
		return text;
	}
}
