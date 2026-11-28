using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows.Forms;
using VcManager.Core;

namespace VcManager.UI
{
    internal class ImportDialog : Form
    {
        private readonly string _packagePath;
        private readonly string _targetParent;
        private string _extractDir;
        private PackageManifest _package;
        private string _existingRoot;
        private ComboBox _strategyBox;
        private DataGridView _conflictGrid;
        private BindingList<ImportConflict> _conflicts;
        private Label _infoLabel;
        private bool _imported;

        public ImportDialog(string packagePath, string targetParent)
        {
            _packagePath = packagePath;
            _targetParent = targetParent;
            Text = "导入版本包";
            Width = 760;
            Height = 560;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Build();
            Load += ImportDialog_Load;
            FormClosing += ImportDialog_FormClosing;
        }

        private void Build()
        {
            _infoLabel = UiHelper.MakeLabel("正在校验包...", 20, 16, 700, 80);
            Controls.Add(_infoLabel);

            Controls.Add(UiHelper.MakeLabel("重名处理", 20, 106, 80, 22));
            _strategyBox = new ComboBox();
            _strategyBox.Left = 100;
            _strategyBox.Top = 103;
            _strategyBox.Width = 220;
            _strategyBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _strategyBox.Items.AddRange(new object[] { "新建", "合并", "覆盖" });
            _strategyBox.SelectedIndex = 0;
            _strategyBox.SelectedIndexChanged += StrategyBox_SelectedIndexChanged;
            Controls.Add(_strategyBox);

            _conflictGrid = new DataGridView();
            _conflictGrid.Left = 20;
            _conflictGrid.Top = 140;
            _conflictGrid.Width = 700;
            _conflictGrid.Height = 300;
            _conflictGrid.AllowUserToAddRows = false;
            _conflictGrid.ReadOnly = false;
            _conflictGrid.Visible = false;
            Controls.Add(_conflictGrid);

            Button import = UiHelper.MakeButton("导入", 560, 475, 90, 32);
            import.Click += Import_Click;
            Button cancel = UiHelper.MakeButton("取消", 660, 475, 80, 32);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.AddRange(new Control[] { import, cancel });
            CancelButton = cancel;
        }

        private void ImportDialog_Load(object sender, EventArgs e)
        {
            string error;
            List<string> issues;
            _extractDir = TransferService.ExtractPackage(_packagePath, out _package, out issues, out error);
            if (error != null || _package == null)
            {
                UiHelper.Error("包校验失败: " + (error ?? "清单无效"));
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            string message = "包: " + (_package.repoName ?? _package.repoId) + "，版本 " + _package.versionsCount + " 个，对象 " + _package.objectsCount + " 个";
            if (issues.Count > 0)
            {
                message += "\n\n校验问题 (" + issues.Count + " 项):\n" + string.Join("\n", issues.ToArray());
                if (!UiHelper.Confirm("包校验失败", message + "\n\n是否尝试导入未损坏部分？")) { DialogResult = DialogResult.Cancel; Close(); return; }
            }
            _infoLabel.Text = message;

            RepoIndexEntry entry = RepositoryManager.FindByRepoId(_package.repoId);
            if (entry != null) _existingRoot = RepositoryManager.ResolvePath(entry);
            if (_existingRoot == null)
            {
                _strategyBox.SelectedIndex = 0;
                _strategyBox.Enabled = false;
            }
            else
            {
                _strategyBox.SelectedIndex = 2;
            }
            UpdateConflictGrid();
        }

        private void StrategyBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateConflictGrid();
        }

        private void UpdateConflictGrid()
        {
            string strategy = _strategyBox.SelectedItem == null ? "新建" : _strategyBox.SelectedItem.ToString();
            bool show = strategy == "合并" && _existingRoot != null && _extractDir != null;
            _conflictGrid.Visible = show;
            if (!show) return;

            List<ImportConflict> conflicts = TransferService.GetConflicts(_extractDir, _existingRoot);
            _conflicts = new BindingList<ImportConflict>(conflicts);
            _conflictGrid.AutoGenerateColumns = false;
            _conflictGrid.Columns.Clear();
            _conflictGrid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "versionId", HeaderText = "版本ID", Width = 180, ReadOnly = true });
            _conflictGrid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "createdAt", HeaderText = "时间", Width = 140, ReadOnly = true });
            _conflictGrid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "note", HeaderText = "备注", Width = 200, ReadOnly = true });
            _conflictGrid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = "fileCount", HeaderText = "文件数", Width = 70, ReadOnly = true });
            DataGridViewComboBoxColumn choice = new DataGridViewComboBoxColumn();
            choice.DataPropertyName = "choice";
            choice.HeaderText = "处理方式";
            choice.Width = 110;
            choice.Items.AddRange(new object[] { "skip", "newId", "overwrite" });
            _conflictGrid.Columns.Add(choice);
            _conflictGrid.DataSource = _conflicts;
            if (conflicts.Count == 0) _infoLabel.Text += "\n没有版本 ID 冲突";
        }

        private void Import_Click(object sender, EventArgs e)
        {
            if (_extractDir == null) { UiHelper.Error("包尚未就绪"); return; }
            string strategy = _strategyBox.SelectedItem == null ? "新建" : _strategyBox.SelectedItem.ToString();
            string code = strategy == "合并" ? "merge" : (strategy == "覆盖" ? "overwrite" : "new");
            Dictionary<string, string> choices = new Dictionary<string, string>();
            if (_conflicts != null)
            {
                foreach (ImportConflict conflict in _conflicts)
                {
                    if (string.IsNullOrEmpty(conflict.choice)) { UiHelper.Error("请为每条冲突版本选择处理方式"); return; }
                    choices[conflict.versionId] = conflict.choice;
                }
            }
            if (strategy == "覆盖" && !UiHelper.Confirm("覆盖确认", "原库会先备份到备份目录，然后被替换。继续？")) return;
            if (strategy == "合并") UiHelper.Info("合并只合并版本历史，不会覆盖当前工作区");

            string error;
            List<string> warnings;
            bool ok = TransferService.Import(_extractDir, _targetParent, code, choices, out error, out warnings);
            if (!ok) { UiHelper.Error("导入失败: " + error); return; }
            if (warnings.Count > 0) UiHelper.Info(string.Join("\n", warnings.ToArray()));
            else UiHelper.Info("导入完成");
            _imported = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ImportDialog_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_imported && !string.IsNullOrEmpty(_extractDir))
            {
                try { FileUtil.DeleteTree(_extractDir); } catch { }
            }
        }
    }
}
