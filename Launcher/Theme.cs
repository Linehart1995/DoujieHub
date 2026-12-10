using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DoujieHub
{
    /// <summary>
    /// Tactical Slate palette and metrics, matched to the ReVIctory-ZH launcher:
    /// near-black slate surfaces, 1px hairlines, a disciplined amber accent, 2px radii.
    /// </summary>
    internal static class Theme
    {
        public static float Scale = 1f;

        /// <summary>Width every card is built with; kept in sync with the stage by MainWindow.</summary>
        public static int CardWidth = 0;

        // ---- surfaces
        public static readonly Color Night = Rgb(0x0a0710);
        public static readonly Color Stage = Rgb(0x0d0a14);
        public static readonly Color Field = Rgb(0x100c19);
        public static readonly Color Panel = Rgb(0x150f1f);
        public static readonly Color PanelHover = Rgb(0x1d1529);
        public static readonly Color Raised = Rgb(0x191224);

        // ---- lines
        public static readonly Color Hairline = Rgb(0x271f33);
        public static readonly Color HairlineSoft = Rgb(0x1f182a);
        public static readonly Color BorderCrisp = Rgb(0x372b47);
        public static readonly Color BorderHot = Rgb(0x5a4672);
        public static readonly Color WindowBorder = Rgb(0x2e2438);

        // ---- text
        public static readonly Color Ink = Rgb(0xf4f0f8);
        public static readonly Color Subtext = Rgb(0xbdb3c9);
        public static readonly Color Dim = Rgb(0x8a7f9c);
        public static readonly Color Faint = Rgb(0x625873);
        public static readonly Color InkDark = Rgb(0x0a0710);

        // ---- accents
        public static readonly Color Accent = Rgb(0xff5e8a);
        public static readonly Color AccentHot = Rgb(0xff8aa8);
        public static readonly Color Good = Rgb(0x4bc27b);
        public static readonly Color Amber = Rgb(0xffa63a);
        public static readonly Color Danger = Rgb(0xe05b66);
        public static readonly Color CloseHot = Rgb(0xb8323c);

        // ---- vendors
        public static readonly Color AmdRed = Rgb(0xe35461);
        public static readonly Color NvidiaGreen = Rgb(0x5cc96e);
        public static readonly Color IntelBlue = Rgb(0x5ca8f0);

        public static Color Rgb(uint v)
        {
            return Color.FromArgb((int)((v >> 16) & 0xff), (int)((v >> 8) & 0xff), (int)(v & 0xff));
        }

        public static Color WithAlpha(Color c, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static int Px(int v)
        {
            return (int)Math.Round(v * Scale);
        }

        public static Size Px(int w, int h)
        {
            return new Size(Px(w), Px(h));
        }

        // ---- fonts (pixel sized so they follow the DPI scale exactly)
        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>();

        public static Font Font(float px, FontStyle style = FontStyle.Regular, string family = "Microsoft YaHei UI")
        {
            string key = family + "|" + px.ToString("0.##") + "|" + (int)style;
            if (!FontCache.TryGetValue(key, out Font font))
            {
                font = new Font(family, px * Scale, style, GraphicsUnit.Pixel);
                FontCache[key] = font;
            }
            return font;
        }

        public static Font Ui => Font(13f);
        public static Font UiBold => Font(13f, FontStyle.Bold);
        public static Font Small => Font(11.5f);
        public static Font Tiny => Font(10.5f);
        public static Font TinyBold => Font(10.5f, FontStyle.Bold);
        public static Font Section => Font(11f, FontStyle.Bold);
        public static Font Title => Font(18f, FontStyle.Bold);
        public static Font Big => Font(22f, FontStyle.Bold);
        public static Font Mono(float px = 12f) => Font(px, FontStyle.Regular, "Consolas");

        // ---- drawing helpers

        public static GraphicsPath RoundedPath(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0 || r.Width <= 0 || r.Height <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRounded(Graphics g, Rectangle r, int radius, Color fill)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var brush = new SolidBrush(fill))
            using (GraphicsPath path = RoundedPath(r, radius))
            {
                g.FillPath(brush, path);
            }
        }

        public static void StrokeRounded(Graphics g, Rectangle r, int radius, Color border, float width = 1f)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            var inset = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            using (var pen = new Pen(border, width))
            using (GraphicsPath path = RoundedPath(Rectangle.Round(inset), radius))
            {
                g.DrawPath(pen, path);
            }
        }

        public static void SlatePanel(Graphics g, Rectangle r, Color fill, Color border, int radius = 2)
        {
            FillRounded(g, r, radius, fill);
            StrokeRounded(g, r, radius, border);
        }

        public static void SetupGraphics(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        /// <summary>Height a wrapped block of text needs at the given width.</summary>
        public static int MeasureHeight(string text, Font font, int width)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            Size size = TextRenderer.MeasureText(text, font, new Size(Math.Max(40, width), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return size.Height;
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, Rectangle bounds,
            ContentAlignment align = ContentAlignment.MiddleLeft, bool ellipsis = false)
        {
            TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            switch (align)
            {
                case ContentAlignment.MiddleCenter: flags |= TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter; break;
                case ContentAlignment.MiddleRight: flags |= TextFormatFlags.Right | TextFormatFlags.VerticalCenter; break;
                case ContentAlignment.TopLeft: flags |= TextFormatFlags.Left | TextFormatFlags.Top; break;
                case ContentAlignment.TopCenter: flags |= TextFormatFlags.HorizontalCenter | TextFormatFlags.Top; break;
                default: flags |= TextFormatFlags.Left | TextFormatFlags.VerticalCenter; break;
            }
            if (ellipsis) flags |= TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, text, font, bounds, color, flags);
        }

        /// <summary>Vendor colour used for the GPU dot and channel accents.</summary>
        public static Color VendorColor(DoujieHub.Core.GpuVendor vendor)
        {
            switch (vendor)
            {
                case DoujieHub.Core.GpuVendor.Amd: return AmdRed;
                case DoujieHub.Core.GpuVendor.Nvidia: return NvidiaGreen;
                case DoujieHub.Core.GpuVendor.Intel: return IntelBlue;
                default: return Dim;
            }
        }
    }
}
