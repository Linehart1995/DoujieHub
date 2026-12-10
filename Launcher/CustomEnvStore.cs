using System;
using System.IO;
using System.Text;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 自定义 LARP_* 变量的真实存放处。
    ///
    /// DoujieHub.Core 的 LauncherSettings 是按行写的 ini：值里一旦带换行，Save 会把它拆成两行，
    /// 再 Load 回来只剩第一行。也就是说「每行一条 KEY=VALUE」的多变量覆盖在 launcher.ini 里
    /// 根本存不住 —— 只有第一条能活到下次启动。这里单独放一份原文，启动时再整份塞回内存里的
    /// Settings，Planner.BuildPlay 就能按 '\n' 拆出全部变量。
    /// </summary>
    internal static class CustomEnvStore
    {
        public static string PathFor(AppPaths paths)
        {
            return Path.Combine(paths.StateRoot, "custom-env.txt");
        }

        /// <summary>启动时调一次：把完整文本放回内存里的 Settings（并把旧的单行值迁过来）。</summary>
        public static void Adopt(AppPaths paths, LauncherSettings settings)
        {
            if (paths == null || settings == null) return;
            string path = PathFor(paths);
            string text = null;
            try
            {
                if (File.Exists(path)) text = File.ReadAllText(path, Encoding.UTF8);
            }
            catch (Exception) { }

            if (text == null)
            {
                // 还没有独立文件：把 launcher.ini 里遗留的那一条迁过来。
                string legacy = settings.Get("custom_env");
                if (string.IsNullOrEmpty(legacy)) return;
                text = legacy;
                try { Write(path, text); } catch (Exception) { }
            }

            text = text.Replace("\r\n", "\n").Replace("\r", "\n").Trim('\n');
            if (string.IsNullOrEmpty(text)) settings.Clear("custom_env");
            else settings.Set("custom_env", text);
        }

        /// <summary>写盘并同步内存。传空串就是清空。</summary>
        public static void Save(AppPaths paths, LauncherSettings settings, string text)
        {
            if (paths == null || settings == null) return;
            text = (text ?? string.Empty).Replace("\r\n", "\n").Replace("\r", "\n").Trim('\n');

            if (string.IsNullOrEmpty(text)) settings.Clear("custom_env");
            else settings.Set("custom_env", text);

            try { Write(PathFor(paths), text); }
            catch (Exception)
            {
                // 写不进去也不能打断保存流程；内存里的值这次启动仍然有效。
            }
        }

        private static void Write(string path, string text)
        {
            Fs.EnsureParent(path);
            Fs.WriteAllTextAtomic(path, text ?? string.Empty);
        }
    }
}
