using System;
using System.Collections.Generic;
using System.IO;

namespace DoujieHub.Core;

public sealed class ProfileManager
{
	public const string DefaultName = "默认";

	private readonly AppPaths _paths;

	/// <summary>存档槽位根目录。槽位是游戏数据的一部分，所以放在 gamedata\slots 下，profiles 只剩配置档。</summary>
	public string SaveRoot => Path.Combine(_paths.ExeDir, "gamedata", "slots");

	public string ConfigRoot => Path.Combine(_paths.ProfilesRoot, "config");

	private string[] ConfigFiles => new string[2] { _paths.ControlsIni, _paths.TitleSettingsIni };

	public ProfileManager(AppPaths paths)
	{
		_paths = paths;
	}

	public string SaveProfileDir(string name)
	{
		return Path.Combine(SaveRoot, Fs.SafeName(name));
	}

	public string ConfigProfileDir(string name)
	{
		return Path.Combine(ConfigRoot, Fs.SafeName(name));
	}

	public List<string> ListSaveProfiles()
	{
		return List(SaveRoot);
	}

	public List<string> ListConfigProfiles()
	{
		return List(ConfigRoot);
	}

	private static List<string> List(string root)
	{
		List<string> list = new List<string>();
		if (Directory.Exists(root))
		{
			string[] directories = Directory.GetDirectories(root);
			foreach (string path in directories)
			{
				list.Add(Path.GetFileName(path));
			}
		}
		if (list.Count == 0)
		{
			list.Add("默认");
		}
		list.Sort(StringComparer.CurrentCultureIgnoreCase);
		return list;
	}

	public void CreateSaveProfile(string name)
	{
		Fs.EnsureDir(Path.Combine(SaveProfileDir(name), "saves"));
		Fs.EnsureDir(Path.Combine(SaveProfileDir(name), "storage"));
	}

	public void BackupCurrentToSaveProfile(string name)
	{
		string text = SaveProfileDir(name);
		Fs.EnsureDir(text);
		CopyLiveSavesTo(text);
	}

	public void SwitchSaveProfile(string name, string currentName)
	{
		string path = SaveProfileDir(name);
		string text = SaveProfileDir(string.IsNullOrEmpty(currentName) ? "默认" : currentName);
		Fs.EnsureDir(Path.Combine(text, "saves"));
		Fs.EnsureDir(Path.Combine(text, "storage"));
		Fs.EnsureDir(Path.Combine(path, "saves"));
		Fs.EnsureDir(Path.Combine(path, "storage"));
		CopyLiveSavesTo(text);
		ClearDirectory(_paths.SavesDir);
		ClearDirectory(_paths.StorageDir);
		Fs.CopyDirectory(Path.Combine(path, "saves"), _paths.SavesDir);
		Fs.CopyDirectory(Path.Combine(path, "storage"), _paths.StorageDir);
	}

	private void CopyLiveSavesTo(string profileDir)
	{
		Fs.EnsureDir(profileDir);
		if (Directory.Exists(_paths.SavesDir))
		{
			string text = Path.Combine(profileDir, "saves");
			ClearDirectory(text);
			Fs.CopyDirectory(_paths.SavesDir, text);
		}
		if (Directory.Exists(_paths.StorageDir))
		{
			string text2 = Path.Combine(profileDir, "storage");
			ClearDirectory(text2);
			Fs.CopyDirectory(_paths.StorageDir, text2);
		}
	}

	public void RenameSaveProfile(string oldName, string newName)
	{
		string text = SaveProfileDir(oldName);
		string text2 = SaveProfileDir(newName);
		if (!Directory.Exists(text))
		{
			throw new IOException("配置档不存在：" + oldName);
		}
		if (Directory.Exists(text2))
		{
			throw new IOException("目标名称已存在：" + newName);
		}
		Directory.Move(text, text2);
	}

	public void DeleteSaveProfile(string name)
	{
		if (string.Equals(name, "默认", StringComparison.OrdinalIgnoreCase))
		{
			throw new IOException("默认配置档不能删除。");
		}
		Fs.TryDeleteDirectory(SaveProfileDir(name));
	}

	public string DescribeSaveProfile(string name)
	{
		string path = SaveProfileDir(name);
		long bytes = Fs.DirectorySize(path);
		int num = Fs.CountFiles(path);
		if (num != 0)
		{
			return num + " 个文件 / " + Fs.HumanBytes(bytes);
		}
		return "空";
	}

	public void CreateConfigProfile(string name)
	{
		Fs.EnsureDir(ConfigProfileDir(name));
	}

	public void BackupCurrentToConfigProfile(string name)
	{
		string text = ConfigProfileDir(name);
		Fs.EnsureDir(text);
		string[] configFiles = ConfigFiles;
		foreach (string text2 in configFiles)
		{
			string text3 = Path.Combine(text, Path.GetFileName(text2));
			if (File.Exists(text2))
			{
				File.Copy(text2, text3, overwrite: true);
			}
			else
			{
				Fs.TryDeleteFile(text3);
			}
		}
	}

	public void SwitchConfigProfile(string name, string currentName)
	{
		string text = ConfigProfileDir(name);
		string text2 = ConfigProfileDir(string.IsNullOrEmpty(currentName) ? "默认" : currentName);
		Fs.EnsureDir(text);
		Fs.EnsureDir(text2);
		string[] configFiles = ConfigFiles;
		foreach (string text3 in configFiles)
		{
			string text4 = Path.Combine(text2, Path.GetFileName(text3));
			if (File.Exists(text3))
			{
				File.Copy(text3, text4, overwrite: true);
			}
			else
			{
				Fs.TryDeleteFile(text4);
			}
		}
		configFiles = ConfigFiles;
		foreach (string text5 in configFiles)
		{
			string text6 = Path.Combine(text, Path.GetFileName(text5));
			if (File.Exists(text6))
			{
				Fs.EnsureParent(text5);
				File.Copy(text6, text5, overwrite: true);
			}
			else
			{
				Fs.TryDeleteFile(text5);
			}
		}
	}

	public void RenameConfigProfile(string oldName, string newName)
	{
		string text = ConfigProfileDir(oldName);
		string text2 = ConfigProfileDir(newName);
		if (!Directory.Exists(text))
		{
			throw new IOException("配置档不存在：" + oldName);
		}
		if (Directory.Exists(text2))
		{
			throw new IOException("目标名称已存在：" + newName);
		}
		Directory.Move(text, text2);
	}

	public void DeleteConfigProfile(string name)
	{
		if (string.Equals(name, "默认", StringComparison.OrdinalIgnoreCase))
		{
			throw new IOException("默认配置档不能删除。");
		}
		Fs.TryDeleteDirectory(ConfigProfileDir(name));
	}

	public string DescribeConfigProfile(string name)
	{
		string path = ConfigProfileDir(name);
		if (!Directory.Exists(path))
		{
			return "空";
		}
		List<string> list = new List<string>();
		string[] files = Directory.GetFiles(path);
		foreach (string path2 in files)
		{
			list.Add(Path.GetFileName(path2));
		}
		if (list.Count != 0)
		{
			return string.Join("、", list);
		}
		return "空";
	}

	private static void ClearDirectory(string dir)
	{
		if (!Directory.Exists(dir))
		{
			Fs.EnsureDir(dir);
			return;
		}
		string[] files = Directory.GetFiles(dir);
		for (int i = 0; i < files.Length; i++)
		{
			Fs.TryDeleteFile(files[i]);
		}
		files = Directory.GetDirectories(dir);
		for (int i = 0; i < files.Length; i++)
		{
			Fs.TryDeleteDirectory(files[i]);
		}
	}
}
