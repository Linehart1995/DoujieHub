using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DoujieHub.Core;

public static class Planner
{
	public static LaunchPlan BuildPlay(AppPaths paths, LauncherSettings settings, Channel channel, string gameDir, bool warm)
	{
		LaunchPlan launchPlan = new LaunchPlan
		{
			FileName = paths.LarpExe,
			WorkingDir = paths.LarpRoot,
			LogFile = Path.Combine(paths.LarpLogsDir, warm ? "warm.log" : "play.log"),
			Title = (warm ? "预热着色器/管线缓存" : "启动游戏")
		};
		if (!File.Exists(paths.LarpExe))
		{
			launchPlan.Notes.Add("找不到 " + paths.LarpExe + "，请先导入或更新 LARP 运行时。");
		}
		string text = Path.Combine(gameDir ?? string.Empty, "game_scarlett_master.exe");
		if (string.IsNullOrEmpty(gameDir) || !File.Exists(text))
		{
			launchPlan.Notes.Add("游戏目录无效：需要 game_scarlett_master.exe。");
		}
		launchPlan.Args.Add("run");
		launchPlan.Args.Add(text);
		launchPlan.Args.Add("--execute");
		List<string> list = new List<string>();
		InstalledBuild installedBuild = InstalledBuild.Read(paths.ChannelMarker);
		string cacheTag = (installedBuild.Known ? (Gpu.ChannelSlug(installedBuild.Channel) + "-" + installedBuild.Version) : (Gpu.ChannelSlug(channel) + "-unknown"));
		string text2 = paths.ResolveCacheDir(settings.CacheOnGameDisk, gameDir, cacheTag);
		launchPlan.Env["LARP_GAME_DIR"] = gameDir ?? string.Empty;
		launchPlan.Env["LARP_CACHE_DIR"] = text2;
		launchPlan.Env["LARP_DATA_DIR"] = paths.DataDir;
		string text3 = Path.Combine(paths.BinDir, "dlss");
		if (Directory.Exists(text3))
		{
			launchPlan.Env["LARP_DLSS_PATH"] = text3;
		}
		string text4 = Path.Combine(paths.BinDir, "fsr");
		if (Directory.Exists(text4))
		{
			launchPlan.Env["LARP_FSR_PATH"] = text4;
		}
		string text5 = Path.Combine(paths.BinDir, "shader-replace");
		if (Directory.Exists(text5))
		{
			launchPlan.Env["LARP_SHADER_REPLACE"] = text5;
		}
		if (File.Exists(paths.ControlsIni))
		{
			launchPlan.Env["LARP_CONTROLS_INI"] = paths.ControlsIni;
		}
		if (settings.TempToCache)
		{
			string value = Path.Combine(text2, "temp");
			launchPlan.Env["TEMP"] = value;
			launchPlan.Env["TMP"] = value;
		}
		if (settings.MenyooEnabled)
		{
			launchPlan.Env["MENYOO_DX12"] = "1";
			launchPlan.Env["MENYOO_DX12_DIR"] = Path.Combine(paths.BinDir, "menyooStuff");
		}
		if (warm)
		{
			launchPlan.Env["LARP_PRELOAD"] = "1";
			launchPlan.Notes.Add("预热运行：会编译之前运行记录过的管线，写入缓存后自动退出（不进入游戏）。");
		}
		foreach (OptionDef item in Catalog.All)
		{
			string text6 = settings.Get(item.Key);
			if (string.IsNullOrEmpty(text6))
			{
				continue;
			}
			if (!Gpu.ScopeMatches(item.Scope, channel))
			{
				launchPlan.Notes.Add("已跳过「" + item.Label + "」：" + item.Badge + "，当前渠道为 " + Gpu.ChannelName(channel) + "。");
				continue;
			}
			if (item.Key == "custom_env")
			{
				string[] array = text6.Split(new char[1] { '\n' });
				for (int i = 0; i < array.Length; i++)
				{
					string text7 = array[i].Trim();
					if (text7.Length == 0 || text7[0] == '#')
					{
						continue;
					}
					int num = text7.IndexOf('=');
					if (num <= 0)
					{
						launchPlan.Notes.Add("自定义覆盖「" + text7 + "」格式应为 KEY=VALUE，已忽略。");
						continue;
					}
					string text8 = text7.Substring(0, num).Trim();
					string value2 = text7.Substring(num + 1).Trim();
					if (!text8.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase))
					{
						launchPlan.Notes.Add("自定义覆盖只接受 LARP_ 开头的变量，已忽略：" + text8);
					}
					else
					{
						launchPlan.Env[text8] = value2;
					}
				}
				continue;
			}
			if (item.Kind == OptionKind.Number)
			{
				if (!double.TryParse(text6, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
				{
					launchPlan.Notes.Add("「" + item.Label + "」的值不是数字，已忽略：" + text6);
					continue;
				}
				if ((item.Min.HasValue && result < item.Min.Value) || (item.Max.HasValue && result > item.Max.Value))
				{
					launchPlan.Notes.Add("「" + item.Label + "」超出范围 " + item.Min + "–" + item.Max + "，已忽略：" + text6);
					continue;
				}
			}
			else if (item.Kind == OptionKind.Choice && item.Values.Length != 0 && Array.IndexOf(item.Values, text6) < 0)
			{
				launchPlan.Notes.Add("「" + item.Label + "」的值不在可选范围内，已忽略：" + text6);
				continue;
			}
			if (item.IsTitleArg)
			{
				if (text6 == "1")
				{
					list.Add("-skipToIIS");
				}
			}
			else if (!string.IsNullOrEmpty(item.CliFlag))
			{
				launchPlan.Args.Add(item.CliFlag);
				launchPlan.Args.Add(text6);
			}
			else if (!string.IsNullOrEmpty(item.Env))
			{
				launchPlan.Env[item.Env] = text6;
			}
		}
		if (list.Count > 0)
		{
			launchPlan.Args.Add("--");
			launchPlan.Args.AddRange(list);
		}
		if (installedBuild.Known && installedBuild.Channel != channel)
		{
			launchPlan.Notes.Add("注意：已安装的是 " + installedBuild.Describe() + "，而当前选择的是 " + Gpu.ChannelName(channel) + "。AMD 与 NVIDIA 的 larp.exe 不能混用，请到「LARP 更新」页切换渠道或重新导入。");
		}
		return launchPlan;
	}

	public static LaunchPlan BuildTranslate(AppPaths paths, string gameDir, bool validate, bool pipelines, bool list, int jobs)
	{
		LaunchPlan launchPlan = new LaunchPlan
		{
			FileName = paths.LarpExe,
			WorkingDir = paths.LarpRoot,
			LogFile = Path.Combine(paths.LauncherLogsDir, "translate.log"),
			Title = "离线着色器翻译体检"
		};
		launchPlan.Args.Add("translate");
		if (!string.IsNullOrEmpty(gameDir))
		{
			launchPlan.Args.Add(gameDir);
		}
		if (validate)
		{
			launchPlan.Args.Add("--validate");
		}
		if (pipelines)
		{
			launchPlan.Args.Add("--pipelines");
		}
		if (list)
		{
			launchPlan.Args.Add("--list");
		}
		if (jobs > 0)
		{
			launchPlan.Args.Add("--jobs");
			launchPlan.Args.Add(jobs.ToString(CultureInfo.InvariantCulture));
		}
		launchPlan.Env["LARP_GAME_DIR"] = gameDir ?? string.Empty;
		launchPlan.Env["LARP_CACHE_DIR"] = paths.DefaultCacheDir;
		launchPlan.Env["LARP_DATA_DIR"] = paths.DataDir;
		launchPlan.Notes.Add("离线体检只做翻译与校验并输出报告，不会写入游戏运行时使用的着色器缓存；真正填充缓存要靠「预热」或正常启动。");
		return launchPlan;
	}

	public static LaunchPlan BuildSimple(AppPaths paths, string title, params string[] args)
	{
		LaunchPlan launchPlan = new LaunchPlan();
		launchPlan.FileName = paths.LarpExe;
		launchPlan.WorkingDir = paths.LarpRoot;
		launchPlan.LogFile = Path.Combine(paths.LauncherLogsDir, "command.log");
		launchPlan.Title = title;
		launchPlan.Args.AddRange(args);
		return launchPlan;
	}

	public static LaunchPlan BuildNvProfile(AppPaths paths, int mb, bool remove)
	{
		LaunchPlan launchPlan = BuildSimple(paths, "NVIDIA 着色器堆配置", "nv-profile");
		if (remove)
		{
			launchPlan.Args.Add("--remove");
		}
		else if (mb > 0)
		{
			launchPlan.Args.Add("--mb");
			launchPlan.Args.Add(mb.ToString(CultureInfo.InvariantCulture));
		}
		launchPlan.RequiresAdmin = true;
		launchPlan.LogFile = Path.Combine(paths.LauncherLogsDir, "nv-profile.log");
		return launchPlan;
	}
}
