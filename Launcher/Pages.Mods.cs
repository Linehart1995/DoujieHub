using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>
    /// 模组管理。只有一个目录：mods\。所有内核的 mods 都是指向它的目录联接，
    /// 所以在这里增删改停用，十个内核立刻全部生效。
    /// 摊平后一个模组对应多个顶层条目，靠 cfg\mods.txt 的归属清单知道该动哪些文件。
    /// </summary>
    internal sealed class ModsPage : PageBase
    {
        private CheckList _list;
        private Label _dirValue;
        private Label _summary;
        private Label _unclaimed;

        public ModsPage(MainWindow win) : base(win)
        {
        }

        private string ModsRoot => Win.Paths.ModLibraryRoot;

        private List<ModItem> _mods = new List<ModItem>();

        protected override void BuildContent()
        {
            Watch(ModsRoot);
            AddHeader("模组管理",
                "所有内核的 mods 目录都指向这一个文件夹，在这里增删改停用，所有内核立刻生效。\r\n" +
                "「停用」只是把该模组的文件改名加 .disabled，不会删任何东西；「移除」会先整份备份到 backups\\mods 再删干净。");

            var card = new SlateCard("已装模组", "layers");
            var layout = new CardLayout(card);
            _dirValue = layout.Value("", Theme.Ink, Theme.Small, 22);
            _summary = layout.Value("", Theme.Subtext, Theme.Small, 22);
            layout.Gap(6);

            _list = new CheckList(Theme.Px(300));
            layout.Put(_list, layout.X, layout.Y, layout.W, _list.Height);
            layout.Gap(_list.Height + Theme.Px(8));

            layout.StartButtons();
            var open = layout.Button("打开目录", ButtonKind.Ghost, "folder", 112, 32);
            var add = layout.Button("添加", ButtonKind.Secondary, "plus", 96, 32);
            var selAll = layout.Button("全选", ButtonKind.Ghost, null, 82, 32);
            var selNone = layout.Button("取消全选", ButtonKind.Ghost, null, 108, 32);
            var enableSel = layout.Button("启用所选", ButtonKind.Ghost, null, 108, 32);
            var disableSel = layout.Button("停用所选", ButtonKind.Ghost, null, 108, 32);
            layout.EndButtons();
            layout.StartButtons();
            var backupSel = layout.Button("备份所选", ButtonKind.Ghost, null, 108, 32);
            var removeSel = layout.Button("移除所选", ButtonKind.Danger, "trash", 108, 32);
            layout.EndButtons();

            _unclaimed = layout.Block("", Theme.Faint, Theme.Small, 10);
            Stack.AddCard(card, layout.Y);

            open.Click += (s, e) => Win.OpenFolder(ModsRoot);
            add.Click += (s, e) => AddMod();
            selAll.Click += (s, e) => _list.SelectAll(true);
            selNone.Click += (s, e) => _list.SelectAll(false);
            enableSel.Click += (s, e) => BatchSetEnabled(true);
            disableSel.Click += (s, e) => BatchSetEnabled(false);
            backupSel.Click += (s, e) => BatchBackup();
            removeSel.Click += (s, e) => BatchRemove();
            _list.SelectionChanged += (s, e) => UpdateSummary();
        }

        public override void Refresh()
        {
            _mods = ModLib.Load(Win.Paths);
            _dirValue.Text = ModsRoot;
            Fill();
        }

        private void Fill()
        {
            var items = new List<CheckItem>();
            foreach (ModItem m in _mods.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                bool on = m.Enabled && !m.Entries.All(e => ModLib.IsDisabled(ModsRoot, e));
                long bytes = ModLib.SizeOf(ModsRoot, m);
                items.Add(new CheckItem(
                    m.Name,
                    (on ? "已启用" : "已停用") + "　·　" + Fs.HumanBytes(bytes) + "　·　" + m.Entries.Count + " 个条目",
                    on ? "启用" : "停用",
                    on ? Theme.Good : Theme.Faint,
                    m));
            }
            _list.SetItems(items);
            UpdateSummary();

            List<string> rest = ModLib.Unclaimed(ModsRoot, _mods);
            if (rest.Count == 0)
            {
                _unclaimed.Text = "mods 目录里没有未归属的文件。";
                _unclaimed.ForeColor = Theme.Faint;
            }
            else
            {
                _unclaimed.Text = "有 " + rest.Count + " 个文件/目录没归到任何模组：" + string.Join("、", rest) +
                    "。它们照样会被内核读到；不确定是什么的话可以先备份再移除。";
                _unclaimed.ForeColor = Theme.Amber;
            }
        }

        private void UpdateSummary()
        {
            if (_summary == null || _list == null) return;
            int total = _list.Items.Count;
            int sel = _list.SelectedCount;
            _summary.Text = total == 0
                ? "还没有登记任何模组。点「添加」把模组文件放进来。"
                : "共 " + total + " 个，已选 " + sel + " 个。";
            _summary.ForeColor = Theme.Subtext;
        }

        private List<ModItem> Selected()
        {
            var picked = new List<ModItem>();
            foreach (CheckItem it in _list.Selected())
                if (it.Data is ModItem) picked.Add((ModItem)it.Data);
            return picked;
        }

        private void Save()
        {
            ModLib.Save(Win.Paths, _mods);
        }

        // ------------------------------------------------------------------ 操作

        private void BatchSetEnabled(bool on)
        {
            List<ModItem> picked = Selected();
            if (picked.Count == 0) { Win.SetStatus("先勾选要操作的模组。"); return; }
            foreach (ModItem m in picked) ModLib.SetEnabled(ModsRoot, m, on, Win.AppendLog);
            Save();
            Fill();
            Win.SetStatus((on ? "已启用 " : "已停用 ") + picked.Count + " 个模组。");
        }

        private void BatchBackup()
        {
            List<ModItem> picked = Selected();
            if (picked.Count == 0) { Win.SetStatus("先勾选要备份的模组。"); return; }
            string last = null;
            foreach (ModItem m in picked) last = ModLib.Backup(ModsRoot, Win.Paths.BackupsRoot, m, Win.AppendLog);
            Win.SetStatus("已备份 " + picked.Count + " 个模组" + (last == null ? "。" : "，最后一份在 " + last));
        }

        private void BatchRemove()
        {
            List<ModItem> picked = Selected();
            if (picked.Count == 0) { Win.SetStatus("先勾选要移除的模组。"); return; }

            string question = "要移除 " + picked.Count + " 个模组：" + string.Join("、", picked.Select(m => m.Name)) +
                "。\r\n会先整份备份到 backups\\mods，再把它们的文件从 mods 目录删干净。";
            if (SlateDialog.Confirm(this.Root, "移除模组", question, "备份并移除", "取消") != DialogResult.Yes) return;

            string last = null;
            foreach (ModItem m in picked)
            {
                last = ModLib.Remove(ModsRoot, Win.Paths.BackupsRoot, m, Win.AppendLog);
                _mods.Remove(m);
            }
            Save();
            Fill();
            Win.SetStatus("已移除 " + picked.Count + " 个模组" + (last == null ? "。" : "，备份在 " + Path.GetDirectoryName(last)));
        }

        private void AddMod()
        {
            string name;
            List<string> entries = PickPayload(out name);
            if (entries == null || entries.Count == 0) return;

            var item = new ModItem { Name = name, Enabled = true };
            foreach (string e in entries) item.Entries.Add(e);
            _mods.RemoveAll(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
            _mods.Add(item);
            Save();
            Fill();
            Win.SetStatus("已添加模组「" + name + "」（" + entries.Count + " 个条目）。");
        }

        /// <summary>选一个文件夹（或一组文件），把内容拷进 mods\，返回放进去了哪些顶层条目。</summary>
        private List<string> PickPayload(out string name)
        {
            name = null;
            var result = new List<string>();

            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选模组文件夹：文件夹里的内容会整个放进 mods 目录";
                if (dlg.ShowDialog() != DialogResult.OK) return null;
                string dir = dlg.SelectedPath;
                name = Path.GetFileName(dir.TrimEnd('\\'));
                if (string.IsNullOrEmpty(name)) { Win.SetStatus("这个文件夹没有名字。"); return null; }

                // 有的包把载荷放在 bin\ 里。
                string bin = Path.Combine(dir, "bin");
                string payload = Directory.Exists(bin) ? bin : dir;

                try
                {
                    if (!Directory.Exists(ModsRoot)) Directory.CreateDirectory(ModsRoot);
                    foreach (string entry in Directory.GetFileSystemEntries(payload))
                    {
                        string entryName = Path.GetFileName(entry);
                        if (string.Equals(entryName, ModLib.DisabledSuffix, StringComparison.OrdinalIgnoreCase)) continue;
                        string target = Path.Combine(ModsRoot, entryName);
                        if (Directory.Exists(entry)) CopyTree(entry, target);
                        else File.Copy(entry, target, true);
                        result.Add(entryName);
                    }
                }
                catch (Exception ex)
                {
                    Win.SetStatus("添加失败：" + ex.Message);
                    return null;
                }
            }
            return result;
        }

        private static void CopyTree(string source, string target)
        {
            if (!Directory.Exists(target)) Directory.CreateDirectory(target);
            foreach (string f in Directory.GetFiles(source))
                File.Copy(f, Path.Combine(target, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(source))
                CopyTree(d, Path.Combine(target, Path.GetFileName(d)));
        }
    }
}
