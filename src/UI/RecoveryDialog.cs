using System;
using System.Collections.Generic;
using System.Windows.Forms;
using VcManager.Core;

namespace VcManager.UI
{
    internal class RecoveryDialog : Form
    {
        private readonly string _preferredRepo;
        private ListView _sessionList;
        private TextBox _detailBox;

        public RecoveryDialog(string repoRoot)
        {
            _preferredRepo = repoRoot;
            Text = "错误与恢复中心";
            Width = 760;
            Height = 520;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Build();
            Load += RecoveryDialog_Load;
        }

        private void Build()
        {
            _sessionList = new ListView();
            _sessionList.View = View.Details;
            _sessionList.FullRowSelect = true;
            _sessionList.GridLines = true;
            _sessionList.Left = 20;
            _sessionList.Top = 20;
            _sessionList.Width = 700;
            _sessionList.Height = 180;
            _sessionList.Columns.Add("版本库/会话", 420);
            _sessionList.Columns.Add("创建时间", 180);
            _sessionList.Columns.Add("库路径", 300);
            _sessionList.SelectedIndexChanged += SessionList_SelectedIndexChanged;
            Controls.Add(_sessionList);

            _detailBox = new TextBox();
            _detailBox.Multiline = true;
            _detailBox.ReadOnly = true;
            _detailBox.ScrollBars = ScrollBars.Vertical;
            _detailBox.Left = 20;
            _detailBox.Top = 220;
            _detailBox.Width = 700;
            _detailBox.Height = 200;
            Controls.Add(_detailBox);

            Button recover = UiHelper.MakeButton("恢复暂存", 20, 440, 110, 32);
            recover.Click += Recover_Click;
            Button keep = UiHelper.MakeButton("保留查看状态", 140, 440, 130, 32);
            keep.Click += Keep_Click;
            Button logs = UiHelper.MakeButton("查看日志", 280, 440, 100, 32);
            logs.Click += Logs_Click;
            Button clearLock = UiHelper.MakeButton("清除失效锁", 390, 440, 120, 32);
            clearLock.Click += ClearLock_Click;
            Button verify = UiHelper.MakeButton("校验对象", 520, 440, 100, 32);
            verify.Click += Verify_Click;
            Button close = UiHelper.MakeButton("关闭", 630, 440, 90, 32);
            close.DialogResult = DialogResult.Cancel;
            Controls.AddRange(new Control[] { recover, keep, logs, clearLock, verify, close });
            CancelButton = close;
        }

        private class SessionTag { public SessionInfo session; public string repoPath; }

        private void RecoveryDialog_Load(object sender, EventArgs e)
        {
            foreach (SessionInfo session in HistoryService.FindIncompleteSessions())
            {
                string path;
                string description = HistoryService.DescribeSession(session, out path);
                ListViewItem item = new ListViewItem(description);
                item.SubItems.Add(session.createdAt);
                item.SubItems.Add(path ?? "（路径失效）");
                item.Tag = new SessionTag { session = session, repoPath = path };
                _sessionList.Items.Add(item);
            }
            if (_sessionList.Items.Count == 0 && _preferredRepo != null)
            {
                _detailBox.Text = "当前没有未完成会话。\n日志目录: " + Core.AppContext.LogsDir + "\n数据目录: " + Core.AppContext.AppDataDir;
            }
        }

        private SessionTag Selected()
        {
            return _sessionList.SelectedItems.Count == 0 ? null : _sessionList.SelectedItems[0].Tag as SessionTag;
        }

        private void SessionList_SelectedIndexChanged(object sender, EventArgs e)
        {
            SessionTag tag = Selected();
            if (tag == null) return;
            _detailBox.Text = "会话ID: " + tag.session.sessionId + "\n模式: " + tag.session.mode + "\n状态: " + tag.session.status +
                "\n来源版本: " + tag.session.sourceVersionId + "\n库路径: " + tag.repoPath +
                "\n暂存文件数: " + tag.session.stagingManifest.entries.Count;
        }

        private void Recover_Click(object sender, EventArgs e)
        {
            SessionTag tag = Selected();
            if (tag == null || tag.repoPath == null) { UiHelper.Error("请选择有效的会话"); return; }
            if (!UiHelper.Confirm("恢复暂存", "将放弃历史查看状态并恢复切回前的工作区。继续？")) return;
            string error;
            List<ExternalChange> changes;
            if (!HistoryService.Cutback(tag.repoPath, CutbackChoice.Discard, out error, out changes)) { UiHelper.Error(error ?? "恢复失败"); return; }
            UiHelper.Info("已恢复暂存工作区");
            DialogResult = DialogResult.OK;
            Close();
        }

        private void Keep_Click(object sender, EventArgs e)
        {
            UiHelper.Info("已保留当前历史查看状态");
            DialogResult = DialogResult.OK;
            Close();
        }

        private void Logs_Click(object sender, EventArgs e)
        {
            SessionTag tag = Selected();
            string repo = tag == null ? _preferredRepo : tag.repoPath;
            if (repo == null) { UiHelper.Info("请先选择会话"); return; }
            List<JournalEntry> entries = Core.AppContext.ReadJournal(repo);
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            int start = Math.Max(0, entries.Count - 50);
            for (int i = start; i < entries.Count; i++)
            {
                text.Append(entries[i].ts).Append(" ").Append(entries[i].op).Append(" ").Append(entries[i].status).AppendLine();
            }
            _detailBox.Text = text.Length == 0 ? "暂无日志" : text.ToString();
        }

        private void ClearLock_Click(object sender, EventArgs e)
        {
            int count = 0;
            foreach (RepoIndexEntry entry in Core.AppContext.LoadRegistry().repos)
            {
                string path = RepositoryManager.ResolvePath(entry);
                if (path == null) continue;
                LockInfo info = LockManager.Get(path);
                if (info != null && LockManager.IsStale(info)) { LockManager.Release(path); count++; }
            }
            UiHelper.Info("已清除失效锁: " + count);
        }

        private void Verify_Click(object sender, EventArgs e)
        {
            SessionTag tag = Selected();
            string repo = tag == null ? _preferredRepo : tag.repoPath;
            if (repo == null) { UiHelper.Info("请先选择会话或版本库"); return; }
            Repo r = RepositoryManager.LoadRepo(repo);
            if (r == null) { UiHelper.Error("版本库无效"); return; }
            List<string> problems = new List<string>();
            foreach (VersionSummary summary in r.versions)
            {
                VersionManifest manifest = RepositoryManager.LoadManifest(repo, summary.versionId);
                if (manifest == null) { problems.Add("版本清单缺失: " + summary.versionId); continue; }
                string hash = SnapshotService.VerifyVersion(repo, manifest);
                if (hash != null) problems.Add("版本 " + summary.versionId + " 对象损坏: " + hash);
            }
            _detailBox.Text = problems.Count == 0 ? "所有版本对象校验通过" : string.Join("\r\n", problems.ToArray());
        }
    }
}
