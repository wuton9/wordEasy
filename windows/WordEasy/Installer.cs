using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WordEasy
{
    public static class Installer
    {
        public static void Run()
        {
            string source = Environment.ProcessPath;
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "WordEasy");
            Directory.CreateDirectory(directory);
            string target = Path.Combine(directory, "WordEasy.exe");
            if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(source, target, true);
            }

            CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "沃得易.lnk"), target);
            CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "沃得易.lnk"), target);

            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            {
                key.SetValue("WordEasy", "\"" + target + "\" --autostart");
            }

            Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
        }

        public static void Uninstall()
        {
            var choice = MessageBox.Show(
                "将退出程序，并删除开机自启项与快捷方式。\n\n是否同时删除单词本、历史记录和配置？\n（选择“否”只卸载程序，保留数据）",
                "卸载沃得易",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);
            if (choice == DialogResult.Cancel) return;
            bool deleteData = choice == DialogResult.Yes;

            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
            {
                key?.DeleteValue("WordEasy", false);
            }
            TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "沃得易.lnk"));
            TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "沃得易.lnk"));
            if (deleteData)
            {
                try { if (Directory.Exists(Paths.DataDir)) Directory.Delete(Paths.DataDir, true); } catch { }
            }

            string? exe = Environment.ProcessPath;
            string installDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "WordEasy");
            if (exe != null && exe.StartsWith(installDir, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = $"/c timeout /t 2 >nul & rmdir /s /q \"{installDir}\"",
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
                catch { }
            }
            Application.Exit();
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void CreateShortcut(string path, string target)
        {
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                dynamic shell = Activator.CreateInstance(shellType);
                dynamic shortcut = shell.CreateShortcut(path);
                shortcut.TargetPath = target;
                shortcut.WorkingDirectory = Path.GetDirectoryName(target);
                shortcut.Description = "沃得易 (Easy Word)";
                shortcut.Save();
            }
            catch (Exception ex)
            {
                MessageBox.Show("创建快捷方式失败：" + ex.Message, "沃得易安装");
            }
        }
    }
}
