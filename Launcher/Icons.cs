using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DoujieHub
{
    /// <summary>Vector glyphs drawn in a 24x24 design space, so every icon stays crisp at any size.</summary>
    internal static class Icons
    {
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>();

        public static Bitmap Bitmap(string name, int size, Color color, float stroke = 1.7f)
        {
            string key = name + "|" + size + "|" + color.ToArgb() + "|" + stroke.ToString("0.0");
            if (Cache.TryGetValue(key, out Bitmap bitmap)) return bitmap;
            bitmap = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                Draw(g, name, new Rectangle(0, 0, size, size), color, stroke);
            }
            Cache[key] = bitmap;
            return bitmap;
        }

        public static void Draw(Graphics g, string name, Rectangle r, Color color, float stroke = 1.7f)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            GraphicsState state = g.Save();
            float size = Math.Min(r.Width, r.Height);
            g.TranslateTransform(r.X + (r.Width - size) / 2f, r.Y + (r.Height - size) / 2f);
            g.ScaleTransform(size / 24f, size / 24f);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var brush = new SolidBrush(color))
            {
                switch (name)
                {
                    case "play":
                        g.FillPolygon(brush, new[] { new PointF(8, 5.2f), new PointF(8, 18.8f), new PointF(19, 12) });
                        break;

                    case "flame":
                        using (var path = new GraphicsPath())
                        {
                            path.StartFigure();
                            path.AddBezier(12f, 2.5f, 13f, 6f, 19f, 8f, 18.5f, 13f);
                            path.AddBezier(18.5f, 13f, 18.5f, 19.5f, 5.5f, 19.5f, 5.5f, 13f);
                            path.AddBezier(5.5f, 13f, 5.5f, 8f, 11f, 6f, 12f, 2.5f);
                            path.CloseFigure();
                            g.FillPath(brush, path);
                        }
                        break;

                    case "refresh":
                        g.DrawArc(pen, 4.5f, 4.5f, 15f, 15f, 40, 280);
                        g.DrawLines(pen, new[] { new PointF(19.5f, 4.5f), new PointF(19.5f, 9.5f), new PointF(14.5f, 9.5f) });
                        break;

                    case "gear":
                        g.DrawEllipse(pen, 6f, 6f, 12f, 12f);
                        g.FillEllipse(brush, 9.8f, 9.8f, 4.4f, 4.4f);
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4.0;
                            g.DrawLine(pen,
                                12f + (float)Math.Cos(a) * 7.2f, 12f + (float)Math.Sin(a) * 7.2f,
                                12f + (float)Math.Cos(a) * 9.8f, 12f + (float)Math.Sin(a) * 9.8f);
                        }
                        break;

                    case "layers":
                        g.DrawPolygon(pen, new[] { new PointF(12, 4), new PointF(21, 9), new PointF(12, 14), new PointF(3, 9) });
                        g.DrawLines(pen, new[] { new PointF(3, 12.6f), new PointF(12, 17.6f), new PointF(21, 12.6f) });
                        g.DrawLines(pen, new[] { new PointF(3, 16.2f), new PointF(12, 21.2f), new PointF(21, 16.2f) });
                        break;

                    case "download":
                        g.DrawLine(pen, 12f, 4f, 12f, 15f);
                        g.DrawLines(pen, new[] { new PointF(7.5f, 10.8f), new PointF(12, 15.4f), new PointF(16.5f, 10.8f) });
                        g.DrawLine(pen, 5f, 19.5f, 19f, 19.5f);
                        break;

                    case "terminal":
                        g.DrawPath(pen, Theme.RoundedPath(new Rectangle(3, 5, 18, 14), 2));
                        g.DrawLines(pen, new[] { new PointF(7, 9.5f), new PointF(10.5f, 12), new PointF(7, 14.5f) });
                        g.DrawLine(pen, 12.5f, 15f, 17f, 15f);
                        break;

                    case "info":
                        g.DrawEllipse(pen, 3.5f, 3.5f, 17f, 17f);
                        g.FillEllipse(brush, 11f, 7f, 2f, 2f);
                        g.DrawLine(pen, 12f, 11f, 12f, 16.5f);
                        break;

                    case "folder":
                        g.DrawLines(pen, new[]
                        {
                            new PointF(3, 19), new PointF(3, 7), new PointF(9, 7), new PointF(11, 9),
                            new PointF(21, 9), new PointF(21, 19), new PointF(3, 19)
                        });
                        break;

                    case "check":
                        g.DrawLines(pen, new[] { new PointF(5, 12.5f), new PointF(10, 17.5f), new PointF(19, 7) });
                        break;

                    case "chevron-down":
                        g.DrawLines(pen, new[] { new PointF(6, 9.5f), new PointF(12, 15.5f), new PointF(18, 9.5f) });
                        break;

                    case "chevron-right":
                        g.DrawLines(pen, new[] { new PointF(9.5f, 6), new PointF(15.5f, 12), new PointF(9.5f, 18) });
                        break;

                    case "gpu":
                        g.DrawPath(pen, Theme.RoundedPath(new Rectangle(5, 5, 14, 14), 2));
                        g.FillRectangle(brush, 9f, 9f, 6f, 6f);
                        for (int i = 0; i < 3; i++)
                        {
                            float o = 8f + i * 4f;
                            g.DrawLine(pen, o, 2f, o, 5f);
                            g.DrawLine(pen, o, 19f, o, 22f);
                            g.DrawLine(pen, 2f, o, 5f, o);
                            g.DrawLine(pen, 19f, o, 22f, o);
                        }
                        break;

                    case "swap":
                        g.DrawLine(pen, 4f, 9f, 19f, 9f);
                        g.DrawLines(pen, new[] { new PointF(15.5f, 5.5f), new PointF(19f, 9f), new PointF(15.5f, 12.5f) });
                        g.DrawLine(pen, 20f, 15f, 5f, 15f);
                        g.DrawLines(pen, new[] { new PointF(8.5f, 11.5f), new PointF(5f, 15f), new PointF(8.5f, 18.5f) });
                        break;

                    case "trash":
                        g.DrawLine(pen, 4f, 7f, 20f, 7f);
                        g.DrawLines(pen, new[] { new PointF(9, 7), new PointF(9, 4.5f), new PointF(15, 4.5f), new PointF(15, 7) });
                        g.DrawLines(pen, new[] { new PointF(6, 7), new PointF(6, 20), new PointF(18, 20), new PointF(18, 7) });
                        g.DrawLine(pen, 10f, 11f, 10f, 17f);
                        g.DrawLine(pen, 14f, 11f, 14f, 17f);
                        break;

                    case "plus":
                        g.DrawLine(pen, 12f, 5f, 12f, 19f);
                        g.DrawLine(pen, 5f, 12f, 19f, 12f);
                        break;

                    case "edit":
                        g.DrawLines(pen, new[]
                        {
                            new PointF(5, 19), new PointF(6.5f, 14.5f), new PointF(16, 5),
                            new PointF(19, 8), new PointF(9.5f, 17.5f), new PointF(5, 19)
                        });
                        g.DrawLine(pen, 14f, 7f, 17f, 10f);
                        break;

                    case "close":
                        g.DrawLine(pen, 6f, 6f, 18f, 18f);
                        g.DrawLine(pen, 18f, 6f, 6f, 18f);
                        break;

                    case "minimize":
                        g.DrawLine(pen, 6f, 12f, 18f, 12f);
                        break;

                    case "maximize":
                        g.DrawRectangle(pen, 6f, 6f, 12f, 12f);
                        break;

                    case "warn":
                        g.DrawPolygon(pen, new[] { new PointF(12, 4), new PointF(21, 19), new PointF(3, 19) });
                        g.DrawLine(pen, 12f, 10f, 12f, 14.5f);
                        g.FillEllipse(brush, 11.2f, 16.2f, 1.6f, 1.6f);
                        break;

                    case "search":
                        g.DrawEllipse(pen, 4.5f, 4.5f, 12f, 12f);
                        g.DrawLine(pen, 15f, 15f, 20f, 20f);
                        break;

                    case "list":
                        for (int i = 0; i < 3; i++)
                        {
                            float y = 7f + i * 5f;
                            g.FillEllipse(brush, 4.2f, y - 1.1f, 2.2f, 2.2f);
                            g.DrawLine(pen, 9f, y, 19f, y);
                        }
                        break;

                    case "clock":
                        g.DrawEllipse(pen, 3.5f, 3.5f, 17f, 17f);
                        g.DrawLines(pen, new[] { new PointF(12, 7), new PointF(12, 12), new PointF(16, 14) });
                        break;

                    case "external":
                        g.DrawLines(pen, new[]
                        {
                            new PointF(11, 5), new PointF(5, 5), new PointF(5, 19),
                            new PointF(19, 19), new PointF(19, 13)
                        });
                        g.DrawLine(pen, 13f, 11f, 20f, 4f);
                        g.DrawLines(pen, new[] { new PointF(15, 4), new PointF(20, 4), new PointF(20, 9) });
                        break;

                    case "book":
                        g.DrawLines(pen, new[]
                        {
                            new PointF(4, 5), new PointF(12, 7), new PointF(20, 5), new PointF(20, 19),
                            new PointF(12, 21), new PointF(4, 19), new PointF(4, 5)
                        });
                        g.DrawLine(pen, 12f, 7f, 12f, 21f);
                        break;

                    case "memory":
                        g.DrawPath(pen, Theme.RoundedPath(new Rectangle(3, 7, 18, 9), 2));
                        g.DrawLine(pen, 7f, 16f, 7f, 19f);
                        g.DrawLine(pen, 12f, 16f, 12f, 19f);
                        g.DrawLine(pen, 17f, 16f, 17f, 19f);
                        break;

                    case "volume":
                        g.DrawLines(pen, new[]
                        {
                            new PointF(4, 9.5f), new PointF(8, 9.5f), new PointF(12.5f, 5.5f),
                            new PointF(12.5f, 18.5f), new PointF(8, 14.5f), new PointF(4, 14.5f), new PointF(4, 9.5f)
                        });
                        g.DrawArc(pen, 11f, 8.5f, 7f, 7f, -50, 100);
                        g.DrawArc(pen, 9.5f, 5.5f, 12f, 13f, -48, 96);
                        break;

                    case "save":
                        g.DrawLines(pen, new[]
                        {
                            new PointF(5, 4), new PointF(16, 4), new PointF(20, 8),
                            new PointF(20, 20), new PointF(5, 20), new PointF(5, 4)
                        });
                        g.DrawRectangle(pen, 8f, 4f, 7f, 5f);
                        g.DrawLine(pen, 8f, 20f, 8f, 14f);
                        g.DrawLine(pen, 8f, 14f, 16f, 14f);
                        g.DrawLine(pen, 16f, 14f, 16f, 20f);
                        break;

                    default:
                        g.DrawEllipse(pen, 5f, 5f, 14f, 14f);
                        break;
                }
            }
            g.Restore(state);
        }
    }
}
