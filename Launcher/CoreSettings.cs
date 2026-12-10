using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 「收编」：把一个内核自己的设置文件搬进启动器的共用目录 coresettings\&lt;内核ID&gt;\，
    /// 之后启动器只认共用目录里那一份，内核也照样读得到（共用文件是原件的硬链接，两边是同一个文件）。
    ///
    /// 为什么要收编：
    /// · 内核更新、换分支、重装都会把内核目录里的配置文件冲掉，收编之后配置留在共用目录里不动；
    /// · 同是 LARP 系，官方 A 卡 / 社区分支 / N 卡 / Mousse / Nerr 的 options.ini 键都不一样，
    ///   每个内核在共用目录里各有一个独立文件，切换内核时各读各的，互不串。
    ///
    /// 关键约束：写回收编后的文件必须**原地覆盖**，不能用「写临时文件再改名」。
    /// 改名会换掉 inode，硬链接就断了，内核会读回自己目录里那份旧文件。
    /// </summary>
    internal static class CoreSettings
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

        /// <summary>共用目录根：&lt;启动器根&gt;\coresettings。</summary>
        public static string SharedRoot(AppPaths paths)
        {
            return paths == null ? string.Empty : Path.Combine(paths.ExeDir, "coresettings");
        }

        public static string SharedDir(AppPaths paths, string coreId)
        {
            return string.IsNullOrEmpty(coreId) ? string.Empty : Path.Combine(SharedRoot(paths), coreId);
        }

        private static string Rel(string settingsFile)
        {
            return (settingsFile ?? string.Empty).Replace('/', '\\');
        }

        /// <summary>共用目录里那一份的完整路径。</summary>
        public static string SharedPath(AppPaths paths, string coreId, string settingsFile)
        {
            string rel = Rel(settingsFile);
            if (string.IsNullOrEmpty(rel)) return string.Empty;
            return Path.Combine(SharedDir(paths, coreId), rel);
        }

        /// <summary>内核目录里那一份的完整路径。</summary>
        public static string NativePath(InstalledCore core, CoreDef def)
        {
            if (core == null || def == null || string.IsNullOrEmpty(core.Root) || string.IsNullOrEmpty(def.SettingsFile)) return string.Empty;
            return Path.Combine(core.Root, Rel(def.SettingsFile));
        }

        private static string MarkerPath(AppPaths paths, string coreId)
        {
            return Path.Combine(SharedDir(paths, coreId), ".adopted");
        }

        private static string PrefKey(string coreId)
        {
            return "coresettings_" + coreId;
        }

        /// <summary>这个内核现在是不是收编状态（共用目录里那份在用）。</summary>
        public static bool IsAdopted(AppPaths paths, LauncherPrefs prefs, string coreId)
        {
            if (paths == null || string.IsNullOrEmpty(coreId)) return false;
            if (prefs != null && string.Equals(prefs.Get(PrefKey(coreId)), "native", StringComparison.OrdinalIgnoreCase)) return false;
            return File.Exists(MarkerPath(paths, coreId));
        }

        /// <summary>启动器该读哪一份：收编了读共用目录，没收编读内核目录。</summary>
        public static string EffectivePath(AppPaths paths, LauncherPrefs prefs, InstalledCore core, CoreDef def)
        {
            if (core == null || def == null || string.IsNullOrEmpty(def.SettingsFile)) return string.Empty;
            if (IsAdopted(paths, prefs, def.Id))
            {
                string shared = SharedPath(paths, def.Id, def.SettingsFile);
                if (File.Exists(shared)) return shared;
            }
            return NativePath(core, def);
        }

        /// <summary>
        /// 启动器该往哪个文件写这个内核的「内核配置文件」项 —— 四个设置页、内核选项页、推荐预设
        /// 全部走这一个入口，保证同一个内核永远只有一个写入路径。
        ///
        /// 跟着收编状态走：收编了写共用目录里那份（和内核目录里那份是同一个文件），
        /// 没收编就写内核目录里那份。内核目录里没有这个文件时（有的包不带 options.ini）
        /// 会先建一个空文件，不然这一项永远没法写、也没法收编。
        /// </summary>
        public static string OptionsPath(AppPaths paths, LauncherPrefs prefs, InstalledCore core, CoreDef def)
        {
            if (paths == null || def == null) return null;
            if (core == null || string.IsNullOrEmpty(core.Root) || !Directory.Exists(core.Root)) return null;

            string effective = EffectivePath(paths, prefs, core, def);
            if (!string.IsNullOrEmpty(effective) && File.Exists(effective)) return effective;

            string rel = string.IsNullOrEmpty(def.SettingsFile) ? "options.ini" : def.SettingsFile.Replace('/', '\\');
            string native = Path.Combine(core.Root, rel);
            if (File.Exists(native)) return native;

            try
            {
                Fs.EnsureParent(native);
                Fs.WriteAllTextAtomic(native, "# 由豆姐SuperGTA启动器创建。\r\n");
                return native;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>读这个内核自己的设置文件，每一项连注释一起带出来。</summary>
        public static List<GameOption> Load(AppPaths paths, LauncherPrefs prefs, InstalledCore core, CoreDef def)
        {
            string path = EffectivePath(paths, prefs, core, def);
            if (string.IsNullOrEmpty(path)) return new List<GameOption>();

            List<GameOption> rows = GameSettings.Load(path, def.SettingsEnvPrefix);

            // 整个文件都归一页的（jaxe 的 bindings.ini 全是键位），别让分类器把它们撒到别的页去。
            if (!string.IsNullOrEmpty(def.SettingsPage))
                foreach (GameOption row in rows) row.Page = def.SettingsPage;

            return rows;
        }

        /// <summary>
        /// 写一项。收编后的文件必须**原地覆盖写**：IniFile.Save 走的是「写临时文件再改名」，
        /// 改名会换掉 inode，硬链接就断了，内核会读回自己目录里那份旧文件。
        /// </summary>
        public static void Write(string path, string section, string key, string value)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            IniFile ini = IniFile.Load(path);
            ini.SetLast(string.IsNullOrEmpty(section) ? null : section, key, value ?? string.Empty);
            ini.SaveInPlace();
        }

        /// <summary>
        /// 这个内核现在能不能收编。能收编返回 null，不能就返回原因（给用户看的话）。
        /// 解析完之后用它决定要不要弹「要不要收编」那个框。
        /// </summary>
        public static string WhyNotAdoptable(AppPaths paths, LauncherPrefs prefs, InstalledCore core, CoreDef def)
        {
            if (paths == null || core == null || def == null) return "参数不全。";
            if (string.IsNullOrEmpty(def.SettingsFile))
                return "「" + def.Title + "」没有启动器能替它管的配置文件，不用收编。";
            if (string.IsNullOrEmpty(core.Root) || !Directory.Exists(core.Root))
                return "这个内核还没装好。";
            if (File.Exists(MarkerPath(paths, def.Id)))
                return "已经收编过了。";
            string native = NativePath(core, def);
            if (string.IsNullOrEmpty(native) || !File.Exists(native))
                return "内核目录里没有 " + def.SettingsFile + "，没东西可收编。";
            return null;
        }

        /// <summary>
        /// 收编：备份内核目录里的原件 → 复制进共用目录 → 把原件换成指向共用文件的硬链接。
        /// 全程不删用户数据；原件先备份，链接建失败会原样恢复。
        /// </summary>
        public static string Adopt(AppPaths paths, LauncherPrefs prefs, InstalledCore core, CoreDef def)
        {
            if (paths == null || core == null || def == null) return "参数不全。";
            if (string.IsNullOrEmpty(def.SettingsFile)) return "「" + def.Title + "」没有启动器能替它管的配置文件，不用收编。";
            if (string.IsNullOrEmpty(core.Root) || !Directory.Exists(core.Root)) return "这个内核还没装好。";

            string native = NativePath(core, def);
            string shared = SharedPath(paths, def.Id, def.SettingsFile);
            if (string.IsNullOrEmpty(native) || string.IsNullOrEmpty(shared)) return "路径算不出来。";
            if (!File.Exists(native)) return "内核目录里没有 " + def.SettingsFile + "，没东西可收编。";
            if (File.Exists(MarkerPath(paths, def.Id))) return "已经收编过了。";

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string backupDir = Path.Combine(paths.ExeDir, "backups", "coresettings", def.Id + "-" + stamp);
            string backup = Path.Combine(backupDir, Rel(def.SettingsFile));

            try
            {
                // 1) 先把原件备份下来，出任何岔子都能原样恢复
                Directory.CreateDirectory(Path.GetDirectoryName(backup) ?? backupDir);
                File.Copy(native, backup, true);

                // 2) 复制进共用目录（每个内核一个独立文件）
                Directory.CreateDirectory(Path.GetDirectoryName(shared) ?? SharedDir(paths, def.Id));
                File.Copy(native, shared, true);

                // 3) 原件换成硬链接：内核照旧按原路径读，读到的就是共用目录里那份
                File.Delete(native);
                if (!CreateHardLink(native, shared, IntPtr.Zero))
                {
                    int err = Marshal.GetLastWin32Error();
                    File.Copy(backup, native, true);
                    return "建硬链接失败（错误码 " + err + "），已把原件恢复回去，什么都没改。" +
                           "共用目录和内核目录不在同一个卷上时会出现这种情况。";
                }

                File.WriteAllText(MarkerPath(paths, def.Id),
                    def.SettingsFile + "\r\n" + stamp + "\r\n", new UTF8Encoding(false));
                if (prefs != null) prefs.Set(PrefKey(def.Id), "shared");
                return "已收编：" + def.SettingsFile + " → coresettings\\" + def.Id + "\\" + Rel(def.SettingsFile) +
                       "（原件备份在 backups\\coresettings\\" + def.Id + "-" + stamp + "）";
            }
            catch (Exception ex)
            {
                try { if (!File.Exists(native) && File.Exists(backup)) File.Copy(backup, native, true); }
                catch (Exception) { }
                return "收编失败：" + ex.Message;
            }
        }

        /// <summary>
        /// 退回：把共用目录里那份的内容传回内核目录（独立文件，不再是链接），共用那份改名禁用。
        /// </summary>
        public static string Release(AppPaths paths, LauncherPrefs prefs, InstalledCore core, CoreDef def)
        {
            if (paths == null || core == null || def == null) return "参数不全。";
            if (string.IsNullOrEmpty(def.SettingsFile)) return "这个内核没有收编过。";
            if (!File.Exists(MarkerPath(paths, def.Id))) return "这个内核没有收编过。";

            string native = NativePath(core, def);
            string shared = SharedPath(paths, def.Id, def.SettingsFile);

            try
            {
                if (File.Exists(shared))
                {
                    // 硬链接只是同一个文件的第二个名字：先断掉它，再把内容落成内核目录里的独立文件
                    try { File.Delete(native); } catch (Exception) { }
                    Directory.CreateDirectory(Path.GetDirectoryName(native) ?? core.Root);
                    File.Copy(shared, native, true);

                    // 共用那份禁用掉，留着以后还能看，但启动器不再读它
                    string disabled = shared + ".disabled";
                    if (File.Exists(disabled)) File.Delete(disabled);
                    File.Move(shared, disabled);
                }

                try { File.Delete(MarkerPath(paths, def.Id)); } catch (Exception) { }
                if (prefs != null) prefs.Set(PrefKey(def.Id), "native");
                return "已退回内核自带目录：" + def.SettingsFile + "（共用目录里那份已改名成 .disabled，不再读取）";
            }
            catch (Exception ex)
            {
                return "退回失败：" + ex.Message;
            }
        }

        /// <summary>更新 / 重装之后调用：内核目录里的配置文件被新包冲掉了，收编状态要重新接上。</summary>
        public static string ReAdopt(AppPaths paths, LauncherPrefs prefs, InstalledCore core, CoreDef def)
        {
            if (paths == null || core == null || def == null) return string.Empty;
            if (!File.Exists(MarkerPath(paths, def.Id))) return string.Empty;
            if (string.IsNullOrEmpty(def.SettingsFile)) return string.Empty;

            string native = NativePath(core, def);
            string shared = SharedPath(paths, def.Id, def.SettingsFile);
            if (string.IsNullOrEmpty(native) || string.IsNullOrEmpty(shared)) return string.Empty;

            try
            {
                if (!File.Exists(shared)) return string.Empty;
                if (!File.Exists(native))
                {
                    // 新包没带这份文件：把共用那份接回去
                    Directory.CreateDirectory(Path.GetDirectoryName(native) ?? core.Root);
                    if (!CreateHardLink(native, shared, IntPtr.Zero)) File.Copy(shared, native, true);
                    return "已把共用配置重新接回内核目录。";
                }
                if (SameFile(native, shared)) return string.Empty;

                // 新包覆盖了原件 → 链接断了：把新内容并进共用目录，再重新接上
                File.Copy(native, shared, true);
                File.Delete(native);
                if (!CreateHardLink(native, shared, IntPtr.Zero))
                {
                    File.Copy(shared, native, true);
                    return "配置已更新到共用目录，但硬链接没建起来。";
                }
                return "新包里的 " + def.SettingsFile + " 已并入共用目录并重新接好。";
            }
            catch (Exception ex)
            {
                return "重新接配置失败：" + ex.Message;
            }
        }

        private static bool SameFile(string a, string b)
        {
            try
            {
                var ia = new FileInfo(a);
                var ib = new FileInfo(b);
                return ia.Exists && ib.Exists && ia.Length == ib.Length &&
                       File.GetLastWriteTimeUtc(a) == File.GetLastWriteTimeUtc(b);
            }
            catch (Exception) { return false; }
        }
    }
}
