using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace DoujieHub
{
    /// <summary>
    /// 界面几何自检：把某一页的控件树走一遍，找出「按钮错位 / 控件互相压住 / 超出父容器 / 文字被裁」
    /// 这四类问题。
    ///
    /// 这是每次改动界面之后都要跑一遍的东西——肉眼翻页很容易漏掉一个按钮比旁边高 2 像素，
    /// 或者某张卡的按钮一行放不下挤到了下一行。自动化之后这些都能一次列出来。
    ///
    /// 用法：LARP_LAUNCHER_AUTOTEST=geom
    /// </summary>
    internal static class UiGeometry
    {
        public sealed class Issue
        {
            public string Page;
            public string Kind;
            public string Detail;

            public override string ToString()
            {
                return "[" + Kind + "] " + Page + "  " + Detail;
            }
        }

        private sealed class Node
        {
            public Control Control;
            public string Path;
            public Rectangle Bounds;   // 相对父容器
        }

        private static bool IsVisible(Control c)
        {
            for (Control cur = c; cur != null; cur = cur.Parent)
            {
                if (!cur.Visible) return false;
            }
            return true;
        }

        private static string Describe(Control c)
        {
            string type = c.GetType().Name;
            string text = c.Text ?? string.Empty;
            text = text.Replace("\r", " ").Replace("\n", " ");
            if (text.Length > 26) text = text.Substring(0, 26) + "…";
            return type + "(" + c.Left + "," + c.Top + " " + c.Width + "x" + c.Height + ")" +
                   (text.Length > 0 ? " \"" + text + "\"" : string.Empty);
        }

        private static string PathOf(Control c, Control stop)
        {
            var parts = new List<string>();
            for (Control cur = c; cur != null && cur != stop; cur = cur.Parent)
                parts.Add(cur.GetType().Name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        private static void Collect(Control parent, Control stop, List<Node> into)
        {
            foreach (Control child in parent.Controls)
            {
                if (!IsVisible(child)) continue;
                if (child.Width <= 0 || child.Height <= 0) continue;
                into.Add(new Node { Control = child, Path = PathOf(child, stop), Bounds = child.Bounds });
                Collect(child, stop, into);
            }
        }

        /// <summary>按钮一行里需要的宽度：图标 + 间距 + 文字 + 左右各 8 像素余量。</summary>
        private static int ButtonNeedWidth(SlateButton b)
        {
            int icon = string.IsNullOrEmpty(b.IconName) ? 0 : Theme.Px(b.IconSize);
            int gap = icon > 0 ? Theme.Px(7) : 0;
            Size text = TextRenderer.MeasureText(b.Text ?? string.Empty, b.Font,
                new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return icon + gap + text.Width + Theme.Px(8) * 2;
        }

        /// <summary>
        /// 标签真正画字的范围。一个 Label 的控件框常常是整行宽，但字只占左边一小段，
        /// 所以拿控件框去判重叠会把「左边标题 + 右边徽标」这种正常排版全报成重叠。
        /// </summary>
        private static Rectangle LabelInk(Label label)
        {
            Size need = TextRenderer.MeasureText(label.Text ?? string.Empty, label.Font,
                new Size(Math.Max(1, label.Width), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            int inkW = Math.Min(label.Width, need.Width);
            int inkH = Math.Min(label.Height, need.Height);

            int x = label.Left;
            switch (label.TextAlign)
            {
                case ContentAlignment.MiddleCenter:
                case ContentAlignment.TopCenter:
                case ContentAlignment.BottomCenter:
                    x = label.Left + (label.Width - inkW) / 2;
                    break;
                case ContentAlignment.MiddleRight:
                case ContentAlignment.TopRight:
                case ContentAlignment.BottomRight:
                    x = label.Right - inkW;
                    break;
            }

            int y = label.Top;
            switch (label.TextAlign)
            {
                case ContentAlignment.MiddleLeft:
                case ContentAlignment.MiddleCenter:
                case ContentAlignment.MiddleRight:
                    y = label.Top + (label.Height - inkH) / 2;
                    break;
                case ContentAlignment.BottomLeft:
                case ContentAlignment.BottomCenter:
                case ContentAlignment.BottomRight:
                    y = label.Bottom - inkH;
                    break;
            }

            return new Rectangle(x, y, inkW, inkH);
        }

        /// <summary>
        /// 参与重叠判定的矩形。Panel / SlateCard 是容器或底板，天然会被别的控件盖在上面，
        /// 不参与；Label 用实际画字范围；其它控件用控件框。
        /// </summary>
        private static bool TryInkRect(Control c, out Rectangle rect)
        {
            if (c is Panel)
            {
                rect = Rectangle.Empty;
                return false;
            }
            Label label = c as Label;
            if (label != null)
            {
                if (string.IsNullOrEmpty(label.Text))
                {
                    rect = Rectangle.Empty;
                    return false;
                }
                rect = LabelInk(label);
                return rect.Width > 0 && rect.Height > 0;
            }
            rect = c.Bounds;
            return true;
        }

        private static void CheckSiblings(Control parent, string page, List<Issue> issues)
        {
            var kids = new List<Control>();
            foreach (Control child in parent.Controls)
            {
                if (!IsVisible(child)) continue;
                if (child.Width <= 0 || child.Height <= 0) continue;
                kids.Add(child);
            }
            if (kids.Count < 2) return;

            // ---- 1. 兄弟控件互相压住
            for (int i = 0; i < kids.Count; i++)
            {
                for (int j = i + 1; j < kids.Count; j++)
                {
                    Rectangle a, b;
                    if (!TryInkRect(kids[i], out a)) continue;
                    if (!TryInkRect(kids[j], out b)) continue;
                    Rectangle inter = Rectangle.Intersect(a, b);
                    if (inter.Width > 2 && inter.Height > 2)
                    {
                        issues.Add(new Issue
                        {
                            Page = page,
                            Kind = "重叠",
                            Detail = Describe(kids[i]) + "  压住  " + Describe(kids[j]) +
                                     "  交集 " + inter.Width + "x" + inter.Height
                        });
                    }
                }
            }

            // ---- 2. 同一行里的按钮必须对齐
            // 一行里可以有不同高度的按钮（次要按钮矮一点），所以比的是垂直中心线，不是顶边。
            var buttons = kids.OfType<SlateButton>().ToList();
            for (int i = 0; i < buttons.Count; i++)
            {
                for (int j = i + 1; j < buttons.Count; j++)
                {
                    SlateButton a = buttons[i];
                    SlateButton b = buttons[j];
                    int overlap = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
                    int minH = Math.Min(a.Height, b.Height);
                    if (overlap <= 0 || minH <= 0 || overlap < minH * 0.5) continue;   // 不在同一行

                    int ca = a.Top + a.Height / 2;
                    int cb = b.Top + b.Height / 2;
                    if (Math.Abs(ca - cb) > 1)
                    {
                        issues.Add(new Issue
                        {
                            Page = page,
                            Kind = "错位",
                            Detail = "同一行两个按钮中心线没对齐（差 " + (ca - cb) + "px）： " +
                                     Describe(a) + "  vs  " + Describe(b)
                        });
                    }
                }
            }

            // ---- 3. 同一行里的按钮不该贴在一起
            for (int i = 0; i < buttons.Count; i++)
            {
                for (int j = 0; j < buttons.Count; j++)
                {
                    if (i == j) continue;
                    SlateButton a = buttons[i];
                    SlateButton b = buttons[j];
                    int overlap = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
                    int minH = Math.Min(a.Height, b.Height);
                    if (overlap <= 0 || minH <= 0 || overlap < minH * 0.5) continue;
                    if (b.Left < a.Left) continue;                       // 只看右边那个
                    int gap = b.Left - a.Right;
                    if (gap >= 0 && gap < 3)
                    {
                        issues.Add(new Issue
                        {
                            Page = page,
                            Kind = "贴边",
                            Detail = "同一行两个按钮几乎贴在一起（间距 " + gap + "px）： " +
                                     Describe(a) + "  →  " + Describe(b)
                        });
                    }
                }
            }

            // ---- 4. 按钮文字被裁
            foreach (SlateButton b in buttons)
            {
                int need = ButtonNeedWidth(b);
                if (need > b.Width + 1)
                {
                    issues.Add(new Issue
                    {
                        Page = page,
                        Kind = "文字被裁",
                        Detail = "按钮需要 " + need + "px，实际只有 " + b.Width + "px： " + Describe(b)
                    });
                }
            }

            // ---- 5. 超出父容器
            bool scrollParent = parent is Panel p && p.AutoScroll;
            foreach (Control child in kids)
            {
                if (child.Left < -1)
                    issues.Add(new Issue { Page = page, Kind = "越界", Detail = "左边超出父容器： " + Describe(child) });
                if (child.Top < -1 && !scrollParent)
                    issues.Add(new Issue { Page = page, Kind = "越界", Detail = "上边超出父容器： " + Describe(child) });
                if (child.Right > parent.ClientSize.Width + 1)
                    issues.Add(new Issue
                    {
                        Page = page,
                        Kind = "越界",
                        Detail = "右边超出父容器（父宽 " + parent.ClientSize.Width + "）： " + Describe(child)
                    });
                if (!scrollParent && child.Bottom > parent.ClientSize.Height + 1)
                    issues.Add(new Issue
                    {
                        Page = page,
                        Kind = "越界",
                        Detail = "下边超出父容器（父高 " + parent.ClientSize.Height + "）： " + Describe(child)
                    });
            }

            // ---- 6. 标签文字被裁 / 留白过多
            foreach (Label label in kids.OfType<Label>())
            {
                if (string.IsNullOrEmpty(label.Text)) continue;
                Size need = TextRenderer.MeasureText(label.Text, label.Font,
                    new Size(label.Width, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                if (need.Height > label.Height + 2)
                {
                    issues.Add(new Issue
                    {
                        Page = page,
                        Kind = "文字被裁",
                        Detail = "标签需要高 " + need.Height + "px，实际 " + label.Height + "px： " + Describe(label)
                    });
                }
                else if (label.Height > need.Height + Theme.Px(40))
                {
                    // 标签框比文字高出一大截：要么文字改了没重新 Measure，要么被别的控件占掉了位置。
                    issues.Add(new Issue
                    {
                        Page = page,
                        Kind = "留白过多",
                        Detail = "标签框高 " + label.Height + "px，文字只要 " + need.Height + "px： " + Describe(label)
                    });
                }
            }
        }

        /// <summary>把一棵控件树整个走一遍，返回发现的问题。</summary>
        public static List<Issue> Analyze(string page, Control root)
        {
            var issues = new List<Issue>();
            if (root == null) return issues;
            CheckSiblings(root, page, issues);
            var all = new List<Node>();
            Collect(root, null, all);
            foreach (Node n in all)
            {
                if (n.Control.Controls.Count > 1) CheckSiblings(n.Control, page, issues);
            }
            return issues;
        }

        public static string Report(string page, List<Issue> issues)
        {
            var sb = new StringBuilder();
            sb.AppendLine("== " + page + " ==");
            if (issues.Count == 0)
            {
                sb.AppendLine("   （无问题）");
                return sb.ToString();
            }
            foreach (Issue i in issues) sb.AppendLine("   " + i.ToString());
            return sb.ToString();
        }
    }
}
