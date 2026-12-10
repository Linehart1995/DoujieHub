namespace DoujieHub.Core;

public sealed class InstalledBuild
{
	public Channel Channel { get; set; }

	public string Version { get; set; } = string.Empty;

	public string Tag { get; set; } = string.Empty;

	public string Source { get; set; } = string.Empty;

	public string Sha256 { get; set; } = string.Empty;

	public string InstalledAt { get; set; } = string.Empty;

	public bool Known
	{
		get
		{
			if (Channel != 0)
			{
				return !string.IsNullOrEmpty(Version);
			}
			return false;
		}
	}

	public static InstalledBuild Read(string markerPath)
	{
		InstalledBuild installedBuild = new InstalledBuild();
		IniFile iniFile = IniFile.Load(markerPath);
		installedBuild.Channel = Gpu.ChannelFromSlug(iniFile.Get("build", "channel", "auto"));
		installedBuild.Version = iniFile.Get("build", "version", string.Empty);
		installedBuild.Tag = iniFile.Get("build", "tag", string.Empty);
		installedBuild.Source = iniFile.Get("build", "source", string.Empty);
		installedBuild.Sha256 = iniFile.Get("build", "sha256", string.Empty);
		installedBuild.InstalledAt = iniFile.Get("build", "installed_at", string.Empty);
		return installedBuild;
	}

	public void Write(string markerPath)
	{
		IniFile iniFile = new IniFile();
		iniFile.Set("build", "channel", Gpu.ChannelSlug(Channel));
		iniFile.Set("build", "version", Version ?? string.Empty);
		iniFile.Set("build", "tag", Tag ?? string.Empty);
		iniFile.Set("build", "source", Source ?? string.Empty);
		iniFile.Set("build", "sha256", Sha256 ?? string.Empty);
		iniFile.Set("build", "installed_at", InstalledAt ?? string.Empty);
		iniFile.Save(markerPath);
	}

	public string Describe()
	{
		if (!Known)
		{
			return "未知（未记录渠道/版本）";
		}
		return Gpu.ChannelName(Channel) + " " + Version + (string.IsNullOrEmpty(Tag) ? string.Empty : ("（" + Tag + "）"));
	}
}
