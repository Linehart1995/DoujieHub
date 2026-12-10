using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DoujieHub
{
    internal enum ButtonKind
    {
        Primary,
        Secondary,
        Ghost,
        Danger
    }

    /// <summary>Flat slate button with an optional vector icon.</summary>
    internal sealed class SlateButton : Control
    {
        public ButtonKind Kind = ButtonKind.Secondary;
        public string IconName;
        public int IconSize = 16;

        private bool _hover;
        private bool _down;

        public SlateButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = Theme.Ui;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _down = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _down = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _down = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.SetupGraphics(g);
            var r = new Rectangle(0, 0, Width, Height);

            Color fill;
            Color border;
            Color fg;
            if (!Enabled)
            {
                fill = Theme.Rgb(0x0d0f14);
                border = Theme.HairlineSoft;
                fg = Theme.Faint;
            }
            else
            {
                switch (Kind)
                {
                    case ButtonKind.Primary:
                        fill = _down ? Theme.Mix(Theme.Accent, Theme.AccentHot, 0.35f) : (_hover ? Theme.AccentHot : Theme.Accent);
                        border = fill;
                        fg = Theme.InkDark;
                        break;
                    case ButtonKind.Danger:
                        fill = Theme.WithAlpha(Theme.Danger, _hover ? 0x38 : 0x1c);
                        border = Theme.Danger;
                        fg = Theme.Danger;
                        break;
                    case ButtonKind.Secondary:
                        fill = Theme.WithAlpha(Theme.Accent, _hover ? 0x2e : 0x1c);
                        border = Theme.Accent;
                        fg = Theme.Accent;
                        break;
                    default:
                        fill = _hover ? Theme.PanelHover : Theme.Panel;
                        border = _hover ? Theme.BorderHot : Theme.BorderCrisp;
                        fg = _hover ? Color.White : Theme.Subtext;
                        break;
                }
            }

            Theme.SlatePanel(g, r, fill, border, Theme.Px(2));

            int icon = string.IsNullOrEmpty(IconName) ? 0 : Theme.Px(IconSize);
            int gap = icon > 0 ? Theme.Px(7) : 0;
            Size textSize = TextRenderer.MeasureText(Text ?? string.Empty, Font, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            int total = icon + gap + textSize.Width;
            int x = (Width - total) / 2;
            if (x < Theme.Px(8)) x = Theme.Px(8);
            int cy = Height / 2;

            if (icon > 0)
            {
                Icons.Draw(g, IconName, new Rectangle(x, cy - icon / 2, icon, icon), fg, 1.9f);
                x += icon + gap;
            }
            Theme.DrawText(g, Text ?? string.Empty, Font, fg,
                new Rectangle(x, 0, Math.Max(10, Width - x - Theme.Px(6)), Height), ContentAlignment.MiddleLeft, true);
        }
    }

    /// <summary>Dark dropdown with an amber-bordered popup list.</summary>
    internal sealed class SlateCombo : Control
    {
        private readonly List<string> _items = new List<string>();
        private int _selectedIndex = -1;
        private bool _hover;
        private bool _open;
        private ComboPopup _popup;

        public event EventHandler SelectedIndexChanged;

        public SlateCombo()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = Theme.Ui;
        }

        public IList<string> Items => _items;

        public int SelectedIndex
        {
            get => _selectedIndex;
            set
            {
                int clamped = value;
                if (clamped < -1) clamped = -1;
                if (clamped >= _items.Count) clamped = _items.Count - 1;
                if (clamped == _selectedIndex) return;
                _selectedIndex = clamped;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public string SelectedItem => _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;

        public void SetItems(IEnumerable<string> items, int selected)
        {
            _items.Clear();
            if (items != null) _items.AddRange(items);
            _selectedIndex = -1;
            SelectedIndex = selected;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            ShowPopup();
        }

        private void ShowPopup()
        {
            if (_popup != null)
            {
                _popup.Close();
                _popup = null;
            }
            _open = true;
            Invalidate();
            _popup = new ComboPopup(this);
            _popup.Closed += (s, e) =>
            {
                _open = false;
                _popup = null;
                Invalidate();
            };
            _popup.Show(FindForm());
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.SetupGraphics(g);
            var r = new Rectangle(0, 0, Width, Height);

            Color border = !Enabled ? Theme.HairlineSoft : (_open ? Theme.Accent : (_hover ? Theme.BorderHot : Theme.BorderCrisp));
            Theme.SlatePanel(g, r, Theme.Field, border, Theme.Px(2));

            string text = Loc.T(SelectedItem ?? string.Empty);
            Theme.DrawText(g, text, Font, Enabled ? Theme.Ink : Theme.Faint,
                new Rectangle(Theme.Px(10), 0, Width - Theme.Px(34), Height), ContentAlignment.MiddleLeft, true);

            int icon = Theme.Px(14);
            Icons.Draw(g, "chevron-down", new Rectangle(Width - Theme.Px(24), Height / 2 - icon / 2, icon, icon),
                _open ? Theme.Accent : Theme.Dim, 1.9f);
        }

        /// <summary>Popup list hosted in a borderless form with an amber hairline and a soft shadow.</summary>
        private sealed class ComboPopup : Form
        {
            private readonly SlateCombo _owner;
            private readonly ListBox _list;

            public ComboPopup(SlateCombo owner)
            {
                _owner = owner;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                BackColor = Theme.Field;
                Padding = new Padding(1);

                _list = new SmoothListBox
                {
                    BorderStyle = BorderStyle.None,
                    BackColor = Theme.Field,
                    ForeColor = Theme.Ink,
                    Font = Theme.Ui,
                    DrawMode = DrawMode.OwnerDrawFixed,
                    ItemHeight = Theme.Px(30),
                    IntegralHeight = false,
                    Dock = DockStyle.Fill
                };
                _list.DrawItem += DrawItem;
                _list.MouseDown += (s, e) =>
                {
                    int index = _list.IndexFromPoint(e.Location);
                    if (index >= 0)
                    {
                        _owner.SelectedIndex = index;
                        Close();
                    }
                };
                _list.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Escape) Close();
                    else if (e.KeyCode == Keys.Enter)
                    {
                        if (_list.SelectedIndex >= 0) _owner.SelectedIndex = _list.SelectedIndex;
                        Close();
                    }
                };
                Controls.Add(_list);

                foreach (string item in owner.Items) _list.Items.Add(item);

                int visible = Math.Min(owner.Items.Count, 9);
                int height = visible * _list.ItemHeight + 2;
                int width = Math.Max(owner.Width, Theme.Px(160));
                _list.Size = new Size(width - 2, height - 2);
                Size = new Size(width, height);

                Point screen = owner.PointToScreen(new Point(0, owner.Height + Theme.Px(2)));
                Rectangle work = Screen.FromControl(owner).WorkingArea;
                if (screen.Y + height > work.Bottom) screen.Y = owner.PointToScreen(new Point(0, -height - Theme.Px(2))).Y;
                if (screen.X + width > work.Right) screen.X = work.Right - width;
                Location = screen;

                Deactivate += (s, e) => Close();
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                    return cp;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Theme.SetupGraphics(e.Graphics);
                using (var pen = new Pen(Theme.Accent, 1f))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                if (_owner.SelectedIndex >= 0 && _owner.SelectedIndex < _list.Items.Count)
                {
                    _list.SelectedIndex = _owner.SelectedIndex;
                }
                _list.Focus();
            }

            private void DrawItem(object sender, DrawItemEventArgs e)
            {
                if (e.Index < 0) return;
                Graphics g = e.Graphics;
                Theme.SetupGraphics(g);
                bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                Color back = selected ? Theme.Rgb(0x1e2432) : Theme.Field;
                using (var brush = new SolidBrush(back))
                {
                    g.FillRectangle(brush, e.Bounds);
                }
                if (selected)
                {
                    using (var brush = new SolidBrush(Theme.Accent))
                    {
                        g.FillRectangle(brush, e.Bounds.X, e.Bounds.Y + Theme.Px(4), Theme.Px(2), e.Bounds.Height - Theme.Px(8));
                    }
                }
                string text = Loc.T(_list.Items[e.Index] as string ?? string.Empty);
                Theme.DrawText(g, text, Theme.Ui, Theme.Ink,
                    new Rectangle(e.Bounds.X + Theme.Px(12), e.Bounds.Y, e.Bounds.Width - Theme.Px(14), e.Bounds.Height),
                    ContentAlignment.MiddleLeft, true);
            }
        }
    }

    /// <summary>Two-state switch: amber when on, slate when off.</summary>
    internal sealed class SlateSwitch : Control
    {
        private bool _checked;
        private bool _hover;

        public event EventHandler CheckedChanged;

        public SlateSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && Enabled) Checked = !Checked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.SetupGraphics(g);
            int h = Theme.Px(18);
            int w = Theme.Px(34);
            int y = (Height - h) / 2;
            var track = new Rectangle(0, y, w, h);

            Color fill = !Enabled ? Theme.Rgb(0x0d0f14) : (_checked ? Theme.WithAlpha(Theme.Accent, 0x30) : Theme.Rgb(0x161922));
            Color border = !Enabled ? Theme.HairlineSoft : (_checked ? Theme.Accent : (_hover ? Theme.BorderHot : Theme.BorderCrisp));
            Theme.SlatePanel(g, track, fill, border, h / 2);

            int knob = Theme.Px(12);
            int kx = _checked ? w - knob - Theme.Px(3) : Theme.Px(3);
            using (var brush = new SolidBrush(!Enabled ? Theme.Faint : (_checked ? Theme.Accent : Theme.Dim)))
            {
                g.FillEllipse(brush, kx, y + (h - knob) / 2, knob, knob);
            }
        }
    }

    /// <summary>Text input with a painted slate border (wraps a borderless TextBox).</summary>
    internal sealed class SlateField : Control
    {
        private readonly TextBox _box;
        private bool _hover;

        public new event EventHandler TextChanged;

        public SlateField(bool multiline = false, bool mono = false, bool readOnly = false)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            _box = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Field,
                ForeColor = Theme.Ink,
                Font = mono ? Theme.Mono(12f) : Theme.Ui,
                Multiline = multiline,
                ReadOnly = readOnly,
                ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
                WordWrap = multiline
            };
            _box.TextChanged += (s, e) => TextChanged?.Invoke(this, e);
            _box.MouseEnter += (s, e) => { _hover = true; Invalidate(); };
            _box.MouseLeave += (s, e) => { _hover = false; Invalidate(); };
            _box.GotFocus += (s, e) => Invalidate();
            _box.LostFocus += (s, e) => Invalidate();
            Controls.Add(_box);
        }

        public TextBox Box => _box;

        public override string Text
        {
            get => _box.Text;
            set => _box.Text = value ?? string.Empty;
        }

        public bool ReadOnly
        {
            get => _box.ReadOnly;
            set => _box.ReadOnly = value;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int pad = Theme.Px(9);
            _box.SetBounds(pad, Theme.Px(multilinePadding), Width - pad * 2, Height - Theme.Px(multilinePadding) * 2);
        }

        private int multilinePadding => _box.Multiline ? 8 : 7;

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.SetupGraphics(g);
            var r = new Rectangle(0, 0, Width, Height);
            Color border = _box.Focused ? Theme.Accent : (_hover ? Theme.BorderHot : Theme.BorderCrisp);
            Theme.SlatePanel(g, r, Theme.Field, border, Theme.Px(2));
        }
    }

    /// <summary>Slate panel with an amber section title; children are placed with explicit bounds.</summary>
    internal sealed class SlateCard : Panel
    {
        private readonly string _title;
        private readonly string _icon;

        public SlateCard(string title, string icon = null)
        {
            _title = title ?? string.Empty;
            _icon = icon;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            // Cards are laid out before the stack assigns their final bounds, so start from the
            // stage content width; otherwise every child is measured against the 200px default.
            if (Theme.CardWidth > 0) Width = Theme.CardWidth;
        }

        public int ContentLeft => Theme.Px(16);

        public int ContentTop => Theme.Px(string.IsNullOrEmpty(_title) ? 16 : 44);

        public int ContentWidth => Width - Theme.Px(32);

        public int BottomPadding => Theme.Px(16);

        public void Fit(int contentBottom)
        {
            Height = contentBottom + BottomPadding;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.SetupGraphics(g);
            var r = new Rectangle(0, 0, Width, Height);
            Theme.SlatePanel(g, r, Theme.Panel, Theme.Hairline, Theme.Px(2));

            if (string.IsNullOrEmpty(_title)) return;

            int y = Theme.Px(14);
            int x = ContentLeft;
            using (var brush = new SolidBrush(Theme.Accent))
            {
                g.FillRectangle(brush, x, y + Theme.Px(2), Theme.Px(3), Theme.Px(13));
            }
            x += Theme.Px(10);
            if (!string.IsNullOrEmpty(_icon))
            {
                int size = Theme.Px(14);
                Icons.Draw(g, _icon, new Rectangle(x, y + Theme.Px(1), size, size), Theme.Accent, 1.8f);
                x += size + Theme.Px(7);
            }
            Theme.DrawText(g, Loc.T(_title), Theme.Section, Theme.Accent,
                new Rectangle(x, y, Width - x - Theme.Px(12), Theme.Px(18)), ContentAlignment.MiddleLeft, true);

            using (var pen = new Pen(Theme.HairlineSoft, 1f))
            {
                g.DrawLine(pen, ContentLeft, Theme.Px(36), Width - ContentLeft, Theme.Px(36));
            }
        }
    }

    /// <summary>Small bordered tag (GPU scope, status, channel).</summary>
    internal sealed class SlateBadge : Control
    {
        public Color BorderColor = Theme.BorderCrisp;
        public Color TextColor = Theme.Subtext;
        public Color FillColor = Theme.Rgb(0x14171f);

        public SlateBadge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = Theme.TinyBold;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.SetupGraphics(g);
            Theme.SlatePanel(g, new Rectangle(0, 0, Width, Height), FillColor, BorderColor, Theme.Px(2));
            Theme.DrawText(g, Text ?? string.Empty, Font, TextColor,
                new Rectangle(Theme.Px(6), 0, Width - Theme.Px(12), Height), ContentAlignment.MiddleCenter, true);
        }
    }

    /// <summary>Equal-width segmented selector; the active cell is filled amber.</summary>
    internal sealed class Segmented : Control
    {
        private readonly List<string> _items = new List<string>();
        private int _selected;
        private int _hot = -1;

        public event EventHandler SelectedIndexChanged;

        public Segmented()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Font = Theme.Ui;
        }

        public IList<string> Items => _items;

        public int SelectedIndex
        {
            get => _selected;
            set
            {
                int clamped = Math.Max(0, Math.Min(_items.Count - 1, value));
                if (clamped == _selected) return;
                _selected = clamped;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void SetItems(IEnumerable<string> items, int selected)
        {
            _items.Clear();
            if (items != null) _items.AddRange(items);
            _selected = Math.Max(0, Math.Min(_items.Count - 1, selected));
            Invalidate();
        }

        private int CellWidth => _items.Count == 0 ? Width : Width / _items.Count;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int index = e.X / Math.Max(1, CellWidth);
            if (index != _hot)
            {
                _hot = index;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hot = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _items.Count == 0) return;
            int index = Math.Max(0, Math.Min(_items.Count - 1, e.X / Math.Max(1, CellWidth)));
            SelectedIndex = index;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.SetupGraphics(g);
            var full = new Rectangle(0, 0, Width, Height);
            Theme.SlatePanel(g, full, Theme.Field, Theme.BorderCrisp, Theme.Px(2));

            if (_items.Count == 0) return;
            int cellWidth = CellWidth;
            for (int i = 0; i < _items.Count; i++)
            {
                var cell = new Rectangle(i * cellWidth, Theme.Px(2), cellWidth, Height - Theme.Px(4));
                if (i == _items.Count - 1) cell.Width = Width - cell.X - Theme.Px(2);
                bool on = i == _selected;
                if (on)
                {
                    Theme.FillRounded(g, cell, Theme.Px(2), Theme.Accent);
                }
                else if (i == _hot)
                {
                    Theme.FillRounded(g, cell, Theme.Px(2), Theme.Rgb(0x1e2432));
                }
                Theme.DrawText(g, Loc.T(_items[i]), on ? Theme.UiBold : Theme.Ui, on ? Theme.InkDark : Theme.Subtext,
                    cell, ContentAlignment.MiddleCenter, true);
            }
        }
    }

    /// <summary>Vertical stacking helper: every block gets an explicit rectangle, no AutoSize anywhere.</summary>
    internal sealed class Stack
    {
        private readonly Panel _host;
        private readonly int _pad;
        private readonly int _gap;
        private readonly List<Control> _items = new List<Control>();
        private int _y;

        public Stack(Panel host, int pad = 18, int gap = 12)
        {
            _host = host;
            _pad = Theme.Px(pad);
            _gap = Theme.Px(gap);
            _y = _pad;
        }

        public int Left => _pad;

        /// <summary>
        /// 必须用 Width 而不是 ClientSize.Width：页面出现竖向滚动条后 ClientSize 会缩掉一个滚动条宽度，
        /// 而 Theme.CardWidth 是按 _stage.Width 算的，两者就会差出一个滚动条宽度。
        /// 结果是卡片按旧宽度排好孩子、随后被 Stack 缩窄，孩子右边全部顶出卡片边缘，
        /// 右侧内边距整个消失——就是截图里「右边被切断」的样子。
        /// 这里统一按 Width 算并固定预留一个滚动条宽度，两边就永远一致。
        /// </summary>
        public int Width => _host.Width - _pad * 2 - SystemInformation.VerticalScrollBarWidth;

        public int Y => _y;

        /// <summary>
        /// A child's coordinates are relative to the host's *visible* client area, so on a scrolled host
        /// setting Top = y lands the block at virtual y + scroll offset (content drifts down). Convert
        /// the virtual stack position into client coordinates here; DisplayRectangle.Y is 0 when the
        /// host is not scrolled and negative when it is.
        /// </summary>
        private int HostOffsetY => _host.DisplayRectangle.Y;

        public void Add(Control control, int height)
        {
            control.SetBounds(Left, _y + HostOffsetY, Width, height);
            _host.Controls.Add(control);
            _items.Add(control);
            _y += height + _gap;
        }

        public void AddCard(SlateCard card, int contentBottom)
        {
            card.Fit(contentBottom);
            Add(card, card.Height);
        }

        /// <summary>
        /// Re-stacks every block from its current height. Call this after a card grew or shrank
        /// (dynamic text, measured blocks) so the cards below it move instead of covering it.
        /// </summary>
        public void Relayout()
        {
            int y = _pad;
            int offset = HostOffsetY;
            foreach (Control item in _items)
            {
                item.SetBounds(Left, y + offset, Width, item.Height);
                y += item.Height + _gap;
            }
            _y = y;
            SyncHost();
        }

        /// <summary>
        /// Keeps the host's scroll range equal to the stacked content. WinForms otherwise keeps a stale
        /// (taller) range after a card shrank, which is what let the pages scroll into empty space.
        /// </summary>
        public void SyncHost()
        {
            int offset = HostOffsetY;
            int bottom = _y;
            foreach (Control item in _items) bottom = Math.Max(bottom, item.Bottom - offset);

            // 写 AutoScrollMinSize 会把滚动位置清零，必须先记下再还原。
            int keepY = 0;
            try { keepY = -_host.AutoScrollPosition.Y; } catch (Exception) { }

            _host.AutoScrollMinSize = new Size(0, Math.Max(0, bottom));

            if (keepY > 0)
            {
                try
                {
                    int max = Math.Max(0, _host.VerticalScroll.Maximum - _host.ClientSize.Height);
                    if (keepY > max) keepY = max;
                    _host.AutoScrollPosition = new Point(0, keepY);
                }
                catch (Exception) { }
            }
        }

        public void Space(int height)
        {
            _y += Theme.Px(height);
        }

        public void Reset()
        {
            _y = _pad;
            _items.Clear();
        }
    }

    /// <summary>Factory helpers for the widgets used across pages.</summary>
    internal static class Widgets
    {
        public static Label Label(string text, Color color, Font font = null, ContentAlignment align = ContentAlignment.MiddleLeft)
        {
            return new Label
            {
                // 建的时候就把文字翻好：控件的宽高是按文字算的，先翻后量才不会把英文截断
                Text = Loc.T(text ?? string.Empty),
                ForeColor = color,
                Font = font ?? Theme.Ui,
                AutoSize = false,
                TextAlign = align,
                BackColor = Color.Transparent,
                UseMnemonic = false
            };
        }

        public static Label Note(string text, int width, Color? color = null, Font font = null)
        {
            Font use = font ?? Theme.Small;
            string shown = Loc.T(text ?? string.Empty);
            var label = new Label
            {
                Text = shown,
                ForeColor = color ?? Theme.Dim,
                Font = use,
                AutoSize = false,
                TextAlign = ContentAlignment.TopLeft,
                BackColor = Color.Transparent,
                UseMnemonic = false
            };
            label.Size = new Size(width, Theme.MeasureHeight(shown, use, width));
            return label;
        }

        public static SlateButton Button(string text, ButtonKind kind, string icon = null, int width = 0, int height = 34)
        {
            // 按钮宽度是按文字量的：必须按翻译后的文字量，否则英文界面下按钮一律被截断
            string shown = Loc.T(text ?? string.Empty);
            var button = new SlateButton
            {
                Text = shown,
                Kind = kind,
                IconName = icon,
                Font = Theme.Ui
            };
            Size size = TextRenderer.MeasureText(shown, Theme.Ui, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            int iconWidth = string.IsNullOrEmpty(icon) ? 0 : Theme.Px(16) + Theme.Px(7);
            // A hand-picked width must never be allowed to cut the label off. OnPaint needs
            // icon + gap + text + 8px on the left + 6px on the right; take 8 on both sides to leave
            // a pixel of slack. The geometry self-test (AUTOTEST=geom) used to catch this only after
            // the fact, which meant every new button risked shipping clipped text.
            int floor = size.Width + iconWidth + Theme.Px(16);
            int auto = size.Width + iconWidth + Theme.Px(28);
            button.Size = new Size(Math.Max(width > 0 ? Theme.Px(width) : auto, floor), Theme.Px(height));
            return button;
        }

        public static SlateBadge Badge(string text, Color color)
        {
            string shown = Loc.T(text ?? string.Empty);
            var badge = new SlateBadge
            {
                Text = shown,
                BorderColor = color,
                TextColor = color
            };
            Size size = TextRenderer.MeasureText(shown, Theme.TinyBold, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            badge.Size = new Size(size.Width + Theme.Px(16), Theme.Px(20));
            return badge;
        }

        public static ListBox List(int width, int height)
        {
            var list = new SmoothListBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Field,
                ForeColor = Theme.Ink,
                Font = Theme.Ui,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = Theme.Px(30),
                IntegralHeight = false,
                Size = new Size(width, height)
            };
            list.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                Graphics g = e.Graphics;
                Theme.SetupGraphics(g);
                bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
                using (var brush = new SolidBrush(selected ? Theme.Rgb(0x1e2432) : Theme.Field))
                {
                    g.FillRectangle(brush, e.Bounds);
                }
                if (selected)
                {
                    using (var brush = new SolidBrush(Theme.Accent))
                    {
                        g.FillRectangle(brush, e.Bounds.X, e.Bounds.Y + Theme.Px(4), Theme.Px(2), e.Bounds.Height - Theme.Px(8));
                    }
                }
                string text = Loc.T(list.Items[e.Index] as string ?? list.Items[e.Index]?.ToString() ?? string.Empty);
                Theme.DrawText(g, text, Theme.Ui, Theme.Ink,
                    new Rectangle(e.Bounds.X + Theme.Px(12), e.Bounds.Y, e.Bounds.Width - Theme.Px(14), e.Bounds.Height),
                    ContentAlignment.MiddleLeft, true);
            };
            return list;
        }

        /// <summary>Frames a control with a painted hairline border.</summary>
        public static Panel Frame(Control child)
        {
            var frame = new Panel
            {
                BackColor = Theme.Field,
                BorderStyle = BorderStyle.None
            };
            frame.Paint += (s, e) =>
            {
                Theme.SetupGraphics(e.Graphics);
                Theme.StrokeRounded(e.Graphics, new Rectangle(0, 0, frame.Width, frame.Height), Theme.Px(2), Theme.BorderCrisp);
            };
            frame.Controls.Add(child);
            child.Location = new Point(1, 1);
            frame.Resize += (s, e) => child.Size = new Size(frame.Width - 2, frame.Height - 2);
            child.Size = new Size(frame.Width - 2, frame.Height - 2);
            return frame;
        }

        public static void ApplyDarkScrollbars(Control control)
        {
            if (control.IsHandleCreated)
            {
                Native.SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
            }
            else
            {
                control.HandleCreated += (s, e) => Native.SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
            }
        }
    }

    /// <summary>
    /// 自绘 ListBox 必须双缓冲，否则鼠标一滑、选中项一动就是「擦背景 → 重画」的整块闪。
    /// WinForms 把 DoubleBuffered 设成了 protected，所以只能靠子类打开。
    /// </summary>
    internal sealed class SmoothListBox : ListBox
    {
        public SmoothListBox()
        {
            DoubleBuffered = true;
        }
    }

    internal static class Native
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        public static extern int SetWindowTheme(IntPtr hWnd, string subAppName, string subIdList);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("gdi32.dll")]
        public static extern int GetDeviceCaps(IntPtr hdc, int index);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);

        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public static readonly IntPtr HTCAPTION = new IntPtr(2);

        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWCP_ROUND = 2;
    }
}
