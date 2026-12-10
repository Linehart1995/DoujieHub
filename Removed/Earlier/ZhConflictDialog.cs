using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DoujieHub
{
    /// <summary>
    /// 译文冲突逐条选用：官方翻过、但和我们的不一样的那批条目。
    /// 默认全部用官方；这里可以逐条改成用我们的，改完点「应用并重新生成」立刻生效。
    /// </summary>
    internal sealed class ZhConflictDialog : Form
    {
        private readonly LauncherPrefs _prefs;
        private readonly ListView _list;
        private readonly Label _head;
        private readonly List<MenyooZh.Conflict> _rows;

        public bool Applied { get; private set; }

        public ZhConflictDialog(LauncherPrefs prefs, List<MenyooZh.Conflict> rows)
        {
            _prefs = prefs;
            _rows = rows ?? new List<MenyooZh.Conflict>();

            Text = "译文冲突 · 逐条选用（" + _rows.Count + " 条）";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1180, 720);
            MinimumSize = new Size(860, 480);
            BackColor = Theme.Stage;
            ForeColor = Theme.Ink;
            Font = Theme.Ui;
            KeyPreview = true;

            _head = new Label
            {
                Dock = DockStyle.Top,
                Height = 64,
                Padding = new Padding(14, 10, 14, 6),
                ForeColor = Theme.Subtext,
                BackColor = Theme.Stage,
                Text =
                    "这些条目官方翻了，但和我们的译文不一样。默认用官方（谁翻得好用谁的）。\r\n" +
                    "想改某一条：选中它，点「选中的改用我们的」；想改回来就点「选中的改用官方」。\r\n" +
                    "改完点「应用并重新生成」才会真的写进语言包。"
            };

            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = true,
                GridLines = false,
                BackColor = Theme.Panel,
                ForeColor = Theme.Ink,
                BorderStyle = BorderStyle.None,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            _list.Columns.Add("用谁", 78);
            _list.Columns.Add("英文原文", 300);
            _list.Columns.Add("官方译文", 300);
            _list.Columns.Add("我们的译文", 300);

            var bar = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Theme.Stage, Padding = new Padding(12, 9, 12, 9) };

            Button Mk(string text, int w)
            {
                var b = new Button
                {
                    Text = text,
                    Width = w,
                    Height = 32,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Theme.Raised,
                    ForeColor = Theme.Ink,
                    Font = Theme.Ui,
                    Margin = new Padding(0, 0, 8, 0)
                };
                b.FlatAppearance.BorderColor = Theme.BorderCrisp;
                return b;
            }

            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Theme.Stage };

            var bOurs = Mk("选中的改用我们的", 168);
            var bOff = Mk("选中的改用官方", 168);
            var bAllOurs = Mk("全部用我们的", 128);
            var bAllOff = Mk("全部用官方", 120);
            var bApply = Mk("应用并重新生成", 152);
            var bClose = Mk("关闭", 84);

            bOurs.Click += (s, e) => SetSelected(true);
            bOff.Click += (s, e) => SetSelected(false);
            bAllOurs.Click += (s, e) => SetAll(true);
            bAllOff.Click += (s, e) => SetAll(false);
            bApply.Click += (s, e) => { Applied = true; Close(); };
            bClose.Click += (s, e) => Close();

            bOurs.BackColor = Theme.Accent; bOurs.ForeColor = Theme.InkDark;
            bApply.BackColor = Theme.Accent; bApply.ForeColor = Theme.InkDark;

            flow.Controls.Add(bOurs);
            flow.Controls.Add(bOff);
            flow.Controls.Add(bAllOurs);
            flow.Controls.Add(bAllOff);
            flow.Controls.Add(bApply);
            flow.Controls.Add(bClose);
            bar.Controls.Add(flow);

            Controls.Add(_list);
            Controls.Add(bar);
            Controls.Add(_head);

            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };

            Fill();
        }

        private void Fill()
        {
            HashSet<string> ours = MenyooZh.OursKeys(_prefs);
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (MenyooZh.Conflict c in _rows)
            {
                bool useOurs = ours.Contains(c.Key);
                var it = new ListViewItem(useOurs ? "我们的" : "官方");
                it.SubItems.Add(c.Key);
                it.SubItems.Add(c.Official);
                it.SubItems.Add(c.Ours);
                it.Tag = c;
                it.ForeColor = useOurs ? Theme.Accent : Theme.Ink;
                _list.Items.Add(it);
            }
            _list.EndUpdate();
        }

        private void SetSelected(bool useOurs)
        {
            if (_list.SelectedItems.Count == 0) return;
            foreach (ListViewItem it in _list.SelectedItems)
            {
                var c = it.Tag as MenyooZh.Conflict;
                if (c == null) continue;
                MenyooZh.SetOursKey(_prefs, c.Key, useOurs);
            }
            Fill();
        }

        private void SetAll(bool useOurs)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (useOurs) foreach (MenyooZh.Conflict c in _rows) set.Add(c.Key);
            MenyooZh.SaveOursKeys(_prefs, set);
            Fill();
        }
    }
}
