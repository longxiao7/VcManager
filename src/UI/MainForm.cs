using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using VcManager.Core;
using VcManager.UI;

namespace VcManager
{
    internal class MainForm : Form
    {
        private TextBox _searchBox;
        private ListBox _repoList;
        private StatusStrip _statusStrip;
        private ToolStripStatusLabel _statusLabel;
        private ContextMenuStrip _repoMenu;
        private ToolStripMenuItem _menuOpen;
        private ToolStripMenuItem _menuRename;
        private ToolStripMenuItem _menuRemove;
        private ToolStripMenuItem _menuDelete;
        private ToolStripMenuItem _menuRelocate;
        private ToolStripMenuItem _menuBranch;
        private bool _loading;

        public MainForm()
        {
            Text = "版本管理工具 v" + Core.AppContext.AppVersion;
            Width = 760;
            Height = 560;
            MinimumSize = new Size(620, 440);
            StartPosition = FormStartPosition.CenterScreen;
            BuildUi();
            Load += MainForm_Load;
        }

        private void BuildUi()
        {
            _repoList = new ListBox();
            _repoList.Dock = DockStyle.Fill;
            _repoList.Font = new Font("Microsoft YaHei", 10f);
            _repoList.ContextMenuStrip = BuildRepoMenu();
            _repoList.DoubleClick += delegate { OpenSelectedRepo(); };
            _repoList.SelectedIndexChanged += RepoList_SelectedIndexChanged;
            Controls.Add(_repoList);

            _statusStrip = new StatusStrip();
            _statusLabel = new ToolStripStatusLabel();
            _statusLabel.Spring = true;
            _statusStrip.Items.Add(_statusLabel);
            Controls.Add(_statusStrip);

            Panel searchPanel = new Panel();
            searchPanel.Dock = DockStyle.Top;
            searchPanel.Height = 42;
            Label searchLabel = UiHelper.MakeLabel("搜索库名/路径", 12, 12, 130, 22);
            _searchBox = new TextBox();
            _searchBox.Left = 148;
            _searchBox.Top = 9;
            _searchBox.Width = 320;
            _searchBox.TextChanged += delegate { LoadRepos(); };
            searchPanel.Controls.Add(searchLabel);
            searchPanel.Controls.Add(_searchBox);
            Controls.Add(searchPanel);

            ToolStrip toolStrip = new ToolStrip();
            toolStrip.GripStyle = ToolStripGripStyle.Hidden;
            toolStrip.Items.Add(new ToolStripButton("创建版本库", null, delegate { CreateRepoInteractive(); }));
            toolStrip.Items.Add(new ToolStripButton("导入文件夹", null, delegate { ImportFolderInteractive(); }));
            toolStrip.Items.Add(new ToolStripButton("导入包", null, delegate { ImportPackInteractive(); }));
            toolStrip.Items.Add(new ToolStripSeparator());
            toolStrip.Items.Add(new ToolStripButton("打开", null, delegate { OpenSelectedRepo(); }));
            toolStrip.Items.Add(new ToolStripButton("设置", null, delegate { OpenSettings(); }));
            toolStrip.Items.Add(new ToolStripButton("恢复中心", null, delegate { OpenRecovery(); }));
            Controls.Add(toolStrip);

            MenuStrip menu = new MenuStrip();
            ToolStripMenuItem fileMenu = new ToolStripMenuItem("文件");
            fileMenu.DropDownItems.Add("创建版本库", null, delegate { CreateRepoInteractive(); });
            fileMenu.DropDownItems.Add("导入本地文件夹", null, delegate { ImportFolderInteractive(); });
            fileMenu.DropDownItems.Add("导入 .vcpack", null, delegate { ImportPackInteractive(); });
            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            fileMenu.DropDownItems.Add("退出", null, delegate { Close(); });
            ToolStripMenuItem toolMenu = new ToolStripMenuItem("工具");
            toolMenu.DropDownItems.Add("重置首次启动向导", null, delegate { ResetWizard(); });
            toolMenu.DropDownItems.Add("清理全部应用数据", null, delegate { ClearAppData(); });
            ToolStripMenuItem helpMenu = new ToolStripMenuItem("帮助");
            helpMenu.DropDownItems.Add("术语说明", null, delegate { ShowHelp(); });
            helpMenu.DropDownItems.Add("错误与恢复中心", null, delegate { OpenRecovery(); });
            menu.Items.Add(fileMenu);
            menu.Items.Add(toolMenu);
            menu.Items.Add(helpMenu);
            Controls.Add(menu);
            MainMenuStrip = menu;
        }

        private ContextMenuStrip BuildRepoMenu()
        {
            _repoMenu = new ContextMenuStrip();
            _menuOpen = new ToolStripMenuItem("打开");
            _menuRename = new ToolStripMenuItem("重命名显示名");
            _menuRemove = new ToolStripMenuItem("移除注册");
            _menuDelete = new ToolStripMenuItem("删除版本库");
            _menuRelocate = new ToolStripMenuItem("路径重定位");
            _menuBranch = new ToolStripMenuItem("分支复制");
            _menuOpen.Click += delegate { OpenSelectedRepo(); };
            _menuRename.Click += MenuRename_Click;
            _menuRemove.Click += MenuRemove_Click;
            _menuDelete.Click += MenuDelete_Click;
            _menuRelocate.Click += MenuRelocate_Click;
            _menuBranch.Click += MenuBranch_Click;
            _repoMenu.Items.AddRange(new ToolStripItem[] { _menuOpen, _menuRename, _menuBranch, _menuRelocate, _menuRemove, _menuDelete });
            return _repoMenu;
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
            RefreshAll();
            AppSettings settings = Core.AppContext.LoadSettings();
            if (!settings.firstRunCompleted)
            {
                FirstRunWizard wizard = new FirstRunWizard(this);
                wizard.ShowDialog(this);
                settings.firstRunCompleted = true;
                Core.AppContext.SaveSettings(settings);
                RefreshAll();
            }
            List<SessionInfo> sessions = HistoryService.FindIncompleteSessions();
            if (sessions.Count > 0)
            {
                RecoveryDialog dialog = new RecoveryDialog(null);
                dialog.ShowDialog(this);
                RefreshAll();
            }
        }

        private class RepoListItem
        {
            public RepoIndexEntry entry;
            public string display;
            public override string ToString() { return display; }
        }

        public void RefreshAll()
        {
            LoadRepos();
        }

        private void LoadRepos()
        {
            _loading = true;
            _repoList.Items.Clear();
            List<RepoIndexEntry> entries = RepositoryManager.Search(_searchBox.Text);
            foreach (RepoIndexEntry entry in entries)
            {
                string path = RepositoryManager.ResolvePath(entry);
                Repo repo = path == null ? null : RepositoryManager.LoadRepo(path);
                int count = repo == null ? 0 : repo.versions.Count;
                string display = entry.name + "  (" + count + " 个版本)" + (path == null ? "  [路径失效]" : "");
                _repoList.Items.Add(new RepoListItem { entry = entry, display = display });
            }
            if (_repoList.Items.Count > 0) _repoList.SelectedIndex = 0;
            UpdateStatus();
            _loading = false;
        }

        private RepoIndexEntry SelectedRepoEntry()
        {
            if (_repoList.SelectedItem == null) return null;
            RepoListItem item = _repoList.SelectedItem as RepoListItem;
            return item == null ? null : item.entry;
        }

        private void RepoList_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            RepoIndexEntry entry = SelectedRepoEntry();
            if (entry == null) { _statusLabel.Text = "未选择版本库"; return; }
            string path = RepositoryManager.ResolvePath(entry);
            _statusLabel.Text = path == null ? "路径失效: " + entry.path + "，请右键重定位" : path;
        }

        public void OpenSelectedRepo()
        {
            RepoIndexEntry entry = SelectedRepoEntry();
            if (entry == null) { UiHelper.Info("请先选择一个版本库"); return; }
            string path = RepositoryManager.ResolvePath(entry);
            if (path == null) { UiHelper.Error("路径失效，请右键重定位"); return; }
            RepoForm form = new RepoForm(path);
            form.ShowDialog(this);
            RefreshAll();
        }

        public void CreateRepoInteractive()
        {
            string parent = UiHelper.BrowseFolder("选择版本库的父目录", null);
            if (parent == null) return;
            string name = UiHelper.Prompt("创建版本库", "库名:", "新建版本库");
            if (string.IsNullOrWhiteSpace(name)) return;
            string error;
            string root = RepositoryManager.CreateRepo(parent, name, out error);
            if (error != null) { UiHelper.Error(error); return; }
            RefreshAll();
            UiHelper.Info("已创建版本库: " + root);
        }

        public void ImportFolderInteractive()
        {
            string folder = UiHelper.BrowseFolder("选择要导入的本地文件夹", null);
            if (folder == null) return;
            if (!RepositoryManager.IsRepo(folder) && !UiHelper.Confirm("导入文件夹", "该文件夹不是版本库，是否初始化并保留原文件？")) return;
            string error;
            bool initialized;
            string root = RepositoryManager.ImportFolder(folder, out error, out initialized);
            if (error != null) { UiHelper.Error(error); return; }
            RefreshAll();
            if (initialized) UiHelper.Info("已初始化版本库，原文件已保留: " + root);
        }

        public void ImportPackInteractive()
        {
            string package = UiHelper.BrowseOpenFile("导入版本包", "版本包 (*.vcpack)|*.vcpack|所有文件 (*.*)|*.*");
            if (package == null) return;
            string parent = UiHelper.BrowseFolder("选择导入到的父目录", null);
            if (parent == null) return;
            ImportDialog dialog = new ImportDialog(package, parent);
            if (dialog.ShowDialog(this) == DialogResult.OK) RefreshAll();
        }

        private void OpenSettings()
        {
            SettingsDialog dialog = new SettingsDialog();
            dialog.ShowDialog(this);
            RefreshAll();
        }

        private void OpenRecovery()
        {
            RecoveryDialog dialog = new RecoveryDialog(null);
            if (dialog.ShowDialog(this) == DialogResult.OK) RefreshAll();
        }

        private void ResetWizard()
        {
            AppSettings settings = Core.AppContext.LoadSettings();
            settings.firstRunCompleted = false;
            Core.AppContext.SaveSettings(settings);
            FirstRunWizard wizard = new FirstRunWizard(this);
            wizard.ShowDialog(this);
            settings.firstRunCompleted = true;
            Core.AppContext.SaveSettings(settings);
            RefreshAll();
        }

        private void ClearAppData()
        {
            if (!UiHelper.Confirm("清理全部应用数据", "将删除版本库注册表、设置、日志、备份和暂存数据，不会删除磁盘上的版本库文件夹。继续？")) return;
            if (UiHelper.Prompt("强确认", "请输入 清理 确认:", "") != "清理") return;
            string dir = Core.AppContext.AppDataDir;
            try { FileUtil.DeleteTree(dir); } catch (Exception ex) { UiHelper.Error("清理失败: " + ex.Message); return; }
            UiHelper.Info("已清理应用数据目录:\n" + dir + "\n\n如需重新向导，请重启程序。");
            Close();
        }

        private void ShowHelp()
        {
            UiHelper.Info("版本库: 文件夹 + .vcmanager 元数据目录。\n快照: 当前工作区的不可变版本，按文件哈希去重。\n暂存区: 从历史查看切回前的自动备份。\n历史查看: 用历史版本替换工作区并只读查看。\n分支复制: 完整复制版本库，之后完全独立。\n.vcpack: 可导入导出的版本库包。");
        }

        private void MenuRename_Click(object sender, EventArgs e)
        {
            RepoIndexEntry entry = SelectedRepoEntry();
            string path = entry == null ? null : RepositoryManager.ResolvePath(entry);
            if (path == null) return;
            Repo repo = RepositoryManager.LoadRepo(path);
            string name = UiHelper.Prompt("重命名显示名", "新名称:", repo.name);
            if (string.IsNullOrWhiteSpace(name)) return;
            repo.name = name;
            RepositoryManager.SaveRepo(path, repo);
            RepositoryManager.Register(path, repo);
            RefreshAll();
        }

        private void MenuRemove_Click(object sender, EventArgs e)
        {
            RepoIndexEntry entry = SelectedRepoEntry();
            if (entry == null) return;
            if (!UiHelper.Confirm("移除注册", "只从列表移除，不删除磁盘文件。继续？")) return;
            RepositoryManager.Unregister(entry.repoId);
            RefreshAll();
        }

        private void MenuDelete_Click(object sender, EventArgs e)
        {
            RepoIndexEntry entry = SelectedRepoEntry();
            string path = entry == null ? null : RepositoryManager.ResolvePath(entry);
            if (path == null) return;
            if (!UiHelper.Confirm("删除版本库", "此操作将删除整个版本库文件夹！")) return;
            if (UiHelper.Prompt("强确认", "请输入 删除 两个字确认:", "") != "删除") return;
            string error;
            RepositoryManager.DeleteRepo(path, true, out error);
            if (error != null) UiHelper.Error(error);
            RefreshAll();
        }

        private void MenuRelocate_Click(object sender, EventArgs e)
        {
            RepoIndexEntry entry = SelectedRepoEntry();
            if (entry == null) return;
            string path = UiHelper.BrowseFolder("选择版本库的新位置", entry.path);
            if (path == null) return;
            string error;
            if (!RepositoryManager.Relocate(entry.repoId, path, out error)) { UiHelper.Error(error); return; }
            RefreshAll();
        }

        private void MenuBranch_Click(object sender, EventArgs e)
        {
            RepoIndexEntry entry = SelectedRepoEntry();
            string path = entry == null ? null : RepositoryManager.ResolvePath(entry);
            if (path == null) return;
            BranchDialog dialog = new BranchDialog(path);
            if (dialog.ShowDialog(this) == DialogResult.OK) RefreshAll();
        }
    }
}
