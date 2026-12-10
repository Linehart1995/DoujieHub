using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>One "key = value" line plus the comment block that sits directly above it.</summary>
    internal sealed class IniEntry
    {
        public string Section = string.Empty;
        public string Key = string.Empty;
        public string Value = string.Empty;
        public int LineIndex = -1;
        public readonly List<string> Comments = new List<string>();

        public string Raw { get; set; }
    }

    /// <summary>
    /// Minimal INI reader/writer that keeps every comment, blank line and the original order, so
    /// writing a value back never rewrites a file the game or a mod owns.
    /// </summary>
    internal sealed class IniFile
    {
        private readonly List<string> _lines = new List<string>();

        private IniFile(string path)
        {
            Path = path;
        }

        public string Path { get; }

        public static IniFile Load(string path)
        {
            var file = new IniFile(path);
            try
            {
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8)) file._lines.Add(line);
                }
            }
            catch (Exception)
            {
                // an unreadable file is treated as empty; the caller decides what to do
            }
            return file;
        }

        public IReadOnlyList<string> Lines => _lines;

        public List<IniEntry> Entries()
        {
            var result = new List<IniEntry>();
            string section = string.Empty;
            var pending = new List<string>();

            for (int i = 0; i < _lines.Count; i++)
            {
                string raw = _lines[i];
                string trimmed = raw.Trim();

                if (trimmed.Length == 0)
                {
                    pending.Clear();
                    continue;
                }
                if (trimmed.StartsWith(";") || trimmed.StartsWith("#"))
                {
                    pending.Add(trimmed.Substring(1).Trim());
                    continue;
                }
                if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                {
                    section = trimmed.Substring(1, trimmed.Length - 2).Trim();
                    pending.Clear();
                    continue;
                }

                int eq = trimmed.IndexOf('=');
                if (eq <= 0)
                {
                    pending.Clear();
                    continue;
                }

                var entry = new IniEntry
                {
                    Section = section,
                    Key = trimmed.Substring(0, eq).Trim(),
                    Value = trimmed.Substring(eq + 1).Trim(),
                    LineIndex = i,
                    Raw = raw
                };
                entry.Comments.AddRange(pending);
                pending.Clear();
                result.Add(entry);
            }
            return result;
        }

        public IniEntry Find(string section, string key)
        {
            foreach (IniEntry entry in Entries())
            {
                if (!string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(section) && !string.Equals(entry.Section, section, StringComparison.OrdinalIgnoreCase)) continue;
                return entry;
            }
            return null;
        }

        public string Get(string section, string key, string fallback = null)
        {
            IniEntry entry = Find(section, key);
            return entry == null ? fallback : entry.Value;
        }

        public bool Has(string section, string key) => Find(section, key) != null;

        /// <summary>
        /// The last entry with that key. larp reads a duplicated key this way (v1.2.4 made the F10
        /// controls rows read controls.ini exactly like the game does), so the controls page has to
        /// show and edit the same line the game actually uses.
        /// </summary>
        public IniEntry FindLast(string section, string key)
        {
            IniEntry last = null;
            foreach (IniEntry entry in Entries())
            {
                if (!string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(section) && !string.Equals(entry.Section, section, StringComparison.OrdinalIgnoreCase)) continue;
                last = entry;
            }
            return last;
        }

        public string GetLast(string section, string key, string fallback = null)
        {
            IniEntry entry = FindLast(section, key);
            return entry == null ? fallback : entry.Value;
        }

        /// <summary>How many times a key is written in the file (0 when it is absent).</summary>
        public int CountKeys(string section, string key)
        {
            int count = 0;
            foreach (IniEntry entry in Entries())
            {
                if (!string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(section) && !string.Equals(entry.Section, section, StringComparison.OrdinalIgnoreCase)) continue;
                count++;
            }
            return count;
        }

        /// <summary>Updates the last occurrence in place; adds the key when it is missing.</summary>
        public void SetLast(string section, string key, string value)
        {
            IniEntry entry = FindLast(section, key);
            if (entry == null)
            {
                Set(section, key, value);
                return;
            }
            _lines[entry.LineIndex] = key + " = " + (value ?? string.Empty);
        }

        public void RemoveLast(string section, string key)
        {
            IniEntry entry = FindLast(section, key);
            if (entry != null) _lines[entry.LineIndex] = string.Empty;
        }

        /// <summary>Updates the value in place; adds the key under the section when it is missing.</summary>
        public void Set(string section, string key, string value)
        {
            IniEntry entry = Find(section, key);
            string text = key + " = " + (value ?? string.Empty);
            if (entry != null)
            {
                _lines[entry.LineIndex] = text;
                return;
            }

            int insertAt = -1;
            if (!string.IsNullOrEmpty(section))
            {
                int header = -1;
                for (int i = 0; i < _lines.Count; i++)
                {
                    string t = _lines[i].Trim();
                    if (t.StartsWith("[") && t.EndsWith("]") &&
                        string.Equals(t.Substring(1, t.Length - 2).Trim(), section, StringComparison.OrdinalIgnoreCase))
                    {
                        header = i;
                        break;
                    }
                }
                if (header >= 0)
                {
                    insertAt = header + 1;
                    for (int i = header + 1; i < _lines.Count; i++)
                    {
                        string t = _lines[i].Trim();
                        if (t.StartsWith("[") && t.EndsWith("]")) break;
                        insertAt = i + 1;
                    }
                }
            }

            if (insertAt < 0)
            {
                if (!string.IsNullOrEmpty(section)) _lines.Add("[" + section + "]");
                _lines.Add(text);
            }
            else
            {
                _lines.Insert(insertAt, text);
            }
        }

        public void Remove(string section, string key)
        {
            IniEntry entry = Find(section, key);
            if (entry != null) _lines[entry.LineIndex] = string.Empty;
        }

        public void Save()
        {
            var builder = new StringBuilder();
            foreach (string line in _lines) builder.Append(line).Append("\r\n");
            Fs.EnsureParent(Path);
            Fs.WriteAllTextAtomic(Path, builder.ToString());
        }

        /// <summary>
        /// 原地覆盖写（不换文件）。收编成硬链接之后必须走这条：
        /// Save() 的「写临时文件再改名」会换掉 inode，硬链接就断了，
        /// 内核会读回它自己目录里那份旧文件，等于收编白做。
        /// </summary>
        public void SaveInPlace()
        {
            var builder = new StringBuilder();
            foreach (string line in _lines) builder.Append(line).Append("\r\n");
            Fs.EnsureParent(Path);

            // 原文件带 BOM 就还带 BOM，不带就不带 —— 有些内核按字节读配置，编码变了会读不出来。
            bool bom = false;
            try
            {
                using (var fs = new FileStream(Path, FileMode.Open, FileAccess.Read))
                {
                    if (fs.Length >= 3)
                        bom = fs.ReadByte() == 0xEF && fs.ReadByte() == 0xBB && fs.ReadByte() == 0xBF;
                }
            }
            catch (Exception) { }

            File.WriteAllText(Path, builder.ToString(), new UTF8Encoding(bom));
        }
    }
}
