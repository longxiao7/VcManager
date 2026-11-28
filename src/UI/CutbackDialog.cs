using System;
using System.Collections.Generic;
using System.Windows.Forms;
using VcManager.Core;

namespace VcManager.UI
{
    internal class CutbackDialog : Form
    {
        private readonly string _repoRoot;
        private ListView _list;
        private Label _infoLabel;
        private Button _discardButton;
        private Button _saveButton;

        public CutbackDialog(string repoRoot)
        {
            _repoRoot = repoRoot;
            Text = "切回当前工作";
            Width = 720;
            Height = 460;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Build();
            Load += CutbackDialog_Load;
        }

        private void Build()
        {
            _infoLabel = UiHelper.MakeLabel("正在检测外部修改...", 20, 16, 660, 60);
            Controls.Add(_infoLabel);
            _list = new ListView();
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.GridLines = true;
            _list.Left = 20;
            _list.Top = 84;
            _list.Width = 660;
            _list.Height = 280;
            _list.Columns.Add("路径", 300);
            _list.Columns.Add("修改类型", 100);
            _list.Columns.Add("说明", 220);
            Controls.Add(_list);

            _discardButton = UiHelper.MakeButton("放弃外部修改并恢复", 80, 380, 170, 34);
            _discardButton.Click += Discard_Click;
            _saveButton = UiHelper.MakeButton("保留外部修改另存", 270, 380, 170, 34);
            _saveButton.Click += Save_Click;
            Button cancel = UiHelper.MakeButton("取消", 460, 380, 100, 34);
            cancel.DialogResult = DialogResult.Cancel;
            Button logs = UiHelper.MakeButton("查看日志", 570, 380, 100, 34);
            logs.Click += Logs_Click;
            Controls.AddRange(new Control[] { _discardButton, _saveButton, cancel, logs });
            CancelButton = cancel;
        }

        private void CutbackDialog_Load(object sender, EventArgs e)
        {
            Repo repo = RepositoryManager.LoadRepo(_repoRoot);
            SessionInfo session = repo == null ? null : repo.currentSession;
            if (session == null) { UiHelper.Error("没有进行中的历史查看会话"); DialogResult = DialogResult.Cancel; Close(); return; }
            List<ExternalChange> changes = HistoryService.DetectChanges(_repoRoot, session);
            foreach (ExternalChange change in changes)
            {
                ListViewItem item = new ListViewItem(change.path);
                item.SubItems.Add(change.type);
                item.SubItems.Add(change.detail);
                _list.Items.Add(item);
            }
            _infoLabel.Text = changes.Count == 0
                ? "未检测到外部修改，可以直接恢复暂存工作区。"
                : "检测到 " + changes.Count + " 项外部修改。请选择处理方式；选择“保留”会另存到 .vcmanager/recovery/。";
        }

        private bool Apply(CutbackChoice choice)
        {
            string error;
            List<ExternalChange> changes;
            bool ok = HistoryService.Cutback(_repoRoot, choice, out error, out changes);
            if (!ok && error != null) { UiHelper.Error("切回失败: " + error); return false; }
            if (!ok) return false;
            UiHelper.Info("已切回当前工作" + (choice == CutbackChoice.SaveExternal ? "，外部修改已另存" : ""));
            DialogResult = DialogResult.OK;
            Close();
            return true;
        }

        private void Discard_Click(object sender, EventArgs e) { Apply(CutbackChoice.Discard); }

        private void Save_Click(object sender, EventArgs e)
        {
            if (!UiHelper.Confirm("保留外部修改", "外部修改会另存到 .vcmanager/recovery/，然后恢复暂存工作区。继续？")) return;
            Apply(CutbackChoice.SaveExternal);
        }

        private void Logs_Click(object sender, EventArgs e)
        {
            List<JournalEntry> entries = Core.AppContext.ReadJournal(_repoRoot);
            string text = "";
            int start = Math.Max(0, entries.Count - 30);
            for (int i = start; i < entries.Count; i++) text += entries[i].ts + " " + entries[i].op + " " + entries[i].status + "\r\n";
            UiHelper.Info(string.IsNullOrEmpty(text) ? "暂无日志" : text);
        }
    }
}
