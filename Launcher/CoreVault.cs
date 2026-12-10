namespace DoujieHub
{
    /// <summary>字节数格式化。原来的「内核库」已经并进配置档页，这里只剩这个还在用。</summary>
    internal static class CoreVault
    {
        public static string Fmt(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024.0).ToString("0.0") + " MB";
            return (bytes / 1024.0 / 1024.0 / 1024.0).ToString("0.00") + " GB";
        }
    }
}
