using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace DoujieHub.Core;

public sealed class LaunchPlan
{
	public string FileName { get; set; } = string.Empty;

	public List<string> Args { get; } = new List<string>();

	public Dictionary<string, string> Env { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	public string WorkingDir { get; set; } = string.Empty;

	public string LogFile { get; set; } = string.Empty;

	public string Title { get; set; } = string.Empty;

	public List<string> Notes { get; } = new List<string>();

	public bool RequiresAdmin { get; set; }

	public string CommandLine => Quote(FileName) + ((Args.Count > 0) ? (" " + ArgumentsString()) : string.Empty);

	public string ArgumentsString()
	{
		return string.Join(" ", Args.Select(Quote));
	}

	public static string Quote(string token)
	{
		if (string.IsNullOrEmpty(token))
		{
			return "\"\"";
		}
		if (token.IndexOfAny(new char[3] { ' ', '\t', '"' }) < 0)
		{
			return token;
		}
		return "\"" + token.Replace("\"", "\\\"") + "\"";
	}

	public string EnvSummary()
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (KeyValuePair<string, string> item in Env.OrderBy<KeyValuePair<string, string>, string>((KeyValuePair<string, string> k) => k.Key, StringComparer.OrdinalIgnoreCase))
		{
			stringBuilder.Append(item.Key).Append('=').Append(item.Value)
				.Append('\n');
		}
		return stringBuilder.ToString();
	}
}
