using System;
using System.Drawing;
using System.Windows.Forms;

namespace DoujieHub
{
    /// <summary>
    /// Explicit-coordinate row builder for <see cref="SlateCard"/>.
    /// Every control gets a concrete rectangle, so nothing can collapse the way AutoSize + Dock did.
    /// </summary>
    internal sealed class CardLayout
    {
        private int _y;
        private int _cursorX;
        private int _rowHeight;

        public CardLayout(SlateCard card)
        {
            Card = card;
            _y = card.ContentTop;
            _cursorX = card.ContentLeft;
        }

        public SlateCard Card { get; }

        public int Y
        {
            get => _y;
            set => _y = value;
        }

        public int X => Card.ContentLeft;

        public int W => Card.ContentWidth;

        public int Right => Card.ContentLeft + Card.ContentWidth;

        public T Put<T>(T control, int x, int y, int w, int h) where T : Control
        {
            control.SetBounds(x, y, w, h);
            Card.Controls.Add(control);
            return control;
        }

        public Label Text(string value, int x, int y, int w, int h, Color? color = null, Font font = null)
        {
            return Put(Widgets.Label(value, color ?? Theme.Subtext, font ?? Theme.Ui), x, y, w, h);
        }

        /// <summary>Left caption + right control on one line.</summary>
        public T Row<T>(string caption, T control, int captionWidth = 108, int height = 30, int rightReserve = 0)
            where T : Control
        {
            int lw = Theme.Px(captionWidth);
            Text(caption, X, _y + Theme.Px(4), lw - Theme.Px(10), Theme.Px(height - 8), Theme.Dim, Theme.Small);
            control.SetBounds(X + lw, _y, W - lw - Theme.Px(rightReserve), Theme.Px(height));
            Card.Controls.Add(control);
            _y += Theme.Px(height) + Theme.Px(8);
            return control;
        }

        /// <summary>Value line with no caption column (used for long status strings).</summary>
        public Label Value(string value, Color? color = null, Font font = null, int height = 24)
        {
            var label = Text(value, X, _y, W, Theme.Px(height), color ?? Theme.Ink, font ?? Theme.Ui);
            _y += Theme.Px(height) + Theme.Px(6);
            return label;
        }

        public Label Note(string value, Color? color = null)
        {
            var note = Widgets.Note(value, W, color);
            note.SetBounds(X, _y, W, note.Height);
            Card.Controls.Add(note);
            _y += note.Height + Theme.Px(10);
            return note;
        }

        /// <summary>
        /// Wrapping block whose height follows its text. Use it for anything filled in later
        /// (hardware info, diagnostics); pair it with <see cref="Measure"/> + <see cref="FitTo"/>
        /// + <see cref="Stack.Relayout"/> when the text changes.
        /// </summary>
        public Label Block(string value, Color? color = null, Font font = null, int extra = 10)
        {
            var block = Widgets.Note(value, W, color, font ?? Theme.Small);
            block.SetBounds(X, _y, W, block.Height);
            Card.Controls.Add(block);
            _y += block.Height + Theme.Px(extra);
            return block;
        }

        /// <summary>
        /// Re-measures a label created by <see cref="Block"/> or <see cref="Note"/>.
        ///
        /// A block whose text changes height has to push everything placed below it, otherwise the
        /// next control ends up either covered by the text or floating with a hole above it. The
        /// geometry self-test (LARP_LAUNCHER_AUTOTEST=geom) caught exactly that on the trainers, mods
        /// and ext pages, so the shift happens here instead of at every call site.
        /// </summary>
        public static void Measure(Label label, string text = null)
        {
            if (label == null) return;
            if (text != null) label.Text = text;

            int old = label.Height;
            int now = Math.Max(Theme.Px(16), Theme.MeasureHeight(label.Text, label.Font, label.Width));
            if (now == old) return;

            Control parent = label.Parent;
            int oldBottom = label.Top + old;
            label.Height = now;
            if (parent == null) return;

            int delta = now - old;
            int lowest = label.Bottom;
            foreach (Control sibling in parent.Controls)
            {
                if (ReferenceEquals(sibling, label)) continue;
                // Anything sitting above this block, or on the same line beside it, must not move.
                if (sibling.Top >= oldBottom - 1) sibling.Top += delta;
                lowest = Math.Max(lowest, sibling.Bottom);
            }

            SlateCard card = parent as SlateCard;
            if (card != null) card.Fit(lowest + Theme.Px(10));
        }

        /// <summary>
        /// Refits the card so it ends right below <paramref name="last"/>.
        ///
        /// It also takes every other child into account: <see cref="Measure"/> pushes the controls
        /// below a re-measured block downwards, so fitting to the block alone would cut the buttons
        /// that follow it off the bottom of the card.
        /// </summary>
        public void FitTo(Control last, int extra = 10)
        {
            int bottom = last != null ? last.Bottom : Card.ContentTop;
            foreach (Control child in Card.Controls)
            {
                if (!child.Visible) continue;
                bottom = Math.Max(bottom, child.Bottom);
            }
            Card.Fit(bottom + Theme.Px(extra));
        }

        public void Gap(int height)
        {
            _y += Theme.Px(height);
        }

        // ---- button rows

        public void StartButtons(int top = 0)
        {
            _y += Theme.Px(top);
            _cursorX = X;
            _rowHeight = 0;
        }

        public SlateButton Button(string text, ButtonKind kind, string icon = null, int width = 0, int height = 32)
        {
            var button = Widgets.Button(text, kind, icon, width, height);
            button.SetBounds(_cursorX, _y, button.Width, button.Height);
            _cursorX += button.Width + Theme.Px(8);
            _rowHeight = Math.Max(_rowHeight, button.Height);
            Card.Controls.Add(button);
            return button;
        }

        /// <summary>Adds a button aligned to the right edge of the current row.</summary>
        public SlateButton ButtonRight(string text, ButtonKind kind, string icon = null, int width = 0, int height = 32)
        {
            var button = Widgets.Button(text, kind, icon, width, height);
            button.SetBounds(Right - button.Width, _y, button.Width, button.Height);
            _rowHeight = Math.Max(_rowHeight, button.Height);
            Card.Controls.Add(button);
            return button;
        }

        public void EndButtons(int extra = 10)
        {
            _y += _rowHeight + Theme.Px(extra);
            _rowHeight = 0;
            _cursorX = X;
        }

        public int Finish()
        {
            Card.Fit(_y);
            return Card.Height;
        }
    }
}
