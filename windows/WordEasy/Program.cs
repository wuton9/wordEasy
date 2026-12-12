using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace WordEasy
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Contains("--install"))
            {
                Installer.Run();
                return;
            }

            using var mutex = new Mutex(true, @"Local\WordEasy_v1_mac_port", out bool created);
            if (!created)
            {
                try
                {
                    if (EventWaitHandle.TryOpenExisting(@"Local\WordEasy_Activate", out var handle))
                    {
                        handle.Set();
                    }
                }
                catch { }
                return;
            }

            ApplicationConfiguration.Initialize();
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

            Store.Load();
            string installDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "WordEasy");
            bool installed = (Environment.ProcessPath ?? "").StartsWith(installDir, StringComparison.OrdinalIgnoreCase);
            bool autostart = args.Contains("--autostart");
            if (!installed && !Store.Config.FirstRunDone && !autostart && !args.Contains("--portable") && !Paths.Portable)
            {
                var choice = MessageBox.Show(
                    "是否把沃得易安装到本机？\n\n是：安装到用户目录，并创建桌面/开始菜单快捷方式、开机自启\n否：直接以绿色便携方式运行",
                    "沃得易 安装",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (choice == DialogResult.Yes)
                {
                    Installer.Run();
                    return;
                }
            }

            Application.Run(new AppContext());
        }
    }
}
