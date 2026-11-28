using System;
using System.Drawing;
using System.Windows.Forms;

namespace VcManager.UI
{
    internal static class UiHelper
    {
        public static string BrowseFolder(string description, string initialPath)
        {
            FolderBrowserDialog dialog = new FolderBrowserDialog();
            dialog.Description = description;
            dialog.ShowNewFolderButton = true;
            if (!string.IsNullOrEmpty(initialPath) && System.IO.Directory.Exists(initialPath)) dialog.SelectedPath = initialPath;
            return dialog.ShowDialog() == DialogResult.OK ? dialog.SelectedPath : null;
        }

        public static string BrowseSaveFile(string title, string filter, string defaultName)
        {
            SaveFileDialog dialog = new SaveFileDialog();
            dialog.Title = title;
            dialog.Filter = filter;
            dialog.FileName = defaultName;
            dialog.AddExtension = true;
            return dialog.ShowDialog() == DialogResult.OK ? dialog.FileName : null;
        }

        public static string BrowseOpenFile(string title, string filter)
        {
            OpenFileDialog dialog = new OpenFileDialog();
            dialog.Title = title;
            dialog.Filter = filter;
            dialog.CheckFileExists = true;
            return dialog.ShowDialog() == DialogResult.OK ? dialog.FileName : null;
        }

        public static string Prompt(string title, string label, string defaultValue)
        {
            Form form = new Form();
            form.Text = title;
            form.Width = 420;
            form.Height = 150;
            form.StartPosition = FormStartPosition.CenterParent;
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MinimizeBox = false;
            form.MaximizeBox = false;
            Label text = new Label();
            text.Text = label;
            text.Left = 20;
            text.Top = 20;
            text.Width = 370;
            TextBox input = new TextBox();
            input.Left = 20;
            input.Top = 48;
            input.Width = 370;
            input.Text = defaultValue;
            Button ok = new Button();
            ok.Text = "确定";
            ok.DialogResult = DialogResult.OK;
            ok.Left = 230;
            ok.Top = 82;
            ok.Width = 75;
            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.Left = 315;
            cancel.Top = 82;
            cancel.Width = 75;
            form.Controls.AddRange(new Control[] { text, input, ok, cancel });
            form.AcceptButton = ok;
            form.CancelButton = cancel;
            if (form.ShowDialog() == DialogResult.OK) return input.Text;
            return null;
        }

        public static bool Confirm(string title, string message)
        {
            return MessageBox.Show(message, title, MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK;
        }

        public static void Error(string message)
        {
            MessageBox.Show(message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        public static void Info(string message)
        {
            MessageBox.Show(message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static Button MakeButton(string text, int x, int y, int width, int height)
        {
            Button button = new Button();
            button.Text = text;
            button.Left = x;
            button.Top = y;
            button.Width = width;
            button.Height = height;
            return button;
        }

        public static Label MakeLabel(string text, int x, int y, int width, int height)
        {
            Label label = new Label();
            label.Text = text;
            label.Left = x;
            label.Top = y;
            label.Width = width;
            label.Height = height;
            return label;
        }

        public static ListViewItem VersionItem(Core.VersionSummary version)
        {
            ListViewItem item = new ListViewItem(version.createdAt.Length >= 16 ? version.createdAt.Substring(0, 16).Replace('T', ' ') : version.createdAt);
            item.SubItems.Add(version.note);
            item.SubItems.Add(Core.FileUtil.FormatSize(version.logicalSize));
            item.SubItems.Add(version.fileCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            item.SubItems.Add(version.versionId.Length >= 8 ? version.versionId.Substring(0, 8) : version.versionId);
            item.Tag = version;
            if (version.deleted) item.ForeColor = Color.Gray;
            return item;
        }
    }
}
