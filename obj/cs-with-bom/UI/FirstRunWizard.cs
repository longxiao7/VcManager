using System;
using System.Drawing;
using System.Windows.Forms;

namespace VcManager.UI
{
    internal class FirstRunWizard : Form
    {
        private readonly MainForm _owner;
        private Panel _content;
        private int _step;

        public FirstRunWizard(MainForm owner)
        {
            _owner = owner;
            Text = "首次启动向导";
            Width = 720;
            Height = 480;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            _content = new Panel();
            _content.Dock = DockStyle.Fill;
            Controls.Add(_content);
            ShowStep(0);
        }

        private void Clear()
        {
            while (_content.Controls.Count > 0) _content.Controls[0].Dispose();
        }

        private void Title(string text)
        {
            Label label = new Label();
            label.Text = text;
            label.Left = 30;
            label.Top = 24;
            label.Width = 580;
            label.Height = 40;
            label.Font = new Font("Microsoft YaHei", 16f, FontStyle.Bold);
            _content.Controls.Add(label);
        }

        private void Body(string text, int height = 120)
        {
            Label label = new Label();
            label.Text = text;
            label.Left = 30;
            label.Top = 80;
            label.Width = 580;
            label.Height = height;
            label.Font = new Font("Microsoft YaHei", 10f);
            _content.Controls.Add(label);
        }

        private Button Nav(string text, int x, EventHandler handler)
        {
            Button button = UiHelper.MakeButton(text, x, 350, 110, 36);
            button.Click += handler;
            _content.Controls.Add(button);
            return button;
        }

        private void ShowStep(int step)
        {
            _step = step;
            Clear();
            if (step == 0)
            {
                Title("欢迎使用版本管理工具");
                Body("本地离线、单用户的简单版本控制工具。\n\n一个版本库 = 文件夹 + .vcmanager 元数据。\n快照以文件级去重方式保存，历史查看期间工作区只读且自动暂存。");
                Nav("下一步", 500, delegate { ShowStep(1); });
            }
            else if (step == 1)
            {
                Title("创建或导入版本库");
                Body("选择一种方式开始：", 40);
                Button create = UiHelper.MakeButton("创建版本库", 40, 130, 610, 56);
                create.Click += delegate { _owner.CreateRepoInteractive(); ShowStep(2); };
                Button folder = UiHelper.MakeButton("导入本地文件夹", 40, 196, 610, 56);
                folder.Click += delegate { _owner.ImportFolderInteractive(); ShowStep(2); };
                Button pack = UiHelper.MakeButton("导入 .vcpack", 40, 262, 610, 56);
                pack.Click += delegate { _owner.ImportPackInteractive(); ShowStep(2); };
                _content.Controls.AddRange(new Control[] { create, folder, pack });
                Nav("跳过", 560, delegate { ShowStep(2); });
            }
            else if (step == 2)
            {
                Title("保存第一个快照");
                Body("请先打开刚创建或导入的版本库，然后在新窗口中保存第一个快照。\n\n快照备注为必填项。");
                Button open = UiHelper.MakeButton("打开版本库并保存快照", 40, 150, 220, 46);
                open.Click += delegate { _owner.OpenSelectedRepo(); };
                _content.Controls.Add(open);
                Nav("下一步", 500, delegate { ShowStep(3); });
            }
            else
            {
                Title("完成");
                Body("现在可以开始使用：保存快照、临时查看历史版本、分支复制、导入导出与回收站。\n\n帮助入口：主界面“帮助 → 术语说明”。");
                Button done = UiHelper.MakeButton("完成", 500, 350, 110, 36);
                done.Click += delegate { DialogResult = DialogResult.OK; Close(); };
                _content.Controls.Add(done);
            }
        }
    }
}
