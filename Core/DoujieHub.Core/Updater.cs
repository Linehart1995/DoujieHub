using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;

namespace DoujieHub.Core;

public sealed class Updater
{
	private readonly AppPaths _paths;

	private readonly HttpClient _http;

	private static readonly string[] ProtectedPaths = new string[10] { "options.ini", "controls.ini", "game-dir.txt", "larp-channel.txt", "data", "cache", "logs", "mods", "bin/dxgi.dll", "bin/menyooStuff" };

	public string DownloadDir => Path.Combine(_paths.StateRoot, "downloads");

	public Updater(AppPaths paths, HttpClient http)
	{
		_paths = paths;
		_http = http;
	}

	private static bool IsProtected(string relative)
	{
		string text = relative.Replace('\\', '/').TrimStart(new char[1] { '/' });
		string[] protectedPaths = ProtectedPaths;
		foreach (string text2 in protectedPaths)
		{
			if (text.Equals(text2, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			if (text.StartsWith(text2 + "/", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	public DownloadResult Download(string url, string fileName, string expectedSha, Action<long, long> progress, Func<bool> cancel)
	{
		DownloadResult downloadResult = new DownloadResult();
		Fs.EnsureDir(DownloadDir);
		string text = Fs.SafeName(Path.GetFileName(fileName ?? "larp-package.zip"));
		// 内核包一律是 zip；修改器是单个 dll（worldsmith.dll），带扩展名的名字原样保留，别给人家加个 .zip 后缀。
		if (string.IsNullOrEmpty(Path.GetExtension(text)))
		{
			text += ".zip";
		}
		string text2 = Path.Combine(DownloadDir, text);
		string text3 = text2 + ".part";
		try
		{
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, url);
			using HttpResponseMessage httpResponseMessage = _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
			if (!httpResponseMessage.IsSuccessStatusCode)
			{
				downloadResult.Message = "下载失败：HTTP " + (int)httpResponseMessage.StatusCode + " " + httpResponseMessage.ReasonPhrase;
				return downloadResult;
			}
			long valueOrDefault = httpResponseMessage.Content.Headers.ContentLength.GetValueOrDefault();
			using Stream stream = httpResponseMessage.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
			using FileStream fileStream = new FileStream(text3, FileMode.Create, FileAccess.Write, FileShare.None, 65536);
			byte[] array = new byte[65536];
			long num = 0L;
			int num2;
			while ((num2 = stream.Read(array, 0, array.Length)) > 0)
			{
				if (cancel != null && cancel())
				{
					downloadResult.Cancelled = true;
					downloadResult.Message = "已取消下载。";
					fileStream.Close();
					Fs.TryDeleteFile(text3);
					return downloadResult;
				}
				fileStream.Write(array, 0, num2);
				num += num2;
				progress?.Invoke(num, valueOrDefault);
			}
		}
		catch (Exception ex)
		{
			Fs.TryDeleteFile(text3);
			downloadResult.Message = "下载失败：" + ex.Message;
			return downloadResult;
		}
		string text4 = Fs.Sha256File(text3);
		if (!string.IsNullOrEmpty(expectedSha) && !string.Equals(text4, expectedSha, StringComparison.OrdinalIgnoreCase))
		{
			Fs.TryDeleteFile(text3);
			downloadResult.Message = "校验失败：期望 SHA-256 " + expectedSha + "，实际 " + text4 + "。文件已删除。";
			return downloadResult;
		}
		if (File.Exists(text2))
		{
			File.Delete(text2);
		}
		File.Move(text3, text2);
		downloadResult.Ok = true;
		downloadResult.FilePath = text2;
		downloadResult.Sha256 = text4;
		downloadResult.Message = "下载完成并通过校验（SHA-256 " + text4.Substring(0, 12) + "…）";
		return downloadResult;
	}

	public ApplyResult ApplyZip(string zipPath, Channel channel, string version, string tag, string source, string expectedExeSha)
	{
		ApplyResult applyResult = new ApplyResult
		{
			Channel = channel,
			Version = (version ?? string.Empty),
			Tag = (tag ?? string.Empty)
		};
		if (!File.Exists(zipPath))
		{
			applyResult.Message = "找不到包文件：" + zipPath;
			return applyResult;
		}
		string text = Path.Combine(_paths.StateRoot, "extract", Guid.NewGuid().ToString("N"));
		try
		{
			using (ZipArchive zipArchive = ZipFile.OpenRead(zipPath))
			{
				string root = DetectZipRoot(zipArchive);
				if (root == null)
				{
					applyResult.Message = "这个压缩包里没有 bin\\larp.exe，不是 LARP 运行时包。";
					return applyResult;
				}
				applyResult.IsFullInstall = zipArchive.Entries.Any((ZipArchiveEntry e) => e.FullName.Replace('\\', '/').StartsWith(root + "bin/dlss/", StringComparison.OrdinalIgnoreCase));
				ExtractTo(zipArchive, root, text);
			}
			string sourceRoot = text;
			ApplyDirectory(sourceRoot, applyResult, expectedExeSha, source);
			applyResult.Ok = true;
			applyResult.Message = (applyResult.IsFullInstall ? "完整安装" : "增量更新") + "完成：" + applyResult.FilesCopied + " 个文件。";
		}
		catch (Exception ex)
		{
			applyResult.Ok = false;
			applyResult.Message = "应用失败：" + ex.Message;
		}
		finally
		{
			Fs.TryDeleteDirectory(text);
		}
		return applyResult;
	}

	public ApplyResult ImportFolder(string folder, Channel channel, string version, string tag, string source, string expectedExeSha)
	{
		ApplyResult applyResult = new ApplyResult
		{
			Channel = channel,
			Version = (version ?? string.Empty),
			Tag = (tag ?? string.Empty)
		};
		string text = null;
		if (File.Exists(Path.Combine(folder, "bin", "larp.exe")))
		{
			text = folder;
		}
		else if (File.Exists(Path.Combine(folder, "Larp", "bin", "larp.exe")))
		{
			text = Path.Combine(folder, "Larp");
		}
		if (text == null)
		{
			applyResult.Message = "所选文件夹里没有 bin\\larp.exe（也没有 Larp\\bin\\larp.exe）。";
			return applyResult;
		}
		applyResult.IsFullInstall = Directory.Exists(Path.Combine(text, "bin", "dlss"));
		try
		{
			ApplyDirectory(text, applyResult, expectedExeSha, source);
			applyResult.Ok = true;
			applyResult.Message = "导入完成：" + applyResult.FilesCopied + " 个文件。";
		}
		catch (Exception ex)
		{
			applyResult.Ok = false;
			applyResult.Message = "导入失败：" + ex.Message;
		}
		return applyResult;
	}

	private static string DetectZipRoot(ZipArchive zip)
	{
		foreach (ZipArchiveEntry entry in zip.Entries)
		{
			string text = entry.FullName.Replace('\\', '/');
			if (text.EndsWith("/bin/larp.exe", StringComparison.OrdinalIgnoreCase) || text.Equals("bin/larp.exe", StringComparison.OrdinalIgnoreCase))
			{
				int num = text.Length - "bin/larp.exe".Length;
				return (num > 0) ? text.Substring(0, num) : string.Empty;
			}
		}
		return null;
	}

	private static void ExtractTo(ZipArchive zip, string root, string target)
	{
		Fs.EnsureDir(target);
		string fullPath = Path.GetFullPath(target);
		char directorySeparatorChar = Path.DirectorySeparatorChar;
		string value = fullPath + directorySeparatorChar;
		foreach (ZipArchiveEntry entry in zip.Entries)
		{
			string text = entry.FullName.Replace('\\', '/');
			if (text.EndsWith("/", StringComparison.Ordinal) || (root.Length > 0 && !text.StartsWith(root, StringComparison.OrdinalIgnoreCase)))
			{
				continue;
			}
			string text2 = (text.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? text.Substring(root.Length) : text);
			if (text2.Length == 0)
			{
				continue;
			}
			string fullPath2 = Path.GetFullPath(Path.Combine(target, text2.Replace('/', Path.DirectorySeparatorChar)));
			if (!fullPath2.StartsWith(value, StringComparison.OrdinalIgnoreCase))
			{
				throw new IOException("压缩包里有越界路径，已停止：" + entry.FullName);
			}
			Fs.EnsureParent(fullPath2);
			using Stream stream = entry.Open();
			using FileStream destination = new FileStream(fullPath2, FileMode.Create, FileAccess.Write, FileShare.None);
			stream.CopyTo(destination);
		}
	}

	private void ApplyDirectory(string sourceRoot, ApplyResult result, string expectedExeSha, string source)
	{
		string backupDir = BackupCurrent();
		result.BackupDir = backupDir;
		Fs.EnsureDir(_paths.LarpRoot);
		int num = 0;
		string[] files = Directory.GetFiles(sourceRoot, "*", SearchOption.AllDirectories);
		foreach (string text in files)
		{
			string text2 = text.Substring(sourceRoot.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
			if (!IsProtected(text2))
			{
				string text3 = Path.Combine(_paths.LarpRoot, text2);
				Fs.EnsureParent(text3);
				File.Copy(text, text3, overwrite: true);
				num++;
			}
		}
		result.FilesCopied = num;
		files = new string[4] { _paths.DataDir, _paths.DefaultCacheDir, _paths.LarpLogsDir, _paths.ModsDir };
		for (int i = 0; i < files.Length; i++)
		{
			Fs.EnsureDir(files[i]);
		}
		InstalledBuild installedBuild = new InstalledBuild
		{
			Channel = result.Channel,
			Version = result.Version,
			Tag = result.Tag,
			Source = (string.IsNullOrEmpty(source) ? "manual" : source),
			InstalledAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
		};
		if (File.Exists(_paths.LarpExe))
		{
			string a = (installedBuild.Sha256 = Fs.Sha256File(_paths.LarpExe));
			if (!string.IsNullOrEmpty(expectedExeSha))
			{
				result.ExeVerified = string.Equals(a, expectedExeSha, StringComparison.OrdinalIgnoreCase);
				result.Notes.Add(result.ExeVerified ? "larp.exe 校验通过（与发布说明一致）。" : "larp.exe 的 SHA-256 与发布说明不一致，请确认包来源。");
			}
		}
		else
		{
			result.Notes.Add("警告：应用后仍找不到 " + _paths.LarpExe);
		}
		installedBuild.Write(_paths.ChannelMarker);
		if (!result.IsFullInstall && !Directory.Exists(Path.Combine(_paths.BinDir, "dlss")))
		{
			result.Notes.Add("这是增量更新包，不含 bin\\dlss、bin\\fsr、bin\\D3D12；如果这是首次安装，请改用 FULL 包。");
		}
	}

	private string BackupCurrent()
	{
		if (!File.Exists(_paths.LarpExe) && !Directory.Exists(_paths.BinDir))
		{
			return string.Empty;
		}
		string text = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
		string text2 = Path.Combine(_paths.BackupsRoot, text);
		Fs.EnsureDir(text2);
		InstalledBuild installedBuild = InstalledBuild.Read(_paths.ChannelMarker);
		IniFile iniFile = new IniFile();
		iniFile.Set("build", "channel", Gpu.ChannelSlug(installedBuild.Channel));
		iniFile.Set("build", "version", installedBuild.Version ?? string.Empty);
		iniFile.Set("build", "tag", installedBuild.Tag ?? string.Empty);
		iniFile.Set("build", "created", text);
		if (File.Exists(_paths.LarpExe))
		{
			File.Copy(_paths.LarpExe, Path.Combine(text2, "larp.exe"), overwrite: true);
			iniFile.Set("build", "exe_sha256", Fs.Sha256File(_paths.LarpExe));
		}
		string text3 = Path.Combine(_paths.BinDir, "shader-replace");
		if (Directory.Exists(text3))
		{
			Fs.CopyDirectory(text3, Path.Combine(text2, "shader-replace"));
		}
		iniFile.Save(Path.Combine(text2, "backup.ini"));
		return text2;
	}

	public List<BackupInfo> ListBackups()
	{
		List<BackupInfo> list = new List<BackupInfo>();
		if (!Directory.Exists(_paths.BackupsRoot))
		{
			return list;
		}
		foreach (string item in from d in Directory.GetDirectories(_paths.BackupsRoot)
			orderby d descending
			select d)
		{
			IniFile iniFile = IniFile.Load(Path.Combine(item, "backup.ini"));
			list.Add(new BackupInfo
			{
				Directory = item,
				Created = iniFile.Get("build", "created", Path.GetFileName(item)),
				Channel = Gpu.ChannelFromSlug(iniFile.Get("build", "channel", "auto")),
				Version = iniFile.Get("build", "version", string.Empty),
				Tag = iniFile.Get("build", "tag", string.Empty),
				HasExe = File.Exists(Path.Combine(item, "larp.exe"))
			});
		}
		return list;
	}

	public ApplyResult Rollback(string backupDir)
	{
		ApplyResult applyResult = new ApplyResult();
		if (!Directory.Exists(backupDir))
		{
			applyResult.Message = "备份不存在：" + backupDir;
			return applyResult;
		}
		string text = Path.Combine(backupDir, "larp.exe");
		if (File.Exists(text))
		{
			Fs.EnsureDir(_paths.BinDir);
			File.Copy(text, _paths.LarpExe, overwrite: true);
			applyResult.FilesCopied++;
		}
		string text2 = Path.Combine(backupDir, "shader-replace");
		if (Directory.Exists(text2))
		{
			Fs.CopyDirectory(text2, Path.Combine(_paths.BinDir, "shader-replace"));
		}
		IniFile iniFile = IniFile.Load(Path.Combine(backupDir, "backup.ini"));
		applyResult.Channel = Gpu.ChannelFromSlug(iniFile.Get("build", "channel", "auto"));
		applyResult.Version = iniFile.Get("build", "version", string.Empty);
		applyResult.Tag = iniFile.Get("build", "tag", string.Empty);
		InstalledBuild installedBuild = new InstalledBuild();
		installedBuild.Channel = applyResult.Channel;
		installedBuild.Version = applyResult.Version;
		installedBuild.Tag = applyResult.Tag;
		installedBuild.Source = "rollback " + Path.GetFileName(backupDir);
		installedBuild.Sha256 = iniFile.Get("build", "exe_sha256", string.Empty);
		installedBuild.InstalledAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
		installedBuild.Write(_paths.ChannelMarker);
		applyResult.Ok = true;
		applyResult.Message = "已回滚到备份 " + Path.GetFileName(backupDir) + "。";
		applyResult.Notes.Add("回滚只恢复了 larp.exe 与 shader-replace；如果是完整包更新，bin\\dlss、bin\\fsr 等其余文件保持新版。");
		return applyResult;
	}
}
