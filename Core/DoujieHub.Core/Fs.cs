using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DoujieHub.Core;

public static class Fs
{
	public static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

	public static void EnsureDir(string path)
	{
		if (!string.IsNullOrEmpty(path) && !Directory.Exists(path))
		{
			Directory.CreateDirectory(path);
		}
	}

	public static void EnsureParent(string file)
	{
		EnsureDir(Path.GetDirectoryName(file));
	}

	public static string HumanBytes(long bytes)
	{
		if (bytes < 1024)
		{
			return bytes.ToString(CultureInfo.InvariantCulture) + " B";
		}
		double num = (double)bytes / 1024.0;
		string[] array = new string[4] { "KB", "MB", "GB", "TB" };
		int num2 = 0;
		while (num >= 1024.0 && num2 < array.Length - 1)
		{
			num /= 1024.0;
			num2++;
		}
		return num.ToString((num >= 100.0) ? "0" : "0.0", CultureInfo.InvariantCulture) + " " + array[num2];
	}

	public static long DirectorySize(string path)
	{
		if (!Directory.Exists(path))
		{
			return 0L;
		}
		long num = 0L;
		try
		{
			foreach (string item in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
			{
				try
				{
					num += new FileInfo(item).Length;
				}
				catch (IOException)
				{
				}
				catch (UnauthorizedAccessException)
				{
				}
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		return num;
	}

	public static int CountFiles(string path, string pattern = "*")
	{
		if (!Directory.Exists(path))
		{
			return 0;
		}
		try
		{
			return Directory.GetFiles(path, pattern, SearchOption.AllDirectories).Length;
		}
		catch (IOException)
		{
			return 0;
		}
		catch (UnauthorizedAccessException)
		{
			return 0;
		}
	}

	public static void CopyDirectory(string source, string target, bool overwrite = true)
	{
		if (Directory.Exists(source))
		{
			EnsureDir(target);
			string[] directories = Directory.GetDirectories(source, "*", SearchOption.AllDirectories);
			foreach (string text in directories)
			{
				EnsureDir(Path.Combine(target, text.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
			}
			directories = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
			foreach (string text2 in directories)
			{
				string path = text2.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
				string text3 = Path.Combine(target, path);
				EnsureParent(text3);
				File.Copy(text2, text3, overwrite);
			}
		}
	}

	public static void DeleteDirectory(string path)
	{
		if (Directory.Exists(path))
		{
			Directory.Delete(path, recursive: true);
		}
	}

	public static void TryDeleteFile(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	public static void TryDeleteDirectory(string path)
	{
		try
		{
			if (Directory.Exists(path))
			{
				Directory.Delete(path, recursive: true);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	public static void WriteAllTextAtomic(string path, string content)
	{
		EnsureParent(path);
		string text = path + ".tmp";
		File.WriteAllText(text, content, Utf8NoBom);
		if (File.Exists(path))
		{
			File.Delete(path);
		}
		File.Move(text, path);
	}

	public static string ReadAllTextOrNull(string path)
	{
		try
		{
			return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
		}
		catch (IOException)
		{
			return null;
		}
		catch (UnauthorizedAccessException)
		{
			return null;
		}
	}

	public static string[] ReadAllLinesOrEmpty(string path)
	{
		try
		{
			return File.Exists(path) ? File.ReadAllLines(path, Encoding.UTF8) : new string[0];
		}
		catch (IOException)
		{
			return new string[0];
		}
		catch (UnauthorizedAccessException)
		{
			return new string[0];
		}
	}

	public static string SafeName(string name)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = name ?? string.Empty;
		foreach (char c in text)
		{
			stringBuilder.Append((char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.' || c == ' ') ? c : '_');
		}
		string text2 = stringBuilder.ToString().Trim();
		if (text2.Length != 0)
		{
			return text2;
		}
		return "profile";
	}

	public static bool IsInside(string root, string candidate)
	{
		string text = Path.GetFullPath(root).TrimEnd(new char[1] { Path.DirectorySeparatorChar });
		char directorySeparatorChar = Path.DirectorySeparatorChar;
		string value = text + directorySeparatorChar;
		string fullPath = Path.GetFullPath(candidate);
		if (!fullPath.StartsWith(value, StringComparison.OrdinalIgnoreCase))
		{
			return string.Equals(fullPath, Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static string Sha256File(string path)
	{
		using FileStream inputStream = File.OpenRead(path);
		using SHA256 sHA = SHA256.Create();
		byte[] array = sHA.ComputeHash(inputStream);
		StringBuilder stringBuilder = new StringBuilder(array.Length * 2);
		byte[] array2 = array;
		foreach (byte b in array2)
		{
			stringBuilder.Append(b.ToString("X2", CultureInfo.InvariantCulture));
		}
		return stringBuilder.ToString();
	}
}
