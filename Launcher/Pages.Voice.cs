using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DoujieHub.Core;

namespace DoujieHub
{
    /// <summary>中文语音包（story000.rpf）的载入 / 替换 / 备份 / 还原。</summary>
    internal sealed class VoicePage : PageBase
    {
        private Label _stateValue;
        private Label _detailValue;
        private Label _sourceValue;
        private Label _noteValue;
        private SlateField _sourceField;
        private ListBox _backupList;
        private readonly List<VoicePack.Backup> _backups = new List<VoicePack.Backup>();
        private bool _autotestStarted;

        public VoicePage(MainWindow win) : base(win)
        {
        }

        private string SourcePath
        {
            get
            {
                string remembered = VoicePack.RememberedSource(Win.Paths);
                return string.IsNullOrEmpty(remembered) ? AutoFindSource() : remembered;
            }
        }

        protected override void BuildContent()
        {
            Watch(Win.Settings.GameDir);
            Watch(SourcePath);
            AddHeader("杂项", "语音包等附加文件。换上去之前会先把原文件备份，中途取消或失败都不会动原文件。");

            VoicePack.Info info = VoicePack.Probe(Win.Paths, Win.Settings.GameDir, SourcePath);

            // ---------------- status
            var status = new SlateCard("当前状态", "volume");
            var layout = new CardLayout(status);

            string headline;
            if (!info.TargetExists)
            {
                headline = "还没有可替换的文件";
            }
            else if (info.LooksPatched)
            {
                headline = "已载入中文语音包" + (string.IsNullOrEmpty(info.InstalledName) ? string.Empty : "：" + info.InstalledName);
            }
            else
            {
                headline = "当前是原版 story000.rpf";
            }

            _stateValue = layout.Block(headline, info.LooksPatched ? Theme.Good : Theme.Ink, Theme.Ui);

            var detail = new StringBuilder();
            if (!string.IsNullOrEmpty(info.Message)) detail.AppendLine(info.Message);
            if (info.TargetExists)
            {
                detail.AppendLine("游戏文件：" + info.TargetPath);
                detail.AppendLine("大小：" + Fs.HumanBytes(info.TargetSize));
            }
            if (!string.IsNullOrEmpty(info.InstalledAt))
            {
                detail.AppendLine("载入时间：" + info.InstalledAt +
                                  (string.IsNullOrEmpty(info.InstalledSize) ? string.Empty : "（" + Fs.HumanBytes(long.Parse(info.InstalledSize)) + "）"));
            }
            // 旧版本把备份放在启动器目录的 backups\voicepack\ 下，现在改成放在被替换的文件旁边。
            // 状态文件里可能还留着老路径，路径不存在就别显示，免得指向一个已经不在的文件夹。
            if (!string.IsNullOrEmpty(info.BackupDir) &&
                (File.Exists(info.BackupDir) || Directory.Exists(info.BackupDir)))
            {
                detail.AppendLine("原文件备份：" + info.BackupDir);
            }
            _detailValue = layout.Block(detail.ToString().TrimEnd(), Theme.Subtext, Theme.Small);

            layout.StartButtons();
            var rescan = layout.Button("重新检测", ButtonKind.Ghost, "refresh", 110, 30);
            var openPack = layout.Button("打开 pack 目录", ButtonKind.Ghost, "folder", 150, 30);
            var openBackups = layout.Button("打开备份目录", ButtonKind.Ghost, "folder", 150, 30);
            layout.EndButtons();
            layout.Note("「已载入」只按文件大小判断；装了别的包或被游戏更新换过文件时，用下面的「校验当前文件」做指纹比对。", Theme.Faint);
            Stack.AddCard(status, layout.Y);

            rescan.Click += (s, e) => { Win.SetStatus("语音包状态已刷新。"); Rebuild(); };
            openPack.Click += (s, e) =>
            {
                string dir = info.TargetExists ? Path.GetDirectoryName(info.TargetPath) : Path.Combine(Win.Settings.GameDir ?? string.Empty, "pack", "story000");
                if (Directory.Exists(dir)) Win.OpenFolder(dir);
                else Win.SetStatus("目录不存在：" + dir);
            };
            openBackups.Click += (s, e) =>
            {
                string dir = VoicePack.BackupRoot(Win.Settings.GameDir);
                if (string.IsNullOrEmpty(dir)) { Win.SetStatus("还没有设置游戏目录。"); return; }
                Fs.EnsureDir(dir);
                Win.OpenFolder(dir);
            };

            // ---------------- source
            var source = new SlateCard("语音包来源", "folder");
            layout = new CardLayout(source);
            layout.Text("文件", layout.X, layout.Y + Theme.Px(3), Theme.Px(60), Theme.Px(24), Theme.Dim, Theme.Small);
            _sourceField = new SlateField(false, false, false) { Text = info.SourcePath ?? string.Empty };
            layout.Put(_sourceField, layout.X + Theme.Px(66), layout.Y, layout.W - Theme.Px(66), Theme.Px(30));
            layout.Gap(38);

            _sourceValue = layout.Block(info.SourceExists
                    ? "已找到：" + info.SourcePath + "（" + Fs.HumanBytes(info.SourceSize) + "）"
                    : "还没有选语音包文件。点「自动查找」会在游戏目录旁边找带 story000.rpf 的配音 MOD 文件夹。",
                info.SourceExists ? Theme.Good : Theme.Amber, Theme.Small);

            layout.StartButtons();
            var pickFile = layout.Button("选择文件", ButtonKind.Secondary, "folder", 110, 32);
            var pickFolder = layout.Button("选择文件夹", ButtonKind.Ghost, "folder", 130, 32);
            var autoFind = layout.Button("自动查找", ButtonKind.Ghost, "search", 110, 32);
            layout.EndButtons();
            Stack.AddCard(source, layout.Y);

            pickFile.Click += (s, e) =>
            {
                using (var dialog = new OpenFileDialog())
                {
                    dialog.Title = "选择语音包 story000.rpf";
                    dialog.Filter = "RPF 文件 (*.rpf)|*.rpf|所有文件 (*.*)|*.*";
                    if (File.Exists(_sourceField.Text)) dialog.InitialDirectory = Path.GetDirectoryName(_sourceField.Text);
                    if (dialog.ShowDialog(this.Root) != DialogResult.OK) return;
                    SetSource(dialog.FileName);
                }
            };
            pickFolder.Click += (s, e) =>
            {
                using (var dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "选择配音 MOD 文件夹（里面要有 story000.rpf）";
                    dialog.ShowNewFolderButton = false;
                    if (dialog.ShowDialog(this.Root) != DialogResult.OK) return;
                    string found = FindPackIn(dialog.SelectedPath);
                    if (found == null)
                    {
                        SlateDialog.Info(this.Root, "没找到语音包", "这个文件夹里没有 story000.rpf：\n" + dialog.SelectedPath);
                        return;
                    }
                    SetSource(found);
                }
            };
            autoFind.Click += (s, e) =>
            {
                string found = AutoFindSource(true);
                if (found == null)
                {
                    Win.SetStatus("没在游戏目录旁边找到带 story000.rpf 的配音 MOD 文件夹。");
                    return;
                }
                SetSource(found);
            };
            _sourceField.Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                SetSource(_sourceField.Text.Trim());
            };
            _sourceField.Box.LostFocus += (s, e) =>
            {
                string text = _sourceField.Text.Trim();
                if (string.Equals(text, info.SourcePath ?? string.Empty, StringComparison.OrdinalIgnoreCase)) return;
                SetSource(text);
            };

            // ---------------- actions
            var actions = new SlateCard("载入 / 备份 / 还原", "swap");
            layout = new CardLayout(actions);
            _noteValue = layout.Block("载入会先检查游戏没在运行、磁盘空间够，然后把原文件改名进备份目录。", Theme.Dim, Theme.Small);

            layout.StartButtons();
            var install = layout.Button("载入并替换", ButtonKind.Primary, "download", 130, 34);
            var backupOnly = layout.Button("仅备份原文件", ButtonKind.Secondary, "save", 140, 34);
            var restore = layout.Button("还原原版", ButtonKind.Secondary, "swap", 120, 34);
            var verify = layout.Button("校验当前文件", ButtonKind.Ghost, "check", 140, 34);
            layout.EndButtons();
            layout.Note("20 GB 的包要拷几分钟；底部进度条旁的「取消」可以随时停，原文件不会被动。还原会把备份里的原版换回去，被换下的文件留在同一个备份目录里。", Theme.Faint);
            Stack.AddCard(actions, layout.Y);

            install.Click += (s, e) => Install(info);
            backupOnly.Click += (s, e) => BackupOnly(info);
            restore.Click += (s, e) => Restore(info);
            verify.Click += (s, e) => Verify(info);

            // ---------------- backups
            var backups = new SlateCard("备份管理", "list");
            layout = new CardLayout(backups);
            _backups.Clear();
            _backups.AddRange(VoicePack.ListBackups(Win.Settings.GameDir));

            _backupList = Widgets.List(layout.W, Theme.Px(5 * 30 + 6));
            foreach (VoicePack.Backup backup in _backups)
            {
                _backupList.Items.Add(Path.GetFileName(backup.File) + "　" +
                                      (backup.HasFile ? Fs.HumanBytes(backup.Size) : "（无 story000.rpf）"));
            }
            if (_backups.Count == 0) _backupList.Items.Add("（还没有备份）");
            layout.Put(Widgets.Frame(_backupList), layout.X, layout.Y, layout.W, _backupList.Height + 2);
            layout.Gap(_backupList.Height + 12);

            layout.StartButtons();
            var deleteBackup = layout.Button("删除选中的备份", ButtonKind.Ghost, "trash", 150, 32);
            var openSelected = layout.Button("打开选中的备份", ButtonKind.Ghost, "folder", 150, 32);
            layout.EndButtons();
            layout.Note("备份就放在游戏目录里被替换的那个文件旁边，靠改名识别（story000.rpf.<时间戳>.bak）。删掉备份就再也还原不回那个版本了。", Theme.Faint);
            Stack.AddCard(backups, layout.Y);

            deleteBackup.Click += (s, e) =>
            {
                VoicePack.Backup selected = SelectedBackup();
                if (selected == null) return;
                if (SlateDialog.Confirm(this.Root, "删除备份",
                        "会删掉这个备份文件：\n" + selected.File,
                        "删除", "取消", true) != DialogResult.Yes) return;

                VoicePack.Result result = VoicePack.DeleteBackup(selected.File);
                Win.SetStatus(result.Message);
                Win.AppendLog("语音包：" + result.Message);
                Rebuild();
            };
            openSelected.Click += (s, e) =>
            {
                VoicePack.Backup selected = SelectedBackup();
                if (selected == null) return;
                Win.OpenFolder(selected.Directory);
            };

            if (!_autotestStarted) RunVoiceAutotest();
        }

        public override void OnShown()
        {
            base.OnShown();
            if (!_autotestStarted) RunVoiceAutotest();
        }

        // ---------------------------------------------------------------- helpers

        private VoicePack.Backup SelectedBackup()
        {
            int index = _backupList == null ? -1 : _backupList.SelectedIndex;
            if (index < 0 || index >= _backups.Count)
            {
                Win.SetStatus("先在列表里选一个备份。");
                return null;
            }
            return _backups[index];
        }

        private void SetSource(string path)
        {
            VoicePack.RememberSource(Win.Paths, path ?? string.Empty);
            Win.SetStatus(File.Exists(path) ? "语音包来源已设为 " + path : "语音包来源已记录，但文件不存在。");
            Rebuild();
        }

        /// <summary>在目录里找 story000.rpf（只看两层，MOD 包通常就在根目录）。</summary>
        private static string FindPackIn(string root)
        {
            try
            {
                string direct = Path.Combine(root, "story000.rpf");
                if (File.Exists(direct)) return direct;

                foreach (string sub in Directory.GetDirectories(root))
                {
                    string candidate = Path.Combine(sub, "story000.rpf");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch (Exception)
            {
                // 目录读不到就当没有
            }
            return null;
        }

        /// <summary>在游戏目录及其上一级找带 story000.rpf 的配音 MOD 文件夹。</summary>
        private string AutoFindSource(bool announce)
        {
            try
            {
                string gameDir = Win.Settings.GameDir;
                if (string.IsNullOrEmpty(gameDir)) return null;

                // 默认载入目录：启动器根的 data\voicepack。把语音文件丢进去就能直接读到。
                string packDir = VoicePack.DefaultSourceDir(Win.Paths);
                if (!Directory.Exists(packDir)) { try { Directory.CreateDirectory(packDir); } catch (Exception) { } }

                var roots = new List<string> { packDir, gameDir };
                string parent = Path.GetDirectoryName(gameDir.TrimEnd('\\'));
                if (!string.IsNullOrEmpty(parent)) roots.Add(parent);

                foreach (string root in roots)
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (string dir in Directory.GetDirectories(root))
                    {
                        string name = Path.GetFileName(dir) ?? string.Empty;
                        bool looksLikePack = name.IndexOf("配音", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                             name.IndexOf("语音", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                             name.IndexOf("voice", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                             name.IndexOf("中文", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!looksLikePack) continue;

                        string found = FindPackIn(dir);
                        if (found != null) return found;
                    }
                }
            }
            catch (Exception)
            {
                // 找不到就交给用户手选
            }
            return null;
        }

        private string AutoFindSource()
        {
            return AutoFindSource(false);
        }

        // ---------------------------------------------------------------- actions

        private bool Ready(VoicePack.Info info, out string reason)
        {
            reason = null;
            if (Win.Busy)
            {
                reason = "有任务正在执行，请等它完成或点底部的「取消」后再试。";
                return false;
            }
            if (string.IsNullOrEmpty(info.GameDir) || !info.TargetExists)
            {
                reason = "游戏目录里没有 " + VoicePack.TargetRelative + "。";
                return false;
            }
            if (Win.IsGameRunning())
            {
                reason = "游戏正在运行，请先退出游戏再动 story000.rpf。";
                return false;
            }
            return true;
        }

        private async void Install(VoicePack.Info info)
        {
            string reason;
            if (!Ready(info, out reason))
            {
                Win.SetStatus(reason);
                return;
            }
            if (!info.SourceExists)
            {
                Win.SetStatus("先在上面选好语音包文件。");
                return;
            }

            if (SlateDialog.Confirm(this.Root, "载入中文语音包",
                    "会做三件事：\n" +
                    "1. 把语音包拷到 " + info.TargetPath + " 旁边的临时文件\n" +
                    "2. 把现在的 story000.rpf（" + Fs.HumanBytes(info.TargetSize) + "）改名进备份目录\n" +
                    "3. 把临时文件改名成 story000.rpf\n\n" +
                    "语音包：" + info.SourcePath + "（" + Fs.HumanBytes(info.SourceSize) + "）",
                    "载入", "取消", false) != DialogResult.Yes) return;

            CancellationToken token = Win.BeginRun("正在载入中文语音包…");
            try
            {
                VoicePack.Result result = await Task.Run(() => VoicePack.Install(Win.Paths, info.GameDir, info.SourcePath,
                    (done, total) => Win.ReportProgress(total > 0 ? (double)done / total : 0,
                        "正在拷贝语音包 " + Fs.HumanBytes(done) + " / " + Fs.HumanBytes(total), done, total),
                    () => token.IsCancellationRequested,
                    Win.AppendLog), token);

                Win.SetStatus(result.Message);
                if (result.Ok) Win.AppendLog("语音包：载入完成，原文件备份在 " + result.BackupDir);
            }
            catch (Exception ex)
            {
                Win.SetStatus("载入语音包失败：" + ex.Message);
                Win.AppendLog("语音包：载入失败：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
                Rebuild();
            }
        }

        private async void BackupOnly(VoicePack.Info info)
        {
            string reason;
            if (!Ready(info, out reason))
            {
                Win.SetStatus(reason);
                return;
            }

            CancellationToken token = Win.BeginRun("正在备份原版 story000.rpf…");
            try
            {
                VoicePack.Result result = await Task.Run(() => VoicePack.BackupOnly(Win.Paths, info.GameDir,
                    (done, total) => Win.ReportProgress(total > 0 ? (double)done / total : 0,
                        "正在备份 " + Fs.HumanBytes(done) + " / " + Fs.HumanBytes(total), done, total),
                    () => token.IsCancellationRequested,
                    Win.AppendLog), token);

                Win.SetStatus(result.Message);
            }
            catch (Exception ex)
            {
                Win.SetStatus("备份失败：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
                Rebuild();
            }
        }

        private async void Restore(VoicePack.Info info)
        {
            string reason;
            if (!Ready(info, out reason))
            {
                Win.SetStatus(reason);
                return;
            }

            string backupFile = info.BackupDir;
            if (string.IsNullOrEmpty(backupFile) || !File.Exists(backupFile))
            {
                VoicePack.Backup newest = _backups.FirstOrDefault(b => b.HasFile);
                if (newest == null)
                {
                    Win.SetStatus("没有可用的备份。");
                    return;
                }
                backupFile = newest.File;
            }

            if (SlateDialog.Confirm(this.Root, "还原原版",
                    "会用这个备份换回游戏目录：\n" + backupFile + "\n\n" +
                    "当前这个文件会被改名留在旁边（文件名带 before-restore），不会丢。",
                    "还原", "取消", false) != DialogResult.Yes) return;

            Win.BeginRun("正在还原原版 story000.rpf…");
            try
            {
                VoicePack.Result result = await Task.Run(() => VoicePack.Restore(Win.Paths, info.GameDir, backupFile, Win.AppendLog));
                Win.SetStatus(result.Message);
            }
            catch (Exception ex)
            {
                Win.SetStatus("还原失败：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
                Rebuild();
            }
        }

        private async void Verify(VoicePack.Info info)
        {
            if (Win.Busy)
            {
                Win.SetStatus("有任务正在执行，请等它完成或点底部的「取消」后再试。");
                return;
            }
            if (!info.TargetExists)
            {
                Win.SetStatus("没有可校验的文件。");
                return;
            }

            Win.BeginRun("正在校验 story000.rpf…");
            try
            {
                VoicePack.Result result = await Task.Run(() => VoicePack.Verify(info));
                Win.SetStatus(result.Message);
            }
            catch (Exception ex)
            {
                Win.SetStatus("校验失败：" + ex.Message);
            }
            finally
            {
                Win.EndRun();
            }
        }

        // ---------------------------------------------------------------- self test

        /// <summary>
        /// 自检（LARP_LAUNCHER_AUTOTEST=voice）：在沙盒里造一个假的游戏目录和假的语音包，把
        /// 载入 → 校验 → 还原 → 取消 全流程跑一遍，不碰真实的 story000.rpf。
        /// </summary>
        private void RunVoiceAutotest()
        {
            string autotest = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST");
            if (string.IsNullOrEmpty(autotest) || autotest.IndexOf("voice", StringComparison.OrdinalIgnoreCase) < 0) return;
            _autotestStarted = true;

            var timer = new System.Windows.Forms.Timer { Interval = 2500 };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                timer.Dispose();

                var text = new StringBuilder();
                string sandbox = Path.Combine(Win.Paths.ExeDir, "autotest", "voice");
                var created = new List<string>();
                try
                {
                    if (Directory.Exists(sandbox)) Fs.TryDeleteDirectory(sandbox);
                    string game = Path.Combine(sandbox, "game");
                    string packDir = Path.Combine(game, "pack", "story000");
                    Fs.EnsureDir(packDir);
                    string target = Path.Combine(packDir, "story000.rpf");
                    string mod = Path.Combine(sandbox, "mod-story000.rpf");
                    Fs.WriteAllTextAtomic(target, new string('a', 4096));
                    File.WriteAllBytes(mod, Enumerable.Range(0, 8192).Select(i => (byte)(i % 251)).ToArray());

                    var paths = Win.Paths;
                    text.AppendLine("target   : " + target);
                    text.AppendLine("mod      : " + mod);

                    VoicePack.Info before = VoicePack.Probe(paths, game, mod);
                    text.AppendLine("probe    : exists=" + before.TargetExists + " size=" + before.TargetSize +
                                    " source=" + before.SourceExists + " patched=" + before.LooksPatched);

                    VoicePack.Result install = VoicePack.Install(paths, game, mod, null, null, null);
                    if (!string.IsNullOrEmpty(install.BackupDir)) created.Add(install.BackupDir);
                    text.AppendLine("install  : ok=" + install.Ok + " " + install.Message);

                    VoicePack.Info after = VoicePack.Probe(paths, game, mod);
                    text.AppendLine("after    : size=" + after.TargetSize + " patched=" + after.LooksPatched +
                                    " backup=" + after.BackupDir);

                    VoicePack.Result verify = VoicePack.Verify(after);
                    text.AppendLine("verify   : ok=" + verify.Ok + " " + verify.Message);

                    VoicePack.Result restore = VoicePack.Restore(paths, game, after.BackupDir, null);
                    text.AppendLine("restore  : ok=" + restore.Ok + " " + restore.Message);

                    VoicePack.Info reverted = VoicePack.Probe(paths, game, mod);
                    text.AppendLine("reverted : size=" + reverted.TargetSize + " patched=" + reverted.LooksPatched);

                    VoicePack.Result cancelled = VoicePack.Install(paths, game, mod, null, () => true, null);
                    text.AppendLine("cancel   : cancelled=" + cancelled.Cancelled + " " + cancelled.Message);
                    text.AppendLine("intact   : " + (new FileInfo(target).Length == 4096));

                    bool pass = install.Ok && after.TargetSize == 8192 && after.LooksPatched && verify.Ok &&
                                restore.Ok && reverted.TargetSize == 4096 && !reverted.LooksPatched &&
                                cancelled.Cancelled && new FileInfo(target).Length == 4096;
                    text.AppendLine("RESULT   : " + (pass ? "PASS" : "FAIL"));
                }
                catch (Exception ex)
                {
                    text.AppendLine("EXCEPTION: " + ex);
                }
                finally
                {
                    try
                    {
                        if (Directory.Exists(sandbox)) Fs.TryDeleteDirectory(sandbox);
                        foreach (string dir in created)
                            if (Directory.Exists(dir)) Fs.TryDeleteDirectory(dir);
                        VoicePack.ClearState(Win.Paths);
                    }
                    catch (Exception) { /* 沙盒清不掉不影响结论 */ }
                }

                string path = Environment.GetEnvironmentVariable("LARP_LAUNCHER_AUTOTEST_OUT");
                if (string.IsNullOrEmpty(path)) path = Path.Combine(Win.Paths.LauncherLogsDir, "voice-report.txt");
                Fs.EnsureParent(path);
                File.WriteAllText(path, text.ToString());
                Win.SetStatus("语音包自检完成。");
            };
            timer.Start();
        }
    }
}
