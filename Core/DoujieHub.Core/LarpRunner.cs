using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace DoujieHub.Core;

public static class LarpRunner
{
	public static ProcessStartInfo CreateStartInfo(LaunchPlan plan)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo
		{
			FileName = plan.FileName,
			Arguments = plan.ArgumentsString(),
			WorkingDirectory = plan.WorkingDir,
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			CreateNoWindow = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};
		StringDictionary environmentVariables = processStartInfo.EnvironmentVariables;
		List<string> list = new List<string>();
		foreach (string key in environmentVariables.Keys)
		{
			if (key != null && (key.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase) || key.StartsWith("MENYOO_DX12", StringComparison.OrdinalIgnoreCase)))
			{
				list.Add(key);
			}
		}
		foreach (string item in list)
		{
			environmentVariables.Remove(item);
		}
		foreach (KeyValuePair<string, string> item2 in plan.Env)
		{
			environmentVariables[item2.Key] = item2.Value;
		}
		return processStartInfo;
	}

	public static RunResult Run(LaunchPlan plan, Action<string> onOutput, Action<string> onError, Func<bool> cancelRequested)
	{
		RunResult runResult = new RunResult
		{
			LogFile = plan.LogFile
		};
		foreach (KeyValuePair<string, string> item in plan.Env)
		{
			if (item.Key.Equals("LARP_CACHE_DIR", StringComparison.OrdinalIgnoreCase) || item.Key.Equals("LARP_DATA_DIR", StringComparison.OrdinalIgnoreCase) || item.Key.Equals("TEMP", StringComparison.OrdinalIgnoreCase))
			{
				Fs.EnsureDir(item.Value);
			}
		}
		Fs.EnsureParent(plan.LogFile);
		if (!string.IsNullOrEmpty(plan.WorkingDir))
		{
			Fs.EnsureDir(plan.WorkingDir);
		}
		bool append = Path.GetFileName(plan.LogFile).Equals("command.log", StringComparison.OrdinalIgnoreCase);
		StreamWriter log = new StreamWriter(plan.LogFile, append, Fs.Utf8NoBom)
		{
			AutoFlush = true
		};
		log.WriteLine("# " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
		log.WriteLine("# " + plan.CommandLine);
		foreach (KeyValuePair<string, string> item2 in plan.Env)
		{
			log.WriteLine("# env " + item2.Key + "=" + item2.Value);
		}
		using (log)
		{
			using Process process = new Process
			{
				StartInfo = CreateStartInfo(plan)
			};
			process.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
			{
				if (e.Data != null)
				{
					lock (log)
					{
						log.WriteLine(e.Data);
					}
					onOutput?.Invoke(e.Data);
				}
			};
			process.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
			{
				if (e.Data != null)
				{
					lock (log)
					{
						log.WriteLine(e.Data);
					}
					onError?.Invoke(e.Data);
				}
			};
			try
			{
				process.Start();
			}
			catch (Exception ex)
			{
				lock (log)
				{
					log.WriteLine("# 启动失败: " + ex.Message);
				}
				runResult.ExitCode = -1;
				return runResult;
			}
			process.BeginOutputReadLine();
			process.BeginErrorReadLine();
			while (!process.WaitForExit(200))
			{
				if (cancelRequested != null && cancelRequested())
				{
					try
					{
						process.Kill();
					}
					catch (InvalidOperationException)
					{
					}
					catch (Win32Exception)
					{
					}
					runResult.Cancelled = true;
					break;
				}
			}
			if (!runResult.Cancelled)
			{
				process.WaitForExit(2000);
			}
			runResult.ExitCode = (runResult.Cancelled ? (-1) : process.ExitCode);
		}
		if (!runResult.Cancelled && runResult.ExitCode != 0 && Path.GetFileName(plan.LogFile).Equals("play.log", StringComparison.OrdinalIgnoreCase))
		{
			string text = Path.Combine(Path.GetDirectoryName(plan.LogFile) ?? string.Empty, "play-last-crash.log");
			try
			{
				File.Copy(plan.LogFile, text, overwrite: true);
				runResult.CrashLog = text;
			}
			catch (IOException)
			{
			}
		}
		return runResult;
	}

	public static int RunElevated(LaunchPlan plan)
	{
		ProcessStartInfo startInfo = new ProcessStartInfo
		{
			FileName = plan.FileName,
			Arguments = plan.ArgumentsString(),
			WorkingDirectory = plan.WorkingDir,
			UseShellExecute = true,
			Verb = "runas",
			WindowStyle = ProcessWindowStyle.Normal
		};
		try
		{
			using Process process = Process.Start(startInfo);
			if (process == null)
			{
				return -1;
			}
			process.WaitForExit();
			return process.ExitCode;
		}
		catch (Win32Exception)
		{
			return -2;
		}
	}
}
