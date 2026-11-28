using System;
using System.IO;
using System.Windows.Forms;
using VcManager.Core;

namespace VcManager.UI
{
    internal class ExportDialog : Form
    {
        private readonly string _repoRoot;
        private readonly string _versionId;
        private TextBox _pathBox;
        private CheckBox _workingCheck;
        private CheckBox _stagingCheck;
        private RadioButton _repoPackRadio;
        private RadioButton _versionPackRadio;
        private Label _reportLabel;

        public ExportDialog(string repoRoot, string versionId)
        {
            _repoRoot = repoRoot;
            _versionId = versionId;
            Text = "导出版本包";
            Width = 620;
            Height = 360;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            Build();
        }

        private void Build()
        {
            Repo repo = RepositoryManager.LoadRepo(_repoRoot);
            Controls.Add(UiHelper.MakeLabel("导出内容", 20, 18, 100, 22));
            _repoPackRadio = new RadioButton();
            _repoPackRadio.Text = "完整版本库包 (.vcpack)";
            _repoPackRadio.Left = 120;
            _repoPackRadio.Top = 16;
            _repoPackRadio.Width = 240;
            _repoPackRadio.Checked = true;
            _versionPackRadio = new RadioButton();
            _versionPackRadio.Text = "当前单版本包 (.vcverpack)";
            _versionPackRadio.Left = 120;
            _versionPackRadio.Top = 42;
            _versionPackRadio.Width = 240;
            Controls.AddRange(new Control[] { _repoPackRadio, _versionPackRadio });

            _workingCheck = new CheckBox();
            _workingCheck.Text = "包含当前工作区未快照文件";
            _workingCheck.Left = 20;
            _workingCheck.Top = 82;
            _workingCheck.Width = 280;
            _stagingCheck = new CheckBox();
            _stagingCheck.Text = "包含 staging 暂存区";
            _stagingCheck.Left = 320;
            _stagingCheck.Top = 82;
            _stagingCheck.Width = 260;
            Controls.AddRange(new Control[] { _workingCheck, _stagingCheck });

            Controls.Add(UiHelper.MakeLabel("导出路径", 20, 122, 80, 22));
            _pathBox = new TextBox();
            _pathBox.Left = 100;
            _pathBox.Top = 119;
            _pathBox.Width = 400;
            _pathBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), (repo == null ? "repo" : repo.name) + ".vcpack");
            Controls.Add(_pathBox);
            Button browse = UiHelper.MakeButton("浏览", 510, 117, 70, 28);
            browse.Click += Browse_Click;
            Controls.Add(browse);

            _reportLabel = UiHelper.MakeLabel("", 20, 165, 560, 80);
            Controls.Add(_reportLabel);

            Button export = UiHelper.MakeButton("导出", 390, 275, 90, 32);
            export.Click += Export_Click;
            Button close = UiHelper.MakeButton("关闭", 490, 275, 90, 32);
            close.DialogResult = DialogResult.Cancel;
            Controls.AddRange(new Control[] { export, close });
            CancelButton = close;
        }

        private void Browse_Click(object sender, EventArgs e)
        {
            string path = UiHelper.BrowseSaveFile("选择导出路径", _repoPackRadio.Checked ? "版本库包 (*.vcpack)|*.vcpack" : "单版本包 (*.vcverpack)|*.vcverpack", Path.GetFileName(_pathBox.Text));
            if (path != null) _pathBox.Text = path;
        }

        private void Export_Click(object sender, EventArgs e)
        {
            string error;
            string output;
            if (_repoPackRadio.Checked)
            {
                output = TransferService.ExportPack(_repoRoot, _pathBox.Text, _workingCheck.Checked, _stagingCheck.Checked, out error);
            }
            else
            {
                output = TransferService.ExportVersionPack(_repoRoot, _versionId, _pathBox.Text, out error);
            }
            if (error != null) { UiHelper.Error("导出失败: " + error); return; }
            Repo repo = RepositoryManager.LoadRepo(_repoRoot);
            long size = new FileInfo(PathUtil.Long(output)).Length;
            _reportLabel.Text = "导出完成: " + output + "\n包大小: " + FileUtil.FormatSize(size) +
                (_repoPackRadio.Checked ? "\n版本数: " + (repo == null ? 0 : repo.versions.Count) + "，包含工作区: " + _workingCheck.Checked + "，包含暂存: " + _stagingCheck.Checked : "\n版本短ID: " + (_versionId.Length > 8 ? _versionId.Substring(0, 8) : _versionId));
            UiHelper.Info("导出完成");
        }
    }
}
