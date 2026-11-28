using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using VcManager.Core;

namespace VcManager.UI
{
    internal class SnapshotDialog : Form
    {
        private readonly string _repoRoot;
        private TextBox _noteBox;
        private TextBox _tagsBox;
        private Label _hintLabel;
        private Label _progressLabel;
        private ProgressBar _progressBar;
        private Button _saveButton;
        private Button _cancelButton;
        private BackgroundWorker _worker;
        private CancellationTokenSource _cts;

        public SnapshotDialog(string repoRoot)
        {
            _repoRoot = repoRoot;
            Text = "保存快照";
            Width = 560;
            Height = 440;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            Build();
        }

        private void Build()
        {
            Controls.Add(UiHelper.MakeLabel("备注（必填）", 20, 20, 100, 22));
            _noteBox = new TextBox();
            _noteBox.Multiline = true;
            _noteBox.AcceptsReturn = true;
            _noteBox.ScrollBars = ScrollBars.Vertical;
            _noteBox.Left = 120;
            _noteBox.Top = 18;
            _noteBox.Width = 400;
            _noteBox.Height = 140;
            _noteBox.TextChanged += NoteBox_TextChanged;
            Controls.Add(_noteBox);

            _hintLabel = UiHelper.MakeLabel("备注不能为空", 120, 166, 300, 20);
            _hintLabel.ForeColor = Color.Red;
            Controls.Add(_hintLabel);

            Controls.Add(UiHelper.MakeLabel("标签（可选，逗号分隔）", 20, 200, 150, 22));
            _tagsBox = new TextBox();
            _tagsBox.Left = 170;
            _tagsBox.Top = 197;
            _tagsBox.Width = 350;
            Controls.Add(_tagsBox);

            Controls.Add(UiHelper.MakeLabel("内置忽略规则始终生效；自定义规则可在设置中追加", 20, 234, 510, 40));

            _progressBar = new ProgressBar();
            _progressBar.Left = 20;
            _progressBar.Top = 276;
            _progressBar.Width = 500;
            _progressBar.Height = 22;
            Controls.Add(_progressBar);

            _progressLabel = UiHelper.MakeLabel("准备就绪", 20, 306, 500, 40);
            Controls.Add(_progressLabel);

            _saveButton = UiHelper.MakeButton("保存快照", 330, 370, 90, 32);
            _saveButton.Click += SaveButton_Click;
            Button closeButton = UiHelper.MakeButton("关闭", 430, 370, 90, 32);
            closeButton.DialogResult = DialogResult.Cancel;
            _cancelButton = UiHelper.MakeButton("取消快照", 20, 370, 90, 32);
            _cancelButton.Enabled = false;
            _cancelButton.Click += CancelButton_Click;
            Controls.AddRange(new Control[] { _saveButton, closeButton, _cancelButton });
            CancelButton = closeButton;
            NoteBox_TextChanged(null, null);

            _worker = new BackgroundWorker();
            _worker.WorkerReportsProgress = true;
            _worker.DoWork += Worker_DoWork;
            _worker.ProgressChanged += Worker_ProgressChanged;
            _worker.RunWorkerCompleted += Worker_RunWorkerCompleted;
        }

        private void NoteBox_TextChanged(object sender, EventArgs e)
        {
            bool empty = string.IsNullOrWhiteSpace(_noteBox.Text);
            _hintLabel.Visible = empty;
            _saveButton.Enabled = !empty && !_worker.IsBusy;
        }

        private void SaveButton_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_noteBox.Text)) return;
            List<string> tags = new List<string>();
            foreach (string tag in _tagsBox.Text.Split(new char[] { ',', '，' }))
            {
                string value = tag.Trim();
                if (!string.IsNullOrEmpty(value)) tags.Add(value);
            }
            _cts = new CancellationTokenSource();
            _saveButton.Enabled = false;
            _noteBox.Enabled = false;
            _tagsBox.Enabled = false;
            _cancelButton.Enabled = true;
            _progressLabel.Text = "开始扫描...";
            _worker.RunWorkerAsync(new object[] { tags, _noteBox.Text });
        }

        private void CancelButton_Click(object sender, EventArgs e)
        {
            if (!UiHelper.Confirm("取消快照", "取消后本次快照不会保存，继续？")) return;
            if (_cts != null) _cts.Cancel();
            _progressLabel.Text = "正在取消并清理...";
            _cancelButton.Enabled = false;
        }

        private void Worker_DoWork(object sender, DoWorkEventArgs e)
        {
            object[] args = e.Argument as object[];
            List<string> tags = args == null ? null : args[0] as List<string>;
            string note = args == null || args.Length < 2 ? "" : args[1].ToString();
            string error;
            SnapshotProgressHandler handler = delegate(SnapshotProgress p)
            {
                _worker.ReportProgress(0, p);
            };
            VersionSummary summary = SnapshotService.Create(_repoRoot, note, tags, "manual", _cts.Token, handler, out error);
            e.Result = new object[] { summary, error };
        }

        private void Worker_ProgressChanged(object sender, ProgressChangedEventArgs e)
        {
            SnapshotProgress p = e.UserState as SnapshotProgress;
            if (p == null) return;
            _progressLabel.Text = p.stage + ": " + p.currentFile + " (" + p.processed + "/" + p.total + ", " + FileUtil.FormatSize(p.processedBytes) + ")";
            if (p.total > 0) _progressBar.Value = Math.Min(100, p.processed * 100 / p.total);
            else _progressBar.Style = ProgressBarStyle.Marquee;
        }

        private void Worker_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            _progressBar.Style = ProgressBarStyle.Blocks;
            _noteBox.Enabled = true;
            _tagsBox.Enabled = true;
            _cancelButton.Enabled = false;
            object[] result = e.Result as object[];
            if (result != null && result[0] is VersionSummary)
            {
                VersionSummary summary = (VersionSummary)result[0];
                UiHelper.Info("快照完成: " + summary.versionId.Substring(0, 8) + "，文件 " + summary.fileCount + " 个，新增占用 " + FileUtil.FormatSize(summary.storedSize));
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            string error = result != null && result[1] != null ? result[1].ToString() : "未知错误";
            if (error == "已取消") UiHelper.Info("快照已取消，未产生版本");
            else UiHelper.Error("快照失败: " + error);
            NoteBox_TextChanged(null, null);
            _progressLabel.Text = "可重试";
        }
    }
}
