using System;
using System.Collections.Generic;

namespace DoujieHub.Core;

public sealed class LauncherSettings
{
	private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public string GameDir { get; set; } = string.Empty;

	public bool CacheOnGameDisk { get; set; }

	public bool TempToCache { get; set; } = true;

	public Channel Channel { get; set; }

	public bool MenyooEnabled { get; set; }

	public string SaveProfile { get; set; } = "默认";

	public string ConfigProfile { get; set; } = "默认";

	public bool ShowAdvanced { get; set; }

	public string Get(string key)
	{
		if (_values.TryGetValue(key, out var value))
		{
			return value;
		}
		OptionDef optionDef = Catalog.Find(key);
		if (optionDef == null)
		{
			return string.Empty;
		}
		return optionDef.Default;
	}

	public void Set(string key, string value)
	{
		_values[key] = value ?? string.Empty;
	}

	public bool IsExplicit(string key)
	{
		return _values.ContainsKey(key);
	}

	public void Clear(string key)
	{
		_values.Remove(key);
	}

	public void ApplyPreset(string presetKey)
	{
		if (!Catalog.Presets.TryGetValue(presetKey, out var value))
		{
			return;
		}
		foreach (OptionDef item in Catalog.ForPage("engine"))
		{
			_values.Remove(item.Key);
		}
		foreach (KeyValuePair<string, string> item2 in value)
		{
			_values[item2.Key] = item2.Value;
		}
	}

	public void Load(string path)
	{
		IniFile iniFile = IniFile.Load(path);
		GameDir = iniFile.Get("paths", "game_dir", string.Empty);
		CacheOnGameDisk = iniFile.GetBool("paths", "cache_on_game_disk", fallback: false);
		TempToCache = iniFile.GetBool("paths", "temp_to_cache", fallback: true);
		Channel = Gpu.ChannelFromSlug(iniFile.Get("channel", "selected", "auto"));
		MenyooEnabled = iniFile.GetBool("trainer", "menyoo", fallback: false);
		SaveProfile = iniFile.Get("profiles", "save", "默认");
		ConfigProfile = iniFile.Get("profiles", "config", "默认");
		ShowAdvanced = iniFile.GetBool("ui", "show_advanced", fallback: false);
		foreach (OptionDef item in Catalog.All)
		{
			string text = iniFile.Get("options", item.Key);
			if (text != null)
			{
				_values[item.Key] = text;
			}
		}
	}

	public void Save(string path)
	{
		IniFile iniFile = new IniFile();
		iniFile.Set("paths", "game_dir", GameDir ?? string.Empty);
		iniFile.SetBool("paths", "cache_on_game_disk", CacheOnGameDisk);
		iniFile.SetBool("paths", "temp_to_cache", TempToCache);
		iniFile.Set("channel", "selected", Gpu.ChannelSlug(Channel));
		iniFile.SetBool("trainer", "menyoo", MenyooEnabled);
		iniFile.Set("profiles", "save", SaveProfile ?? "默认");
		iniFile.Set("profiles", "config", ConfigProfile ?? "默认");
		iniFile.SetBool("ui", "show_advanced", ShowAdvanced);
		foreach (OptionDef item in Catalog.All)
		{
			if (_values.TryGetValue(item.Key, out var value) && value != null)
			{
				iniFile.Set("options", item.Key, value);
			}
		}
		iniFile.Save(path);
	}
}
