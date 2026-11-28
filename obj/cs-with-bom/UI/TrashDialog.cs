using System;
using System.Windows.Forms;
using VcManager.Core;

namespace VcManager.UI
{
    internal class TrashDialog : Form
    {
        private readonly string _repoRoot;
        private ListView _list;
        private Button _restoreButton;
        private Button _purgeButton;

        public TrashDialog(string repoRoot)
        {
            _repoRoot = repoRoot;
            Text = "回收站";
            Width = 760;
            Height = 460;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            Build();
            Load += TrashDialog_Load;
        }

        private void Build()
        {
            _list = new ListView();
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.GridLines = true;
            _list.Left = 16;
            _list.Top = 16;
            _list.Width = 710;
            _list.Height = 330;
            _list.Columns.Add("版本短ID", 110);
            _list.Columns.Add("备注", 220);
            _list.Columns.Add("删除时间", 170);
            _list.Columns.Add("逻辑大小", 100);
            _list.Columns.Add("文件数", 70);
            _list.SelectedIndexChanged += List_SelectedIndexChanged;
            Controls.Add(_list);

            _restoreButton = UiHelper.MakeButton("恢复", 300, 365, 90, 32);
            _restoreButton.Click += Restore_Click;
            _purgeButton = UiHelper.MakeButton("彻底删除", 400, 365, 90, 32);
            _purgeButton.Click += Purge_Click;
            Button clear = UiHelper.MakeButton("清空回收站", 500, 365, 110, 32);
            clear.Click += Clear_Click;
            Button close = UiHelper.MakeButton("关闭", 620, 365, 80, 32);
            close.DialogResult = DialogResult.Cancel;
            Controls.AddRange(new Control[] { _restoreButton, _purgeButton, clear, close });
            CancelButton = close;
        }

        private void TrashDialog_Load(object sender, EventArgs e) { Reload(); }

        private void Reload()
        {
            _list.Items.Clear();
            foreach (VersionSummary version in TrashService.List(_repoRoot))
            {
                ListViewItem item = new ListViewItem(version.versionId.Substring(0, Math.Min(8, version.versionId.Length)));
                item.SubItems.Add(version.note);
                item.SubItems.Add(version.deletedAt);
                item.SubItems.Add(FileUtil.FormatSize(version.logicalSize));
                item.SubItems.Add(version.fileCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                item.Tag = version;
                _list.Items.Add(item);
            }
            List_SelectedIndexChanged(null, null);
        }

        private VersionSummary Selected()
        {
            return _list.SelectedItems.Count == 0 ? null : _list.SelectedItems[0].Tag as VersionSummary;
        }

        private void List_SelectedIndexChanged(object sender, EventArgs e)
        {
            bool has = Selected() != null;
            _restoreButton.Enabled = has;
            _purgeButton.Enabled = has;
        }

        private void Restore_Click(object sender, EventArgs e)
        {
            VersionSummary version = Selected();
            if (version == null) return;
            string error;
            if (!TrashService.Restore(_repoRoot, version.versionId, out error)) UiHelper.Error(error);
            Reload();
        }

        private void Purge_Click(object sender, EventArgs e)
        {
            VersionSummary version = Selected();
            if (version == null) return;
            if (!UiHelper.Confirm("彻底删除", "彻底删除后不可恢复，并会清理不再引用的对象。继续？")) return;
            if (UiHelper.Prompt("强确认", "请输入 彻底删除 确认:", "") != "彻底删除") return;
            string error;
            if (!TrashService.Purge(_repoRoot, version.versionId, out error)) UiHelper.Error(error);
            Reload();
        }

        private void Clear_Click(object sender, EventArgs e)
        {
            if (!UiHelper.Confirm("清空回收站", "将彻底删除回收站中所有版本，继续？")) return;
            if (UiHelper.Prompt("强确认", "请输入 清空 确认:", "") != "清空") return;
            TrashService.Clear(_repoRoot);
            Reload();
        }
    }
}
