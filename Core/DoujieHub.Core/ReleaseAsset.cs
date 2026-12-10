namespace DoujieHub.Core;

public sealed class ReleaseAsset
{
	public string Name { get; set; } = string.Empty;

	public string Url { get; set; } = string.Empty;

	public long Size { get; set; }

	public string Sha256 { get; set; } = string.Empty;

	public string Kind { get; set; } = string.Empty;

	public Channel Channel { get; set; }

	public string SizeText
	{
		get
		{
			if (Size <= 0)
			{
				return "未知大小";
			}
			return Fs.HumanBytes(Size);
		}
	}
}
