using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DoujieHub.Core;

public static class MiniJson
{
	public static object Parse(string text)
	{
		int i = 0;
		object result = ParseValue(text, ref i);
		SkipWs(text, ref i);
		return result;
	}

	private static void SkipWs(string s, ref int i)
	{
		while (i < s.Length && char.IsWhiteSpace(s[i]))
		{
			i++;
		}
	}

	private static object ParseValue(string s, ref int i)
	{
		SkipWs(s, ref i);
		if (i >= s.Length)
		{
			throw new FormatException("JSON 意外结束");
		}
		switch (s[i])
		{
		case '{':
			return ParseObject(s, ref i);
		case '[':
			return ParseArray(s, ref i);
		case '"':
			return ParseString(s, ref i);
		case 'f':
		case 't':
			return ParseBool(s, ref i);
		case 'n':
			i += 4;
			return null;
		default:
			return ParseNumber(s, ref i);
		}
	}

	private static Dictionary<string, object> ParseObject(string s, ref int i)
	{
		Dictionary<string, object> dictionary = new Dictionary<string, object>(StringComparer.Ordinal);
		i++;
		SkipWs(s, ref i);
		if (i < s.Length && s[i] == '}')
		{
			i++;
			return dictionary;
		}
		while (true)
		{
			SkipWs(s, ref i);
			string key = ParseString(s, ref i);
			SkipWs(s, ref i);
			if (i >= s.Length || s[i] != ':')
			{
				throw new FormatException("JSON 缺少冒号");
			}
			i++;
			dictionary[key] = ParseValue(s, ref i);
			SkipWs(s, ref i);
			if (i >= s.Length || s[i] != ',')
			{
				break;
			}
			i++;
		}
		if (i < s.Length && s[i] == '}')
		{
			i++;
			return dictionary;
		}
		throw new FormatException("JSON 对象格式错误");
	}

	private static List<object> ParseArray(string s, ref int i)
	{
		List<object> list = new List<object>();
		i++;
		SkipWs(s, ref i);
		if (i < s.Length && s[i] == ']')
		{
			i++;
			return list;
		}
		while (true)
		{
			list.Add(ParseValue(s, ref i));
			SkipWs(s, ref i);
			if (i >= s.Length || s[i] != ',')
			{
				break;
			}
			i++;
		}
		if (i < s.Length && s[i] == ']')
		{
			i++;
			return list;
		}
		throw new FormatException("JSON 数组格式错误");
	}

	private static string ParseString(string s, ref int i)
	{
		if (i >= s.Length || s[i] != '"')
		{
			throw new FormatException("JSON 字符串格式错误");
		}
		i++;
		StringBuilder stringBuilder = new StringBuilder();
		while (i < s.Length)
		{
			char c = s[i++];
			switch (c)
			{
			case '"':
				return stringBuilder.ToString();
			default:
				stringBuilder.Append(c);
				continue;
			case '\\':
				break;
			}
			if (i >= s.Length)
			{
				break;
			}
			char c2 = s[i++];
			switch (c2)
			{
			case 'n':
				stringBuilder.Append('\n');
				break;
			case 't':
				stringBuilder.Append('\t');
				break;
			case 'r':
				stringBuilder.Append('\r');
				break;
			case 'b':
				stringBuilder.Append('\b');
				break;
			case 'f':
				stringBuilder.Append('\f');
				break;
			case '/':
				stringBuilder.Append('/');
				break;
			case '"':
				stringBuilder.Append('"');
				break;
			case '\\':
				stringBuilder.Append('\\');
				break;
			case 'u':
				if (i + 4 <= s.Length)
				{
					stringBuilder.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
					i += 4;
				}
				break;
			default:
				stringBuilder.Append(c2);
				break;
			}
		}
		throw new FormatException("JSON 字符串未结束");
	}

	private static object ParseBool(string s, ref int i)
	{
		if (s.Length - i >= 4 && s.Substring(i, 4) == "true")
		{
			i += 4;
			return true;
		}
		if (s.Length - i >= 5 && s.Substring(i, 5) == "false")
		{
			i += 5;
			return false;
		}
		throw new FormatException("JSON 布尔值格式错误");
	}

	private static object ParseNumber(string s, ref int i)
	{
		int num = i;
		while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0)
		{
			i++;
		}
		string text = s.Substring(num, i - num);
		if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return result;
		}
		throw new FormatException("JSON 数字格式错误: " + text);
	}

	public static Dictionary<string, object> AsObject(object value)
	{
		return value as Dictionary<string, object>;
	}

	public static List<object> AsArray(object value)
	{
		return value as List<object>;
	}

	public static string Str(object value)
	{
		if (value == null)
		{
			return null;
		}
		if (value is string result)
		{
			return result;
		}
		if (value is bool)
		{
			if (!(bool)value)
			{
				return "false";
			}
			return "true";
		}
		if (value is double num)
		{
			return num.ToString("R", CultureInfo.InvariantCulture);
		}
		return value.ToString();
	}

	public static object Get(object value, string key)
	{
		if (AsObject(value) == null || !AsObject(value).TryGetValue(key, out var value2))
		{
			return null;
		}
		return value2;
	}

	public static string GetString(object value, string key)
	{
		return Str(Get(value, key));
	}

	public static bool GetBool(object value, string key, bool fallback = false)
	{
		object obj = Get(value, key);
		if (obj is bool)
		{
			return (bool)obj;
		}
		if (obj is string value2 && bool.TryParse(value2, out var result))
		{
			return result;
		}
		return fallback;
	}

	public static long GetLong(object value, string key, long fallback = 0L)
	{
		object obj = Get(value, key);
		if (obj is double num)
		{
			return (long)num;
		}
		if (obj is string s && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return result;
		}
		return fallback;
	}

	public static List<object> GetArray(object value, string key)
	{
		return AsArray(Get(value, key)) ?? new List<object>();
	}
}
