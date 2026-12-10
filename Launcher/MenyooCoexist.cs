using System;
using System.Collections.Generic;
using System.IO;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// Menyoo v3.3.5 起支持「通用多启动器 + Mod 菜单共存」：
    /// 把 dxgi.dll 改名成 MenyooDX12.dll 放进任意 DX12 运行器的 mods\ 目录（或用 DLL 注入器加载），
    /// Menyoo 会通过 PE IAT + 动态查找自己挂上 DXGI，不再抢占主 dxgi.dll 位置，
    /// 于是可以和别的修改器（这里主要是 LARP / jaxe / ReVIctory 这类本身就用 dxgi.dll 的运行时）同时存在。
    ///
    /// 它会在 DLL 旁边或父目录找 menyooStuff\。
    /// 官方安装脚本还会把已有的 dxgi.dll 类 mod 串成 dxgi_chain.dll —— 那一段是安装脚本做的，
    /// 启动器这里不碰，避免改坏别的 mod。
    /// </summary>
    internal static class MenyooCoexist
    {
        public const string DllName = "MenyooDX12.dll";
        public const string PrefKey = "menyoo_coexist";

        public static bool On(LauncherPrefs prefs)
        {
            return prefs != null && prefs.GetBool(PrefKey, false);
        }

        public static void Set(LauncherPrefs prefs, bool on)
        {
            if (prefs == null) return;
            prefs.SetBool(PrefKey, on);
        }

        /// <summary>mods\ 目录：放在游戏实际读取的那个 bin 下面。</summary>
        public static string ModsDir(AppPaths paths)
        {
            return Path.Combine(paths.BinDir, "mods");
        }

        public static string DllPath(AppPaths paths)
        {
            return Path.Combine(ModsDir(paths), DllName);
        }

        /// <summary>当前是否真的处于共存模式（看文件在不在，不看开关）。</summary>
        public static bool Installed(AppPaths paths)
        {
            return File.Exists(DllPath(paths));
        }

        /// <summary>游戏实际读的那个 dxgi.dll（已经打过汉化补丁的那份）。</summary>
        public static string LiveDll(AppPaths paths)
        {
            string p = Path.Combine(paths.BinDir, "dxgi.dll");
            return File.Exists(p) ? p : null;
        }

        /// <summary>
        /// 打开共存：把当前 dxgi.dll 复制成 mods\MenyooDX12.dll，并把 menyooStuff 复制到它旁边。
        /// 注意：共存模式下主 dxgi.dll 要留给别的运行时，所以打开后会提示把主 dxgi.dll 移走。
        /// </summary>
        public static string Enable(AppPaths paths, Action<string> log)
        {
            var lines = new List<string>();
            string live = LiveDll(paths);
            if (live == null) return "找不到 " + Path.Combine(paths.BinDir, "dxgi.dll") + "，先装好 Menyoo。";

            string mods = ModsDir(paths);
            Fs.EnsureDir(mods);

            string dll = DllPath(paths);
            try { File.Copy(live, dll, true); }
            catch (Exception ex) { return "复制 MenyooDX12.dll 失败：" + ex.Message; }
            lines.Add("已放 " + dll);

            // menyooStuff：优先从游戏目录那份复制（那是真正在用的，含汉化后的语言包）
            string srcStuff = Path.Combine(paths.BinDir, "menyooStuff");
            string dstStuff = Path.Combine(mods, "menyooStuff");
            if (Directory.Exists(srcStuff))
            {
                try
                {
                    if (Directory.Exists(dstStuff)) Fs.DeleteDirectory(dstStuff);
                    Fs.CopyDirectory(srcStuff, dstStuff, true);
                    lines.Add("已放 " + dstStuff + "（和主目录那份一致，含汉化）");
                }
                catch (Exception ex) { lines.Add("menyooStuff 复制失败：" + ex.Message); }
            }
            else
            {
                lines.Add("没找到 " + srcStuff + "，Menyoo 启动时会去父目录找。");
            }

            lines.Add("");
            lines.Add("接下来要做的事：");
            lines.Add("• 把 " + Path.Combine(paths.BinDir, "dxgi.dll") + " 改名成 dxgi_chain.dll");
            lines.Add("  （LARP / jaxe / ReVIctory 这类运行时就是靠这个文件接管 DXGI 的）");
            lines.Add("• 之后 Menyoo 从 mods\\ 挂载，两个修改器各自独立呼出。");
            lines.Add("• 想还原就用下面的「关掉共存」，它会把 dxgi_chain.dll 改回 dxgi.dll。");

            if (log != null) foreach (string l in lines) log(l);
            return string.Join("\r\n", lines.ToArray());
        }

        /// <summary>关掉共存：删掉 mods\MenyooDX12.dll，并把 dxgi_chain.dll 改回 dxgi.dll。</summary>
        public static string Disable(AppPaths paths, Action<string> log)
        {
            var lines = new List<string>();
            string dll = DllPath(paths);
            if (File.Exists(dll))
            {
                try { File.Delete(dll); lines.Add("已删 " + dll); }
                catch (Exception ex) { lines.Add("删除失败：" + ex.Message); }
            }

            string modsStuff = Path.Combine(ModsDir(paths), "menyooStuff");
            if (Directory.Exists(modsStuff))
            {
                try { Fs.DeleteDirectory(modsStuff); lines.Add("已删 " + modsStuff); }
                catch (Exception ex) { lines.Add("删除失败：" + ex.Message); }
            }

            string chain = Path.Combine(paths.BinDir, "dxgi_chain.dll");
            string main = Path.Combine(paths.BinDir, "dxgi.dll");
            if (File.Exists(chain))
            {
                if (File.Exists(main))
                {
                    lines.Add("注意：" + main + " 已经存在，dxgi_chain.dll 没动，请自己确认要用哪一份。");
                }
                else
                {
                    try { File.Move(chain, main); lines.Add("已把 dxgi_chain.dll 改回 dxgi.dll"); }
                    catch (Exception ex) { lines.Add("改名失败：" + ex.Message); }
                }
            }

            if (lines.Count == 0) lines.Add("本来就没开共存，什么都不用做。");
            if (log != null) foreach (string l in lines) log(l);
            return string.Join("\r\n", lines.ToArray());
        }

        /// <summary>状态描述，给界面用。</summary>
        public static string Describe(AppPaths paths, LauncherPrefs prefs)
        {
            bool on = On(prefs);
            bool has = Installed(paths);
            string dll = DllPath(paths);
            string chain = Path.Combine(paths.BinDir, "dxgi_chain.dll");

            if (on && has)
                return "共存模式：已开。Menyoo 从 " + dll + " 挂载。";
            if (on && !has)
                return "共存模式：开关是开的，但 " + dll + " 不在。点「打开共存」重新放一次。";
            if (!on && has)
                return "共存模式：开关是关的，但 " + dll + " 还在。点「关掉共存」清掉。";
            if (File.Exists(chain))
                return "共存模式：关。检测到 " + chain + "（主 dxgi.dll 被串走了），点「关掉共存」可以改回来。";
            return "共存模式：关。Menyoo 走主 dxgi.dll，和别的运行时抢同一个位置。";
        }
    }
}
