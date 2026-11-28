using System;
using System.Collections.Generic;
using System.Windows.Forms;
using VcManager.Core;

namespace VcManager.UI
{
    internal class SettingsDialog : Form
    {
        private readonly string _repoRoot;
        private TextBox _ignoreBox;
        private ComboBox _compressionBox;
        private ComboBox _logBox;
        private ComboBox _trashBox;
        private NumericUpDown _days;
        private TextBox _stagingBox;

        public SettingsDialog(string repoRoot = null)
        {
            _repoRoot = repoRoot;
            Text = "设置";
            Width = 620;
            Height = 520;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            Build();
        }

        private void Build()
        {
            Controls.Add(UiHelper.MakeLabel("忽略规则（每行一条，支持 * ? **，目录以 / 结尾）", 20, 16, 560, 22));
            _ignoreBox = new TextBox();
            _ignoreBox.Multiline = true;
            _ignoreBox.Left = 20;
            _ignoreBox.Top = 42;
            _ignoreBox.Width = 560;
            _ignoreBox.Height = 140;
            _ignoreBox.ScrollBars = ScrollBars.Vertical;
            Controls.Add(_ignoreBox);

            Button restore = UiHelper.MakeButton("恢复默认规则", 440, 188, 140, 28);
            restore.Click += Restore_Click;
            Controls.Add(restore);

            Controls.Add(UiHelper.MakeLabel("压缩级别", 20, 230, 80, 22));
            _compressionBox = new ComboBox();
            _compressionBox.Left = 110;
            _compressionBox.Top = 227;
            _compressionBox.Width = 160;
            _compressionBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _compressionBox.Items.AddRange(new object[] { "Optimal", "Fastest", "NoCompression", "SmallestSize" });
            Controls.Add(_compressionBox);

            Controls.Add(UiHelper.MakeLabel("日志级别", 300, 230, 80, 22));
            _logBox = new ComboBox();
            _logBox.Left = 380;
            _logBox.Top = 227;
            _logBox.Width = 200;
            _logBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _logBox.Items.AddRange(new object[] { "info", "verbose", "off" });
            Controls.Add(_logBox);

            Controls.Add(UiHelper.MakeLabel("回收站策略", 20, 272, 90, 22));
            _trashBox = new ComboBox();
            _trashBox.Left = 110;
            _trashBox.Top = 269;
            _trashBox.Width = 160;
            _trashBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _trashBox.Items.AddRange(new object[] { "manual", "days" });
            Controls.Add(_trashBox);

            Controls.Add(UiHelper.MakeLabel("保留天数", 300, 272, 80, 22));
            _days = new NumericUpDown();
            _days.Left = 380;
            _days.Top = 269;
            _days.Width = 80;
            _days.Minimum = 1;
            _days.Maximum = 3650;
            Controls.Add(_days);

            Controls.Add(UiHelper.MakeLabel("staging 位置（相对库根）", 20, 312, 200, 22));
            _stagingBox = new TextBox();
            _stagingBox.Left = 220;
            _stagingBox.Top = 309;
            _stagingBox.Width = 360;
            Controls.Add(_stagingBox);

            Button save = UiHelper.MakeButton("保存", 380, 440, 90, 32);
            save.Click += Save_Click;
            Button close = UiHelper.MakeButton("关闭", 490, 440, 90, 32);
            close.DialogResult = DialogResult.Cancel;
            Controls.AddRange(new Control[] { save, close });
            CancelButton = close;
            Load += SettingsDialog_Load;
        }

        private void SettingsDialog_Load(object sender, EventArgs e)
        {
            AppSettings app = Core.AppContext.LoadSettings();
            Repo repo = _repoRoot == null ? null : RepositoryManager.LoadRepo(_repoRoot);
            List<string> rules = repo == null ? app.defaultIgnoreRules : repo.ignoreRules;
            _ignoreBox.Text = string.Join("\r\n", rules.ToArray());
            _compressionBox.SelectedItem = repo == null ? app.compressionLevel : repo.settings.compressionLevel;
            _logBox.SelectedItem = app.logLevel;
            _trashBox.SelectedItem = repo == null ? app.trashMode : repo.settings.trashPolicy.mode;
            _days.Value = repo == null
                ? (app.trashDays.HasValue ? app.trashDays.Value : 7)
                : (repo.settings.trashPolicy.days.HasValue ? repo.settings.trashPolicy.days.Value : 7);
            _stagingBox.Text = repo == null ? app.stagingPath : repo.settings.stagingPath;
            _days.Enabled = _trashBox.SelectedItem != null && _trashBox.SelectedItem.ToString() == "days";
        }

        private void Restore_Click(object sender, EventArgs e)
        {
            _ignoreBox.Text = string.Join("\r\n", Defaults.IgnoreRules);
        }

        private void Save_Click(object sender, EventArgs e)
        {
            AppSettings app = Core.AppContext.LoadSettings();
            app.compressionLevel = _compressionBox.SelectedItem == null ? "Optimal" : _compressionBox.SelectedItem.ToString();
            app.logLevel = _logBox.SelectedItem == null ? "info" : _logBox.SelectedItem.ToString();
            app.trashMode = _trashBox.SelectedItem == null ? "manual" : _trashBox.SelectedItem.ToString();
            app.trashDays = app.trashMode == "days" ? (int?)_days.Value : null;
            app.stagingPath = string.IsNullOrWhiteSpace(_stagingBox.Text) ? ".vcmanager/staging" : _stagingBox.Text.Trim();
            app.defaultIgnoreRules = SplitRules(_ignoreBox.Text);
            Core.AppContext.SaveSettings(app);

            if (_repoRoot != null)
            {
                Repo repo = RepositoryManager.LoadRepo(_repoRoot);
                if (repo != null)
                {
                    repo.ignoreRules = SplitRules(_ignoreBox.Text);
                    repo.settings.compressionLevel = app.compressionLevel;
                    repo.settings.stagingPath = app.stagingPath;
                    repo.settings.trashPolicy.mode = app.trashMode;
                    repo.settings.trashPolicy.days = app.trashDays;
                    RepositoryManager.SaveRepo(_repoRoot, repo);
                }
            }
            UiHelper.Info("设置已保存");
            DialogResult = DialogResult.OK;
            Close();
        }

        private static List<string> SplitRules(string text)
        {
            List<string> result = new List<string>();
            foreach (string line in text.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string value = line.Trim();
                if (!string.IsNullOrEmpty(value)) result.Add(value);
            }
            return result;
        }
    }
}
