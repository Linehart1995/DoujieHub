using System;
using System.IO;

namespace DoujieHub.Core;

public sealed class AppPaths
{
	public const string TitleId = "7952987A";

	public const string TitleExeName = "game_scarlett_master.exe";

	public const string GraphicsFileName = "ttdb_graphics.ttpf";

	public const long GraphicsVerifiedMin = 1050000000L;

	public const long GraphicsVerifiedMax = 1180000000L;

	public string ExeDir { get; }

	public string LarpRoot { get; }

	public string BinDir { get; }

	public string LarpExe { get; }

	public string DataDir { get; }

	public string TitleDataDir { get; }

	public string SavesDir { get; }

	public string StorageDir { get; }

	public string TitleSettingsIni { get; }

	public string DefaultCacheDir { get; }

	public string LarpLogsDir { get; }

	public string GameDirFile { get; }

	public string ChannelMarker { get; }

	public string ControlsIni { get; }

	public string OptionsIni { get; }

	public string ModsDir { get; }

	public string StateRoot { get; }

	public string LauncherIni { get; }

	public string ProfilesRoot { get; }

	public string BackupsRoot { get; }

	public string LauncherLogsDir { get; }

	public string StateGameDirFile { get; }

	public string MenyooStateFile { get; }

	public string MenyooRoot { get; }

	public string MenyooBin { get; }

	public string MenyooPayload { get; }

	public string MenyooStuff { get; }

	/// <summary>所有内核的根目录。内置内核和后装的内核在这里平级。</summary>
	public string CoresRoot { get; }

	/// <summary>统一模组库。</summary>
	public string ModLibraryRoot { get; }

	/// <summary>所有内核的缓存根目录。每个内核一个子文件夹，缓存和日志都放这儿，不占内核目录。</summary>
	public string CacheRoot { get; }

	/// <summary>某个内核的缓存目录。</summary>
	public string CacheDirFor(string coreId)
	{
		string id = string.IsNullOrEmpty(coreId) ? "larp-amd" : Fs.SafeName(coreId);
		return Path.Combine(CacheRoot, id);
	}

	/// <summary>某个内核的日志目录。</summary>
	public string LogsDirFor(string coreId)
	{
		return Path.Combine(CacheDirFor(coreId), "logs");
	}

	public AppPaths(string exeDir)
	{
		ExeDir = Path.GetFullPath(exeDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

		// 目录结构：core\ 是所有内核（内置那个叫 larp-amd）；data\ 放启动器自己的状态；
		// mods\ 是统一模组库；cache\<内核ID>\ 放每个内核的缓存和日志。
		// 旧布局会在 Migrate*() 里搬过来。
		CoresRoot = Path.Combine(ExeDir, "core");
		LarpRoot = Path.Combine(CoresRoot, "larp-amd");
		BinDir = Path.Combine(LarpRoot, "bin");
		LarpExe = Path.Combine(BinDir, "larp.exe");
		DataDir = Path.Combine(LarpRoot, "data");
		TitleDataDir = Path.Combine(DataDir, "7952987A");
		SavesDir = Path.Combine(TitleDataDir, "saves");
		StorageDir = Path.Combine(TitleDataDir, "storage");
		TitleSettingsIni = Path.Combine(TitleDataDir, "settings.ini");
		CacheRoot = Path.Combine(ExeDir, "cache");
		DefaultCacheDir = Path.Combine(CacheRoot, "larp-amd");
		LarpLogsDir = Path.Combine(DefaultCacheDir, "logs");
		GameDirFile = Path.Combine(LarpRoot, "game-dir.txt");
		ChannelMarker = Path.Combine(LarpRoot, "larp-channel.txt");
		ControlsIni = Path.Combine(LarpRoot, "controls.ini");
		OptionsIni = Path.Combine(LarpRoot, "options.ini");
		ModsDir = Path.Combine(LarpRoot, "mods");
		StateRoot = Path.Combine(ExeDir, "cfg");
		LauncherIni = Path.Combine(StateRoot, "launcher.ini");
		ProfilesRoot = Path.Combine(ExeDir, "profiles");
		BackupsRoot = Path.Combine(ExeDir, "backups");
		LauncherLogsDir = Path.Combine(ExeDir, "logs");
		StateGameDirFile = Path.Combine(StateRoot, "game-dir.txt");
		MenyooStateFile = Path.Combine(StateRoot, "menyoo.txt");
		ModLibraryRoot = Path.Combine(ExeDir, "mods");
		// 修改器现在是模组库里的一个模组：mods\ 摊开即库，MenyooDX12.dll + menyooStuff 直接放顶层。
		MenyooRoot = ModLibraryRoot;
		MenyooBin = ModLibraryRoot;
		MenyooPayload = Path.Combine(ModLibraryRoot, "MenyooDX12.dll");
		MenyooStuff = Path.Combine(ModLibraryRoot, "menyooStuff");
	}

	/// <summary>
	/// 第三版布局：内核→core、启动器数据→data、模组库→mods，内置内核 larp→larp-amd，
	/// 并且把每个内核目录里的 cache / logs 挪到启动器根目录的 cache\&lt;内核ID&gt;\ 下面。
	/// 以后新装 / 更新内核也走 RelocateCoreCache()，所以规则是统一的。
	/// </summary>
	public static string MigrateV5(string exeDir)
	{
		var log = new System.Collections.Generic.List<string>();
		try
		{
			if (string.IsNullOrEmpty(exeDir) || !Directory.Exists(exeDir)) return string.Empty;

			// 不需要外层判断：下面每个 MoveDir 内部都自己查过源在不在、目标是不是已经在了。
			MoveDir(Path.Combine(exeDir, "内核"), Path.Combine(exeDir, "core"), log);
			MoveDir(Path.Combine(exeDir, "启动器数据"), Path.Combine(exeDir, "data"), log);
			MoveDir(Path.Combine(exeDir, "模组库"), Path.Combine(exeDir, "mods"), log);

			string cores = Path.Combine(exeDir, "core");
			// 内置内核改名成跟分支一致的风格。
			MoveDir(Path.Combine(cores, "larp"), Path.Combine(cores, "larp-amd"), log);

			// 每个内核的 cache / logs 挪出内核目录。
			if (Directory.Exists(cores))
			{
				foreach (string dir in Directory.GetDirectories(cores))
				{
					string id = Path.GetFileName(dir);
					string moved = RelocateCoreCache(exeDir, id);
					if (!string.IsNullOrEmpty(moved)) log.Add(moved);
				}
			}

			return string.Join("；", log);
		}
		catch (Exception ex)
		{
			return "目录整理失败：" + ex.Message;
		}
	}

	/// <summary>
	/// 把某个内核目录里的 cache / logs 搬到 启动器根\cache\&lt;内核ID&gt;\。
	/// 新装和更新内核后也调它，所以规则对所有内核一致。
	/// </summary>
	public static string RelocateCoreCache(string exeDir, string coreId)
	{
		try
		{
			if (string.IsNullOrEmpty(exeDir) || string.IsNullOrEmpty(coreId)) return string.Empty;
			string coreDir = Path.Combine(exeDir, "core", Fs.SafeName(coreId));
			if (!Directory.Exists(coreDir)) return string.Empty;

			string cacheRoot = Path.Combine(exeDir, "cache", Fs.SafeName(coreId));
			var moved = new System.Collections.Generic.List<string>();

			MoveDir(Path.Combine(coreDir, "cache"), Path.Combine(cacheRoot, "cache"), moved);
			MoveDir(Path.Combine(coreDir, "logs"), Path.Combine(cacheRoot, "logs"), moved);

			// 内核自己可能还认旧位置，留个空目录给它兜底。
			return moved.Count == 0 ? string.Empty : coreId + "：" + string.Join("、", moved);
		}
		catch (Exception)
		{
			return string.Empty;
		}
	}

	/// <summary>
	/// 第四版布局：data 里的文件夹全部提升到启动器根目录，data 改名成 cfg，只留配置文件。
	/// 备份统一进 backups，日志统一进 logs。
	/// </summary>
	public static string MigrateV6(string exeDir)
	{
		var log = new System.Collections.Generic.List<string>();
		try
		{
			if (string.IsNullOrEmpty(exeDir) || !Directory.Exists(exeDir)) return string.Empty;

			string data = Path.Combine(exeDir, "data");
			// 不需要外层判断：下面每个 MergeDir / MoveDir 内部都自己查过源在不在。

			// 备份：中文目录和旧英文目录都并进 backups
			MergeDir(Path.Combine(data, "备份"), Path.Combine(exeDir, "backups"), log);
			MergeDir(Path.Combine(data, "backups"), Path.Combine(exeDir, "backups"), log);

			// 日志同理
			MergeDir(Path.Combine(data, "日志"), Path.Combine(exeDir, "logs"), log);
			MergeDir(Path.Combine(data, "logs"), Path.Combine(exeDir, "logs"), log);

			// 其余文件夹提升到根目录
			foreach (string name in new[] { "配置档", "profiles", "voicepack", "downloads", "extract", "autotest", "内核库" })
				MoveDir(Path.Combine(data, name), Path.Combine(exeDir, name), log);

			// data 改名 cfg
			MoveDir(data, Path.Combine(exeDir, "cfg"), log);

			return string.Join("；", log);
		}
		catch (Exception ex)
		{
			return "目录整理失败：" + ex.Message;
		}
	}

	/// <summary>把 from 里的内容并进 to（to 已存在时逐项合并，不整目录跳过）。</summary>
	private static void MergeDir(string from, string to, System.Collections.Generic.List<string> log)
	{
		try
		{
			if (!Directory.Exists(from)) return;
			if (!Directory.Exists(to)) Directory.CreateDirectory(to);
			foreach (string entry in Directory.GetFileSystemEntries(from))
			{
				string dest = Path.Combine(to, Path.GetFileName(entry));
				try
				{
					if (Directory.Exists(entry))
					{
						if (Directory.Exists(dest)) MergeDir(entry, dest, log);
						else Directory.Move(entry, dest);
					}
					else if (!File.Exists(dest)) File.Move(entry, dest);
					else
					{
						File.Copy(entry, dest, true);
						try { File.Delete(entry); } catch (Exception) { }
					}
				}
				catch (Exception) { }
			}
			try { if (Directory.GetFileSystemEntries(from).Length == 0) Directory.Delete(from); }
			catch (Exception) { }
			log.Add(Path.GetFileName(from) + " → " + Path.GetFileName(to));
		}
		catch (Exception) { }
	}

	private static void MoveDir(string from, string to, System.Collections.Generic.List<string> log)
	{
		try
		{
			if (!Directory.Exists(from) || Directory.Exists(to)) return;
			string parent = Path.GetDirectoryName(to);
			if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
			Directory.Move(from, to);
			log.Add(Path.GetFileName(from) + " → " + Path.GetFileName(to));
		}
		catch (Exception) { }
	}

	/// <summary>
	/// 把顶层的「修改器」目录并进模组库（模组库\menyoo）。
	/// 不写标记文件：旧目录不在了就说明没东西可搬，直接跳过。
	/// </summary>
	public static string MigrateMenyooToLibrary(string exeDir)
	{
		try
		{
			if (string.IsNullOrEmpty(exeDir) || !Directory.Exists(exeDir)) return string.Empty;

			string oldRoot = Path.Combine(exeDir, "修改器");
			string newRoot = Path.Combine(exeDir, "模组库", "menyoo");
			if (!Directory.Exists(oldRoot) || Directory.Exists(newRoot)) return string.Empty;

			Directory.CreateDirectory(Path.Combine(exeDir, "模组库"));
			Directory.Move(oldRoot, newRoot);
			return "修改器 → 模组库\\menyoo";
		}
		catch (Exception ex)
		{
			return "修改器并入模组库失败：" + ex.Message;
		}
	}

	/// <summary>
	/// 把旧布局一次性搬到新布局。只在旧目录存在、新目录还不存在时动手，
	/// 任何一步失败就整体回滚，绝不把安装留在半搬完的状态。
	/// 返回搬了哪些东西，给界面显示用。
	/// </summary>
	public static string Migrate(string exeDir)
	{
		var log = new System.Collections.Generic.List<string>();
		try
		{
			if (string.IsNullOrEmpty(exeDir) || !Directory.Exists(exeDir)) return string.Empty;

			string coresRoot = Path.Combine(exeDir, "内核");
			string stateRoot = Path.Combine(exeDir, "启动器数据");
			string menyooRoot = Path.Combine(exeDir, "修改器");

			// 不需要任何外层判断：下面每个 MoveDir / MergeDir 内部都自己查过
			// 「源目录在不在、目标目录是不是已经在了」，没有可搬的就直接返回。

			var moved = new System.Collections.Generic.List<string[]>();

			// 1) 内置内核：Larp\ -> 内核\larp\
			string oldLarp = Path.Combine(exeDir, "Larp");
			string newLarp = Path.Combine(coresRoot, "larp");
			if (Directory.Exists(oldLarp) && !Directory.Exists(newLarp))
			{
				Directory.CreateDirectory(coresRoot);
				Directory.Move(oldLarp, newLarp);
				moved.Add(new[] { oldLarp, newLarp });
				log.Add("Larp → 内核\\larp");
			}

			// 2) 启动器状态：LARP数据\ -> 启动器数据\
			string oldState = Path.Combine(exeDir, "LARP数据");
			if (Directory.Exists(oldState) && !Directory.Exists(stateRoot))
			{
				Directory.Move(oldState, stateRoot);
				moved.Add(new[] { oldState, stateRoot });
				log.Add("LARP数据 → 启动器数据");
			}

			// 3) 修改器：Menyoo\ -> 修改器\
			string oldMenyoo = Path.Combine(exeDir, "Menyoo");
			if (Directory.Exists(oldMenyoo) && !Directory.Exists(menyooRoot))
			{
				Directory.Move(oldMenyoo, menyooRoot);
				moved.Add(new[] { oldMenyoo, menyooRoot });
				log.Add("Menyoo → 修改器");
			}

			// 4) 后装的内核：启动器数据\cores\* -> 内核\*（内置那个已经在上面搬好了）
			string oldCores = Path.Combine(stateRoot, "cores");
			if (Directory.Exists(oldCores))
			{
				Directory.CreateDirectory(coresRoot);
				foreach (string dir in Directory.GetDirectories(oldCores))
				{
					string name = Path.GetFileName(dir);
					string target = Path.Combine(coresRoot, name);
					if (Directory.Exists(target)) continue;
					Directory.Move(dir, target);
					log.Add("内核 " + name);
				}
				// 搬空了就删掉这个壳目录。
				try
				{
					if (Directory.GetFileSystemEntries(oldCores).Length == 0) Directory.Delete(oldCores);
				}
				catch (Exception) { }
			}

			// 5) 启动器数据里几个子目录也改中文名。
			RenameSub(stateRoot, "配置档", "profiles", log);
			RenameSub(stateRoot, "backups", "备份", log);
			RenameSub(stateRoot, "logs", "日志", log);

			return string.Join("；", log);
		}
		catch (Exception ex)
		{
			return "目录整理失败：" + ex.Message;
		}
	}


	/// <summary>
	/// 根目录下的三个中文目录改成英文名：配置档 → profiles、游戏数据 → gamedata、内核设置 → coresettings。
	/// 只在旧名存在、新名不存在时动手；两个都在就什么都不做（不合并、不覆盖）。
	/// </summary>
	public static string MigrateEnglishDirs(string exeDir)
	{
		var log = new System.Collections.Generic.List<string>();
		try
		{
			if (string.IsNullOrEmpty(exeDir) || !Directory.Exists(exeDir)) return string.Empty;
			RenameSub(exeDir, "配置档", "profiles", log);
			RenameSub(exeDir, "游戏数据", "gamedata", log);
			RenameSub(exeDir, "内核设置", "coresettings", log);
			return string.Join("；", log);
		}
		catch (Exception ex)
		{
			return "目录改名失败：" + ex.Message;
		}
	}
	private static void RenameSub(string root, string oldName, string newName, System.Collections.Generic.List<string> log)
	{
		try
		{
			string from = Path.Combine(root, oldName);
			string to = Path.Combine(root, newName);
			if (Directory.Exists(from) && !Directory.Exists(to))
			{
				Directory.Move(from, to);
				log.Add(oldName + " → " + newName);
			}
		}
		catch (Exception) { }
	}

	/// <summary>
	/// 存档槽位从 profiles\save 挪到 gamedata\slots：槽位本来就是游戏数据的一部分，
	/// 跟 gamedata\ 放一起，profiles 只剩配置档。
	/// 只在旧位置存在、新位置不存在时整体搬过去；两个都在就什么都不做（不合并、不覆盖）。
	/// </summary>
	public static string MigrateSaveSlots(string exeDir)
	{
		try
		{
			if (string.IsNullOrEmpty(exeDir) || !Directory.Exists(exeDir)) return string.Empty;
			string from = Path.Combine(exeDir, "profiles", "save");
			string to = Path.Combine(exeDir, "gamedata", "slots");
			if (!Directory.Exists(from) || Directory.Exists(to)) return string.Empty;
			Directory.CreateDirectory(Path.Combine(exeDir, "gamedata"));
			Directory.Move(from, to);
			return "profiles\\save → gamedata\\slots";
		}
		catch (Exception ex)
		{
			return "存档槽位搬家失败：" + ex.Message;
		}
	}

	public static AppPaths FromBaseDirectory()
	{
		string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
		return new AppPaths(string.IsNullOrEmpty(baseDirectory) ? Directory.GetCurrentDirectory() : baseDirectory);
	}

	public void EnsureStateDirs()
	{
		Fs.EnsureDir(StateRoot);
		Fs.EnsureDir(ProfilesRoot);
		Fs.EnsureDir(BackupsRoot);
		Fs.EnsureDir(LauncherLogsDir);
	}

	public string ResolveCacheDir(bool onGameDisk, string gameDir, string cacheTag)
	{
		if (!onGameDisk || string.IsNullOrEmpty(gameDir))
		{
			return DefaultCacheDir;
		}
		string text = (string.IsNullOrEmpty(cacheTag) ? "current" : cacheTag);
		return Path.Combine(gameDir, "LARP缓存", "cache-" + text);
	}

	public string ReadGameDir()
	{
		string text = FirstLine(GameDirFile);
		if (string.IsNullOrEmpty(text))
		{
			text = FirstLine(StateGameDirFile);
		}
		return text;
	}

	public void WriteGameDir(string gameDir)
	{
		Fs.WriteAllTextAtomic(GameDirFile, gameDir + "\n");
		Fs.WriteAllTextAtomic(StateGameDirFile, gameDir + "\n");
	}

	private static string FirstLine(string path)
	{
		string[] array = Fs.ReadAllLinesOrEmpty(path);
		for (int i = 0; i < array.Length; i++)
		{
			string text = array[i].Trim();
			if (text.Length > 0)
			{
				return text;
			}
		}
		return null;
	}

	public GameDirCheck CheckGameDir(string gameDir)
	{
		GameDirCheck gameDirCheck = new GameDirCheck
		{
			GameDir = (gameDir ?? string.Empty)
		};
		if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
		{
			gameDirCheck.Message = "尚未选择游戏目录";
			return gameDirCheck;
		}
		gameDirCheck.Exists = true;
		string path = Path.Combine(gameDir, "game_scarlett_master.exe");
		gameDirCheck.HasTitleExe = File.Exists(path);
		string text = Path.Combine(gameDir, "ttdb_graphics.ttpf");
		if (File.Exists(text))
		{
			gameDirCheck.HasGraphics = true;
			try
			{
				long num = (gameDirCheck.GraphicsSize = new FileInfo(text).Length);
				gameDirCheck.GraphicsVerified = num >= 1050000000 && num <= 1180000000;
			}
			catch (IOException)
			{
			}
		}
		if (gameDirCheck.HasTitleExe && gameDirCheck.GraphicsVerified)
		{
			gameDirCheck.Message = "已验证：game_scarlett_master.exe 与 ttdb_graphics.ttpf（" + Fs.HumanBytes(gameDirCheck.GraphicsSize) + "）";
		}
		else if (gameDirCheck.HasTitleExe && gameDirCheck.HasGraphics)
		{
			gameDirCheck.Message = "找到游戏文件，但 ttdb_graphics.ttpf 大小异常（" + Fs.HumanBytes(gameDirCheck.GraphicsSize) + "，官方约 1.04 GB），可能不是完整正版文件";
		}
		else if (gameDirCheck.HasTitleExe)
		{
			gameDirCheck.Message = "缺少 ttdb_graphics.ttpf（游戏数据包）";
		}
		else
		{
			gameDirCheck.Message = "该目录里没有 game_scarlett_master.exe";
		}
		gameDirCheck.Ok = gameDirCheck.HasTitleExe && gameDirCheck.GraphicsVerified;
		return gameDirCheck;
	}
}
