using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DoujieHub.Core;

public sealed class IniFile
{
	private readonly List<string> _sections = new List<string>();

	private readonly Dictionary<string, Dictionary<string, string>> _data = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

	public IEnumerable<string> Sections => _sections;

	public IniFile()
	{
		_data[string.Empty] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	}

	public static IniFile Load(string path)
	{
		IniFile iniFile = new IniFile();
		string text = string.Empty;
		string[] array = Fs.ReadAllLinesOrEmpty(path);
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			if (text2.Length == 0 || text2[0] == ';' || text2[0] == '#')
			{
				continue;
			}
			if (text2[0] == '[' && text2.EndsWith("]", StringComparison.Ordinal))
			{
				text = text2.Substring(1, text2.Length - 2).Trim();
				if (!iniFile._data.ContainsKey(text))
				{
					iniFile._data[text] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
					iniFile._sections.Add(text);
				}
				continue;
			}
			int num = text2.IndexOf('=');
			if (num > 0)
			{
				string key = text2.Substring(0, num).Trim();
				string value = text2.Substring(num + 1).Trim();
				if (!iniFile._data.TryGetValue(text, out var value2))
				{
					value2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
					iniFile._data[text] = value2;
					iniFile._sections.Add(text);
				}
				value2[key] = value;
			}
		}
		return iniFile;
	}

	public string Get(string section, string key, string fallback = null)
	{
		if (_data.TryGetValue(section ?? string.Empty, out var value) && value.TryGetValue(key, out var value2))
		{
			return value2;
		}
		return fallback;
	}

	public bool GetBool(string section, string key, bool fallback)
	{
		string text = Get(section, key);
		if (text == null)
		{
			return fallback;
		}
		if (text.Equals("1", StringComparison.OrdinalIgnoreCase) || text.Equals("true", StringComparison.OrdinalIgnoreCase) || text.Equals("on", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (text.Equals("0", StringComparison.OrdinalIgnoreCase) || text.Equals("false", StringComparison.OrdinalIgnoreCase) || text.Equals("off", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		return fallback;
	}

	public int GetInt(string section, string key, int fallback)
	{
		string text = Get(section, key);
		if (text == null || !int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return fallback;
		}
		return result;
	}

	public void Set(string section, string key, string value)
	{
		section = section ?? string.Empty;
		if (!_data.TryGetValue(section, out var value2))
		{
			value2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			_data[section] = value2;
			if (section.Length > 0)
			{
				_sections.Add(section);
			}
		}
		value2[key] = value ?? string.Empty;
	}

	public void SetBool(string section, string key, bool value)
	{
		Set(section, key, value ? "1" : "0");
	}

	public IEnumerable<KeyValuePair<string, string>> Entries(string section)
	{
		if (!_data.TryGetValue(section ?? string.Empty, out var value))
		{
			return new KeyValuePair<string, string>[0];
		}
		return value;
	}

	public void Remove(string section, string key)
	{
		if (_data.TryGetValue(section ?? string.Empty, out var value))
		{
			value.Remove(key);
		}
	}

	public string Serialize()
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (KeyValuePair<string, string> item in Entries(string.Empty))
		{
			stringBuilder.Append(item.Key).Append(" = ").Append(item.Value)
				.Append('\n');
		}
		foreach (string section in _sections)
		{
			if (stringBuilder.Length > 0)
			{
				stringBuilder.Append('\n');
			}
			stringBuilder.Append('[').Append(section).Append("]\n");
			foreach (KeyValuePair<string, string> item2 in Entries(section))
			{
				stringBuilder.Append(item2.Key).Append(" = ").Append(item2.Value)
					.Append('\n');
			}
		}
		return stringBuilder.ToString();
	}

	public void Save(string path)
	{
		Fs.WriteAllTextAtomic(path, Serialize());
	}
}
