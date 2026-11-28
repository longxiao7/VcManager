using System;
using System.Drawing;
using System.Windows.Forms;
using VcManager.Core;
using VcManager.UI;

namespace VcManager.UI
{
    internal class RepoForm : Form
    {
        private readonly string _repoRoot;
        private ListView _versionList;
        private TextBox _detailBox;
        private Panel _historyPanel;
        private Label _historyLabel;
        private StatusStrip _statusStrip;
        private ToolStripStatusLabel _statusLabel;
        private Button _snapshotButton;
        private Button _viewButton;
        private Button _cutbackButton;
        private Button _exportButton;
        private Button _deleteButton;
        private Button _branchButton;
        private Button _trashButton;
        private VersionSummary _currentVersion;

        public RepoForm(string repoRoot)
        {
            _repoRoot = repoRoot;
            Repo repo = RepositoryManager.LoadRepo(_repoRoot);
            Text = (repo == null ? "版本库" : repo.name) + " - 版本管理";
            Width = 1120;
            Height = 680;
            MinimumSize = new Size(820, 520);
            StartPosition = FormStartPosition.CenterParent;
            Build();
            Load += RepoForm_Load;
        }

        private void Build()
        {
            _statusStrip = new StatusStrip();
            _statusLabel = new ToolStripStatusLabel();
            _statusLabel.Spring = true;
            _statusStrip.Items.Add(_statusLabel);

            _historyPanel = new Panel();
            _historyPanel.Dock = DockStyle.Top;
            _historyPanel.Height = 32;
            _historyPanel.BackColor = Color.LightYellow;
            _historyLabel = UiHelper.MakeLabel("正在查看历史版本（只读）", 10, 6, 900, 22);
            _historyPanel.Controls.Add(_historyLabel);

            _versionList = new ListView();
            _versionList.Dock = DockStyle.Fill;
            _versionList.View = View.Details;
            _versionList.FullRowSelect = true;
            _versionList.MultiSelect = false;
            _versionList.GridLines = true;
            _versionList.Font = new Font("Microsoft YaHei", 9f);
            _versionList.Columns.Add("时间", 130);
            _versionList.Columns.Add("备注", 200);
            _versionList.Columns.Add("逻辑大小", 90);
            _versionList.Columns.Add("文件数", 70);
            _versionList.Columns.Add("版本ID", 90);
            _versionList.SelectedIndexChanged += VersionList_SelectedIndexChanged;
            Controls.Add(_versionList);

            Panel detailPanel = new Panel();
            detailPanel.Dock = DockStyle.Right;
            detailPanel.Width = 420;
            Label title = UiHelper.MakeLabel("版本详情", 10, 8, 220, 22);
            title.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            _detailBox = new TextBox();
            _detailBox.Multiline = true;
            _detailBox.ReadOnly = true;
            _detailBox.ScrollBars = ScrollBars.Vertical;
            _detailBox.Left = 10;
            _detailBox.Top = 34;
            _detailBox.Width = 380;
            _detailBox.Height = 520;
            _detailBox.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _detailBox.Font = new Font("Microsoft YaHei", 9f);
            detailPanel.Controls.Add(title);
            detailPanel.Controls.Add(_detailBox);
            Controls.Add(detailPanel);

            Panel buttonPanel = new Panel();
            buttonPanel.Dock = DockStyle.Top;
            buttonPanel.Height = 52;
            _snapshotButton = UiHelper.MakeButton("保存快照", 10, 10, 90, 32);
            _viewButton = UiHelper.MakeButton("临时查看", 108, 10, 90, 32);
            _cutbackButton = UiHelper.MakeButton("切回当前", 206, 10, 90, 32);
            _exportButton = UiHelper.MakeButton("导出版本", 304, 10, 90, 32);
            _deleteButton = UiHelper.MakeButton("删除版本", 402, 10, 90, 32);
            _branchButton = UiHelper.MakeButton("分支复制", 500, 10, 90, 32);
            _trashButton = UiHelper.MakeButton("回收站", 598, 10, 90, 32);
            Button closeButton = UiHelper.MakeButton("关闭", 880, 10, 90, 32);
            closeButton.DialogResult = DialogResult.Cancel;
            _snapshotButton.Click += SnapshotButton_Click;
            _viewButton.Click += ViewButton_Click;
            _cutbackButton.Click += CutbackButton_Click;
            _exportButton.Click += ExportButton_Click;
            _deleteButton.Click += DeleteButton_Click;
            _branchButton.Click += BranchButton_Click;
            _trashButton.Click += TrashButton_Click;
            buttonPanel.Controls.AddRange(new Control[] { _snapshotButton, _viewButton, _cutbackButton, _exportButton, _deleteButton, _branchButton, _trashButton, closeButton });

            Controls.Add(_statusStrip);
            Controls.Add(_historyPanel);
            Controls.Add(buttonPanel);
            CancelButton = closeButton;
        }

        private void RepoForm_Load(object sender, EventArgs e)
        {
            UpdateStatus("库路径: " + _repoRoot);
            LoadVersions();
            UpdateButtons();
        }

        private void LoadVersions()
        {
            _versionList.Items.Clear();
            _detailBox.Clear();
            _currentVersion = null;
            foreach (VersionSummary version in RepositoryManager.Versions(_repoRoot, false))
            {
                _versionList.Items.Add(UiHelper.VersionItem(version));
            }
            if (_versionList.Items.Count > 0) _versionList.Items[0].Selected = true;
            UpdateButtons();
        }

        private void VersionList_SelectedIndexChanged(object sender, EventArgs e)
        {
            _currentVersion = null;
            if (_versionList.SelectedItems.Count == 0) { _detailBox.Clear(); UpdateButtons(); return; }
            _currentVersion = _versionList.SelectedItems[0].Tag as VersionSummary;
            ShowVersionDetail();
            UpdateButtons();
        }

        private void ShowVersionDetail()
        {
            if (_currentVersion == null) { _detailBox.Clear(); return; }
            VersionManifest manifest = RepositoryManager.LoadManifest(_repoRoot, _currentVersion.versionId);
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            text.AppendLine("版本ID: " + _currentVersion.versionId);
            text.AppendLine("短ID: " + (_currentVersion.versionId.Length > 8 ? _currentVersion.versionId.Substring(0, 8) : _currentVersion.versionId));
            text.AppendLine("创建时间: " + _currentVersion.createdAt);
            text.AppendLine("备注: " + _currentVersion.note);
            text.AppendLine("标签: " + string.Join(", ", _currentVersion.tags.ToArray()));
            text.AppendLine("来源: " + _currentVersion.sourceType);
            text.AppendLine("逻辑大小: " + FileUtil.FormatSize(_currentVersion.logicalSize));
            text.AppendLine("新增存储: " + FileUtil.FormatSize(_currentVersion.storedSize));
            text.AppendLine("文件数: " + _currentVersion.fileCount);
            text.AppendLine("内容哈希: " + (_currentVersion.contentDigest == null ? "" : _currentVersion.contentDigest.Substring(0, Math.Min(16, _currentVersion.contentDigest.Length))));
            if (manifest != null)
            {
                text.AppendLine();
                text.AppendLine("空目录: " + manifest.emptyDirs.Count);
                text.AppendLine("跳过项: " + manifest.skipped.Count);
                text.AppendLine("文件清单（前 20 项）:");
                int count = 0;
                foreach (FileEntry entry in manifest.entries)
                {
                    if (count++ >= 20) { text.AppendLine("  ..."); break; }
                    text.AppendLine("  " + entry.path + "  " + FileUtil.FormatSize(entry.size));
                }
            }
            _detailBox.Text = text.ToString();
        }

        private bool IsHistoryMode()
        {
            return HistoryService.IsHistoryMode(_repoRoot);
        }

        private void UpdateButtons()
        {
            bool history = IsHistoryMode();
            bool hasVersion = _currentVersion != null;
            _snapshotButton.Enabled = !history;
            _viewButton.Enabled = hasVersion && !history;
            _cutbackButton.Enabled = history;
            _exportButton.Enabled = hasVersion && !history;
            _deleteButton.Enabled = hasVersion && !history;
            _branchButton.Enabled = !history;
            _historyPanel.Visible = history;
            if (history)
            {
                Repo repo = RepositoryManager.LoadRepo(_repoRoot);
                SessionInfo session = repo == null ? null : repo.currentSession;
                VersionManifest manifest = session == null ? null : RepositoryManager.LoadManifest(_repoRoot, session.sourceVersionId);
                _historyLabel.Text = "正在查看历史版本「" + (manifest == null ? "" : manifest.note) + "」（只读）—— 请切回当前工作";
            }
        }

        private void UpdateStatus(string message)
        {
            _statusLabel.Text = message;
        }

        private void SnapshotButton_Click(object sender, EventArgs e)
        {
            SnapshotDialog dialog = new SnapshotDialog(_repoRoot);
            if (dialog.ShowDialog(this) == DialogResult.OK) LoadVersions();
        }

        private void ViewButton_Click(object sender, EventArgs e)
        {
            if (_currentVersion == null || IsHistoryMode()) return;
            if (!UiHelper.Confirm("临时查看", "将替换工作区为历史版本并进入只读模式，切回前会自动暂存当前文件。继续？")) return;
            string error;
            SessionInfo session = HistoryService.Enter(_repoRoot, _currentVersion.versionId, out error);
            if (error != null) { UiHelper.Error(error); return; }
            LoadVersions();
            UpdateButtons();
            UiHelper.Info("已进入历史查看模式，会话: " + session.sessionId);
        }

        private void CutbackButton_Click(object sender, EventArgs e)
        {
            if (!IsHistoryMode()) return;
            CutbackDialog dialog = new CutbackDialog(_repoRoot);
            if (dialog.ShowDialog(this) == DialogResult.OK) LoadVersions();
        }

        private void ExportButton_Click(object sender, EventArgs e)
        {
            if (_currentVersion == null || IsHistoryMode()) return;
            ExportDialog dialog = new ExportDialog(_repoRoot, _currentVersion.versionId);
            dialog.ShowDialog(this);
        }

        private void DeleteButton_Click(object sender, EventArgs e)
        {
            if (_currentVersion == null || IsHistoryMode()) return;
            if (!UiHelper.Confirm("软删除版本", "将版本「" + _currentVersion.note + "」移入回收站，继续？")) return;
            string error;
            if (!TrashService.SoftDelete(_repoRoot, _currentVersion.versionId, out error)) { UiHelper.Error(error); return; }
            LoadVersions();
        }

        private void BranchButton_Click(object sender, EventArgs e)
        {
            BranchDialog dialog = new BranchDialog(_repoRoot);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        private void TrashButton_Click(object sender, EventArgs e)
        {
            TrashDialog dialog = new TrashDialog(_repoRoot);
            dialog.ShowDialog(this);
            LoadVersions();
        }
    }
}
