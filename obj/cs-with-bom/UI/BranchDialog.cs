using System;
using System.IO;
using System.Windows.Forms;
using VcManager.Core;

namespace VcManager.UI
{
    internal class BranchDialog : Form
    {
        private readonly string _sourceRoot;
        private TextBox _parentBox;
        private TextBox _nameBox;

        public BranchDialog(string sourceRoot)
        {
            _sourceRoot = sourceRoot;
            Text = "分支复制";
            Width = 600;
            Height = 320;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            Build();
        }

        private void Build()
        {
            Repo source = RepositoryManager.LoadRepo(_sourceRoot);
            Controls.Add(UiHelper.MakeLabel("来源库", 20, 18, 80, 22));
            Controls.Add(UiHelper.MakeLabel(source == null ? _sourceRoot : source.name + "  " + _sourceRoot, 100, 18, 470, 22));
            Controls.Add(UiHelper.MakeLabel("提示: 将完整复制全部历史版本和对象库；新库与源库完全独立。", 20, 48, 560, 40));

            Controls.Add(UiHelper.MakeLabel("目标父目录", 20, 100, 90, 22));
            _parentBox = new TextBox();
            _parentBox.Left = 110;
            _parentBox.Top = 97;
            _parentBox.Width = 370;
            _parentBox.Text = Path.GetDirectoryName(Path.GetFullPath(_sourceRoot));
            Controls.Add(_parentBox);
            Button browse = UiHelper.MakeButton("浏览", 490, 95, 80, 28);
            browse.Click += Browse_Click;
            Controls.Add(browse);

            Controls.Add(UiHelper.MakeLabel("新库名称", 20, 140, 90, 22));
            _nameBox = new TextBox();
            _nameBox.Left = 110;
            _nameBox.Top = 137;
            _nameBox.Width = 370;
            _nameBox.Text = (source == null ? "分支" : source.name) + "-分支";
            Controls.Add(_nameBox);

            Button create = UiHelper.MakeButton("复制为新分支", 360, 235, 130, 32);
            create.Click += Create_Click;
            Button close = UiHelper.MakeButton("关闭", 500, 235, 80, 32);
            close.DialogResult = DialogResult.Cancel;
            Controls.AddRange(new Control[] { create, close });
            CancelButton = close;
        }

        private void Browse_Click(object sender, EventArgs e)
        {
            string path = UiHelper.BrowseFolder("选择目标父目录", _parentBox.Text);
            if (path != null) _parentBox.Text = path;
        }

        private void Create_Click(object sender, EventArgs e)
        {
            string error;
            string target = RepositoryManager.BranchCopy(_sourceRoot, _parentBox.Text, _nameBox.Text, out error);
            if (error != null) { UiHelper.Error(error); return; }
            Repo copy = RepositoryManager.LoadRepo(target);
            UiHelper.Info("分支复制完成: " + target + "\n来源版本: " + (copy.origin == null || copy.origin.versionId == null ? "无" : copy.origin.versionId));
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
