using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DoujieHub
{
    /// <summary>Message box in the launcher's own palette (no white system dialog).</summary>
    internal sealed class SlateDialog : Form
    {
        private SlateDialog(string title, string message, string yes, string no, bool danger)
        {
            title = Loc.T(title);
            message = Loc.T(message);
            yes = Loc.T(yes);
            if (no != null) no = Loc.T(no);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Panel;
            DoubleBuffered = true;
            KeyPreview = true;

            int width = Theme.Px(470);
            int pad = Theme.Px(22);
            int messageWidth = width - pad * 2;
            int messageHeight = Math.Max(Theme.Px(20), Theme.MeasureHeight(message, Theme.Small, messageWidth));

            var titleLabel = Widgets.Label(title, Theme.Ink, Theme.UiBold, ContentAlignment.TopLeft);
            titleLabel.Bounds = new Rectangle(pad, Theme.Px(18), messageWidth, Theme.Px(22));

            var body = Widgets.Label(message, Theme.Subtext, Theme.Small, ContentAlignment.TopLeft);
            body.Bounds = new Rectangle(pad, Theme.Px(48), messageWidth, messageHeight);

            int buttonTop = Theme.Px(48) + messageHeight + Theme.Px(22);
            var yesButton = Widgets.Button(yes, danger ? ButtonKind.Danger : ButtonKind.Primary, null, 92, 32);
            yesButton.Click += (s, e) => { DialogResult = DialogResult.Yes; Close(); };

            Controls.Add(titleLabel);
            Controls.Add(body);
            Controls.Add(yesButton);

            if (no == null)
            {
                // 只有一个按钮的提示框：按钮靠右，关掉就算看过
                yesButton.Bounds = new Rectangle(width - pad - yesButton.Width, buttonTop, yesButton.Width, yesButton.Height);
            }
            else
            {
                var noButton = Widgets.Button(no, ButtonKind.Ghost, null, 92, 32);
                noButton.Bounds = new Rectangle(width - pad - noButton.Width, buttonTop, noButton.Width, noButton.Height);
                yesButton.Bounds = new Rectangle(noButton.Left - Theme.Px(10) - yesButton.Width, buttonTop, yesButton.Width, yesButton.Height);
                noButton.Click += (s, e) => { DialogResult = DialogResult.No; Close(); };
                Controls.Add(noButton);
            }

            ClientSize = new Size(width, buttonTop + Theme.Px(32) + Theme.Px(20));
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.No; Close(); }
                else if (e.KeyCode == Keys.Enter) { DialogResult = DialogResult.Yes; Close(); }
            };
            Paint += (s, e) =>
            {
                Theme.SetupGraphics(e.Graphics);
                Theme.StrokeRounded(e.Graphics, new Rectangle(0, 0, Width, Height), Theme.Px(3), Theme.BorderHot);
            };
        }

        public static DialogResult Confirm(IWin32Window owner, string title, string message,
            string yes = "确定", string no = "取消", bool danger = false)
        {
            using (var dialog = new SlateDialog(title, message, yes, no, danger))
            {
                return dialog.ShowDialog(owner);
            }
        }

        public static void Info(IWin32Window owner, string title, string message)
        {
            using (var dialog = new SlateDialog(title, message, "知道了", "关闭", false))
            {
                dialog.ShowDialog(owner);
            }
        }

        /// <summary>只有一个按钮的提示框，点了就算看过（用来弹「本软件免费」这类声明）。</summary>
        public static void Notice(IWin32Window owner, string title, string message, string button = "我知道了")
        {
            using (var dialog = new SlateDialog(title, message, button, null, false))
            {
                dialog.ShowDialog(owner);
            }
        }
    }

    internal sealed class PromptField
    {
        public string Label;
        public string Initial;
        public string[] Options;
        public bool Multiline;
        public int Height = 30;

        public static PromptField Text(string label, string initial = null, bool multiline = false, int height = 30)
        {
            return new PromptField { Label = label, Initial = initial ?? string.Empty, Multiline = multiline, Height = height };
        }

        public static PromptField Choice(string label, string[] options, int selected = 0)
        {
            return new PromptField { Label = label, Options = options, Initial = selected.ToString() };
        }
    }

    /// <summary>Small modal form that collects a few values (name, channel, version...).</summary>
    internal sealed class PromptDialog : Form
    {
        private readonly List<Control> _inputs = new List<Control>();

        private PromptDialog(string title, string message, IList<PromptField> fields)
        {
            title = Loc.T(title);
            message = Loc.T(message);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Panel;
            DoubleBuffered = true;
            KeyPreview = true;

            int width = Theme.Px(520);
            int pad = Theme.Px(22);
            int inner = width - pad * 2;
            int y = Theme.Px(18);

            var titleLabel = Widgets.Label(title, Theme.Ink, Theme.UiBold, ContentAlignment.TopLeft);
            titleLabel.Bounds = new Rectangle(pad, y, inner, Theme.Px(22));
            Controls.Add(titleLabel);
            y += Theme.Px(28);

            if (!string.IsNullOrEmpty(message))
            {
                int messageHeight = Theme.MeasureHeight(message, Theme.Small, inner);
                var body = Widgets.Label(message, Theme.Subtext, Theme.Small, ContentAlignment.TopLeft);
                body.Bounds = new Rectangle(pad, y, inner, messageHeight);
                Controls.Add(body);
                y += messageHeight + Theme.Px(12);
            }

            foreach (PromptField field in fields)
            {
                var caption = Widgets.Label(Loc.T(field.Label), Theme.Dim, Theme.Small, ContentAlignment.MiddleLeft);
                caption.Bounds = new Rectangle(pad, y, inner, Theme.Px(18));
                Controls.Add(caption);
                y += Theme.Px(20);

                Control input;
                if (field.Options != null && field.Options.Length > 0)
                {
                    var combo = new SlateCombo();
                    int selected = 0;
                    int.TryParse(field.Initial, out selected);
                    combo.SetItems(field.Options, selected);
                    input = combo;
                }
                else
                {
                    var box = new SlateField(field.Multiline, false, false);
                    box.Text = field.Initial ?? string.Empty;
                    input = box;
                }
                input.Bounds = new Rectangle(pad, y, inner, Theme.Px(field.Height));
                Controls.Add(input);
                _inputs.Add(input);
                y += Theme.Px(field.Height) + Theme.Px(12);
            }

            y += Theme.Px(6);
            var ok = Widgets.Button(Loc.T("确定"), ButtonKind.Primary, null, 92, 32);
            var cancel = Widgets.Button(Loc.T("取消"), ButtonKind.Ghost, null, 92, 32);
            cancel.Bounds = new Rectangle(width - pad - cancel.Width, y, cancel.Width, cancel.Height);
            ok.Bounds = new Rectangle(cancel.Left - Theme.Px(10) - ok.Width, y, ok.Width, ok.Height);
            ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(ok);
            Controls.Add(cancel);

            ClientSize = new Size(width, y + Theme.Px(32) + Theme.Px(20));
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            };
            Paint += (s, e) =>
            {
                Theme.SetupGraphics(e.Graphics);
                Theme.StrokeRounded(e.Graphics, new Rectangle(0, 0, Width, Height), Theme.Px(3), Theme.BorderHot);
            };
        }

        public string[] Values
        {
            get
            {
                var values = new string[_inputs.Count];
                for (int i = 0; i < _inputs.Count; i++)
                {
                    if (_inputs[i] is SlateCombo combo) values[i] = combo.SelectedItem ?? string.Empty;
                    else if (_inputs[i] is SlateField field) values[i] = field.Text;
                    else values[i] = _inputs[i].Text;
                }
                return values;
            }
        }

        public static string[] Ask(IWin32Window owner, string title, string message, params PromptField[] fields)
        {
            using (var dialog = new PromptDialog(title, message, fields))
            {
                return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Values : null;
            }
        }

        public static string AskName(IWin32Window owner, string title, string message, string initial = "")
        {
            string[] values = Ask(owner, title, message, PromptField.Text("名称", initial));
            return values == null ? null : values[0];
        }
    }
}
