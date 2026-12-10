using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DoujieHub
{
    /// <summary>
    /// Loads the launcher's own multi-frame icon. The window icon is set explicitly (instead of relying
    /// on the exe's default resource) so the taskbar and the desktop shortcut always render the same,
    /// crisp image at 16/20/24/32 px.
    /// </summary>
    internal static class AppIcon
    {
        private static Icon _icon;
        private static MemoryStream _backing;

        public static Icon Load()
        {
            if (_icon != null) return _icon;

            // 1) embedded copy of app.ico (preferred: all frames available)
            try
            {
                Stream stream = typeof(AppIcon).Assembly.GetManifestResourceStream("DoujieHub.app.ico");
                if (stream != null)
                {
                    using (stream)
                    {
                        var buffer = new byte[stream.Length];
                        int read = 0;
                        while (read < buffer.Length)
                        {
                            int got = stream.Read(buffer, read, buffer.Length - read);
                            if (got <= 0) break;
                            read += got;
                        }
                        if (read == buffer.Length)
                        {
                            _backing = new MemoryStream(buffer, false);
                            _icon = new Icon(_backing);
                            return _icon;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // fall through to the exe resource
            }

            // 2) the executable's own icon group
            try
            {
                string exe = Application.ExecutablePath;
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                {
                    _icon = Icon.ExtractAssociatedIcon(exe);
                    if (_icon != null) return _icon;
                }
            }
            catch (Exception)
            {
                // fall through
            }

            return null;
        }
    }
}
