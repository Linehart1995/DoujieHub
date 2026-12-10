using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DoujieHub
{
    internal sealed class CheckItem
    {
        public string Name;
        public string Sub;
        public string Tag;
        public Color TagColor;
        public object Data;
        public bool Checked;

        public CheckItem(string name, string sub, string tag, Color tagColor, object data)
        {
            Name = name; Sub = sub; Tag = tag; TagColor = tagColor; Data = data;
        }
    }

    /// <summary>Panel 默认不双缓冲，自绘列表必须用这个，否则鼠标一滑就整块闪。</summary>
    internal sealed class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
    }

    /// <summary>
    /// 带滚动条的多选列表：每行一个勾选框 + 名称 + 说明 + 标签。
    ///
    /// 性能上的三条硬规矩（列表控件都按这个来，别再犯同样的错）：
    /// 1. 悬停行号必须把滚动偏移算进去。鼠标坐标是相对可见区域的，行是画在内容坐标里的，
    ///    两边不一致就是「滚起来光标点亮的行和鼠标指着的行对不上」。
    /// 2. 悬停变化只重绘受影响的那两行，绝不 Invalidate 整个列表。
    /// 3. 双缓冲 + 画刷缓存。WinForms 的 Panel 默认不双缓冲，每次重绘都是「擦背景 → 画」，
    ///    鼠标一滑就是整块闪；每帧 new 一堆 SolidBrush / Pen 则是纯浪费。
    ///
    /// 滚动用独立的 VScrollBar，不靠 AutoScroll 面板：AutoScroll 每次改范围都会触发整棵子树
    /// 重新布局，列表越长越卡，而且它的滚动偏移在布局被挂起时会自己跳回去。
    /// </summary>
    internal sealed class CheckList : Panel
    {
        private readonly List<CheckItem> _items = new List<CheckItem>();

        /// <summary>
        /// 鼠标现在是不是停在某个列表上。页面的平滑滚动要让路，
        /// 否则在列表里滚滚轮，列表滚一下、整页跟着滚一下。
        /// 走命中测试而不是记状态：滚轮是发给鼠标下面那个窗口的，
        /// 焦点在谁身上不决定这一下归谁。
        /// </summary>
        public static bool MouseOverAny(Control root)
        {
            if (root == null || !root.IsHandleCreated) return false;
            try
            {
                Control c = root;
                for (int guard = 0; c != null && guard < 32; guard++)
                {
                    Point p = c.PointToClient(Cursor.Position);
                    if (!c.ClientRectangle.Contains(p)) return false;
                    Control child = c.GetChildAtPoint(p);
                    if (child == null) return AbsorbsWheel(c);
                    if (AbsorbsWheel(child)) return true;
                    c = child;
                }
            }
            catch (Exception) { }
            return false;
        }

        /// <summary>这个列表能不能滚。滚不动的列表（比如只有两行）别吞滚轮，否则整页就卡住不动了。</summary>
        private bool AbsorbsWheelHere => _viewport != null && _viewport.Visible && ContentHeight > Height;

        private static bool AbsorbsWheel(Control c)
        {
            CheckList list = c as CheckList;
            return list != null && list.AbsorbsWheelHere;
        }
        private readonly Panel _viewport;
        private readonly VScrollBar _bar;
        private readonly Label _empty;
        private int _rowH;
        private int _hoverIndex = -1;
        private int _scroll;

        // 画刷缓存：PaintRows 里每帧都要用，不能每次 new
        private SolidBrush _bHover, _bInk, _bSub, _bAccent, _bField;
        private Pen _pHairline, _pBoxOff, _pBoxOn;
        private StringFormat _fmtLeft, _fmtRight;

        public event EventHandler SelectionChanged;

        public CheckList(int height)
        {
            BackColor = Theme.Field;
            _rowH = Theme.Px(44);
            DoubleBuffered = true;

            _viewport = new BufferedPanel
            {
                BackColor = Theme.Field,
                TabStop = true
            };
            _viewport.Paint += PaintRows;
            _viewport.MouseLeave += (s, e) => SetHover(-1);
            _viewport.MouseMove += (s, e) => SetHover(RowAt(e.Y));
            _viewport.MouseDown += (s, e) => { _viewport.Focus(); ToggleAt(e.Y); };
            // 滚轮事件只发给有焦点的控件，所以鼠标进列表就得把焦点给它，否则滚的是整页而不是列表
            _viewport.MouseEnter += (s, e) => _viewport.Focus();
            _viewport.MouseWheel += (s, e) =>
            {
                ScrollBy(e.Delta > 0 ? -_rowH * 3 : _rowH * 3);
                // 列表自己吃掉了这一下滚轮，不许再往上冒给页面的平滑滚动，否则滚列表时整页跟着一起滚。
                // 滚不动的列表不吞：那一页总共就两三行的时候，整页应该还能滚。
                if (!AbsorbsWheelHere) return;
                var he = e as HandledMouseEventArgs;
                if (he != null) he.Handled = true;
            };
            Controls.Add(_viewport);

            _bar = new VScrollBar { Visible = false };
            Widgets.ApplyDarkScrollbars(_bar);
            _bar.Scroll += (s, e) => SetScroll(_bar.Value);
            Controls.Add(_bar);

            _empty = Widgets.Label("（空）", Theme.Faint, Theme.Small, ContentAlignment.MiddleCenter);
            _empty.Dock = DockStyle.Fill;
            _empty.Visible = false;
            Controls.Add(_empty);

            Height = height;
        }

        public IReadOnlyList<CheckItem> Items => _items;

        public List<CheckItem> Selected()
        {
            var list = new List<CheckItem>();
            foreach (CheckItem it in _items) if (it.Checked) list.Add(it);
            return list;
        }

        public int SelectedCount
        {
            get
            {
                int n = 0;
                foreach (CheckItem it in _items) if (it.Checked) n++;
                return n;
            }
        }

        public void SetItems(IEnumerable<CheckItem> items)
        {
            _items.Clear();
            if (items != null) _items.AddRange(items);
            _hoverIndex = -1;
            _scroll = 0;
            LayoutRows();
        }

        public void SelectAll(bool on)
        {
            foreach (CheckItem it in _items) it.Checked = on;
            _viewport.Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        public void ClearSelection() => SelectAll(false);

        // ---------------------------------------------------------------- 布局与滚动

        private int ContentHeight => _items.Count * _rowH;

        private void LayoutRows()
        {
            bool empty = _items.Count == 0;
            _empty.Visible = empty;
            _viewport.Visible = !empty;
            _bar.Visible = false;
            if (empty) { _viewport.Invalidate(); return; }

            int need = ContentHeight;
            int barW = SystemInformation.VerticalScrollBarWidth;
            bool showBar = need > Height;
            _bar.Visible = showBar;

            int viewW = showBar ? Width - barW : Width;
            _viewport.SetBounds(0, 0, Math.Max(1, viewW), Height);
            _bar.SetBounds(Math.Max(0, Width - barW), 0, barW, Height);

            int max = Math.Max(0, need - Height);
            _bar.Minimum = 0;
            // 顺序不能反：Maximum 的可用上限是 Maximum - LargeChange + 1，
            // 先写 Maximum 再改 LargeChange 的话可用范围会少掉一个 LargeChange，
            // 内容只比视口高一点点时直接变成负数，滚动条就永远卡在最上面。
            _bar.LargeChange = Math.Max(1, Height);
            _bar.SmallChange = _rowH;
            _bar.Maximum = max + _bar.LargeChange - 1;
            if (_scroll > max) _scroll = max;
            _bar.Value = _scroll;

            _viewport.Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_items.Count > 0) LayoutRows();
        }

        private void SetScroll(int value)
        {
            int max = Math.Max(0, ContentHeight - Height);
            if (value < 0) value = 0;
            if (value > max) value = max;
            if (value == _scroll) return;
            _scroll = value;
            // 滚了之后鼠标指着的那一行已经变了，悬停高亮必须跟着重算，不然又错位
            _hoverIndex = -1;
            // 滚轮滚动不经过滚动条，得自己把滑块挪过去，否则滑块永远停在原地
            try { _bar.Value = value; } catch (Exception) { }
            _viewport.Invalidate();
        }

        private void ScrollBy(int delta) => SetScroll(_scroll + delta);

        /// <summary>可见区域里的 Y → 内容里的行号（滚动偏移已经算进去）。</summary>
        private int RowAt(int clientY)
        {
            int idx = (clientY + _scroll) / _rowH;
            if (idx < 0 || idx >= _items.Count) return -1;
            return idx;
        }

        private void SetHover(int idx)
        {
            if (idx == _hoverIndex) return;
            int old = _hoverIndex;
            _hoverIndex = idx;
            // 只重绘旧行和新行，别碰整张列表
            InvalidateRow(old);
            InvalidateRow(idx);
        }

        private void InvalidateRow(int idx)
        {
            if (idx < 0 || idx >= _items.Count) return;
            int y = idx * _rowH - _scroll;
            if (y > _viewport.Height || y + _rowH < 0) return;
            _viewport.Invalidate(new Rectangle(0, y, _viewport.Width, _rowH));
        }

        private void ToggleAt(int clientY)
        {
            int idx = RowAt(clientY);
            if (idx < 0) return;
            _items[idx].Checked = !_items[idx].Checked;
            InvalidateRow(idx);
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        // ---------------------------------------------------------------- 绘制

        private void EnsureGdi()
        {
            if (_bInk != null) return;
            _bField = new SolidBrush(Theme.Field);
            _bHover = new SolidBrush(Theme.PanelHover);
            _bInk = new SolidBrush(Theme.Ink);
            _bSub = new SolidBrush(Theme.Dim);
            _bAccent = new SolidBrush(Theme.Accent);
            _pHairline = new Pen(Theme.HairlineSoft, 1f);
            _pBoxOff = new Pen(Theme.Dim, 1.5f);
            _pBoxOn = new Pen(Theme.Accent, 1.5f);
            _fmtLeft = StringFormat.GenericTypographic;
            _fmtRight = new StringFormat { Alignment = StringAlignment.Far };
        }

        private void PaintRows(object sender, PaintEventArgs e)
        {
            if (_items.Count == 0) return;
            EnsureGdi();

            Graphics g = e.Graphics;
            Theme.SetupGraphics(g);

            int w = _viewport.ClientSize.Width;
            int box = Theme.Px(16);
            int pad = Theme.Px(12);
            int tagW = Theme.Px(74);

            // 只画可见范围内的行，滚动很快时省掉大量文字测量
            int first = Math.Max(0, _scroll / _rowH);
            int last = Math.Min(_items.Count - 1, (_scroll + _viewport.ClientSize.Height) / _rowH);

            for (int i = first; i <= last; i++)
            {
                CheckItem it = _items[i];
                int y = i * _rowH - _scroll;

                if (i == _hoverIndex) g.FillRectangle(_bHover, 0, y, w, _rowH);
                if (i > 0) g.DrawLine(_pHairline, pad, y, w - pad, y);

                var boxRect = new Rectangle(pad, y + (_rowH - box) / 2, box, box);
                g.DrawRectangle(it.Checked ? _pBoxOn : _pBoxOff, boxRect);
                if (it.Checked) g.FillRectangle(_bAccent, Rectangle.Inflate(boxRect, -3, -3));

                int textX = pad + box + Theme.Px(12);
                int textW = Math.Max(10, w - textX - pad - (string.IsNullOrEmpty(it.Tag) ? 0 : tagW));

                g.DrawString(Loc.T(it.Name), Theme.Ui, _bInk,
                    new RectangleF(textX, y + Theme.Px(5), textW, Theme.Px(20)), _fmtLeft);
                g.DrawString(Loc.T(it.Sub ?? string.Empty), Theme.Small, _bSub,
                    new RectangleF(textX, y + Theme.Px(24), textW, Theme.Px(18)), _fmtLeft);

                if (!string.IsNullOrEmpty(it.Tag))
                {
                    using (SolidBrush tb = new SolidBrush(it.TagColor))
                        g.DrawString(Loc.T(it.Tag), Theme.Tiny, tb,
                            new RectangleF(w - pad - tagW, y + Theme.Px(13), tagW, Theme.Px(18)), _fmtRight);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _bField?.Dispose(); _bHover?.Dispose(); _bInk?.Dispose();
                _bSub?.Dispose(); _bAccent?.Dispose();
                _pHairline?.Dispose(); _pBoxOff?.Dispose(); _pBoxOn?.Dispose();
                _fmtRight?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
