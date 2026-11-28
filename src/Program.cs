using System;
using System.Windows.Forms;

namespace VcManager
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            string[] args = Environment.GetCommandLineArgs();
            foreach (string arg in args)
            {
                if (string.IsNullOrEmpty(arg) || arg.IndexOf("selftest", StringComparison.OrdinalIgnoreCase) < 0) continue;
                try { SelfTest.Run(); }
                catch (Exception ex)
                {
                    string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vcmanager-selftest-error.txt");
                    System.IO.File.WriteAllText(path, ex.ToString(), System.Text.Encoding.UTF8);
                }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
