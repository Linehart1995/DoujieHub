using System;
using System.Drawing;
using System.Windows.Forms;

namespace DoujieHub
{
    /// <summary>
    /// 顶栏右侧的显卡信息块。
    ///
    /// 原来这里只有一行红色型号字（"RX 6900 XT · 16.0 GB"），既没说明这串字是什么，
    /// 也和顶栏其它元素对不上。现在画成一块带厂商色竖条的小卡片：上面是型号，下面一行
    /// 说清显存多大、启动器为什么选这个渠道，鼠标停上去还有完整说明。
    /// </summary>
    internal sealed class GpuChip : Control
    {
        public string Title = "显卡未识别";
        public string Subtitle = "按 NVIDIA 稳定版处理";
        public string Detail = string.Empty;
        public Color Accent = Theme.Dim;

        public GpuChip()
        {
            // SupportsTransparentBackColor is required for BackColor = Transparent; without it
            // WinForms throws "控件不支持透明的背景色" the first time the control is created.
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Default;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.SetupGraphics(g);

            var r = new Rectangle(0, 0, Width, Height);
            Theme.SlatePanel(g, r, Theme.Rgb(0x14171f), Theme.WithAlpha(Accent, 0x66), Theme.Px(2));

            // 厂商色竖条：一眼看出这是哪家的卡
            int barX = Theme.Px(7);
            int barY = Theme.Px(7);
            int barH = Height - Theme.Px(14);
            using (var brush = new SolidBrush(Accent))
            {
                g.FillRectangle(brush, barX, barY, Theme.Px(3), barH);
            }

            int x = barX + Theme.Px(9);
            int w = Width - x - Theme.Px(8);

            Theme.DrawText(g, Title, Theme.UiBold, Theme.Ink,
                new Rectangle(x, Theme.Px(4), w, Theme.Px(18)), ContentAlignment.MiddleLeft, true);
            Theme.DrawText(g, Subtitle, Theme.Tiny, Theme.Dim,
                new Rectangle(x, Theme.Px(21), w, Theme.Px(14)), ContentAlignment.MiddleLeft, true);
        }
    }
}
