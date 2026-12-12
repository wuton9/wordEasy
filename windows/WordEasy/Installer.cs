using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WordEasy;

public static class Installer
{
	private const string ShortcutName = "沃得易.lnk";

	public static void Run()
	{
		string processPath = Environment.ProcessPath;
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "WordEasy");
		Directory.CreateDirectory(text);
		string text2 = Path.Combine(text, "WordEasy.exe");
		if (!string.Equals(Path.GetFullPath(processPath), Path.GetFullPath(text2), StringComparison.OrdinalIgnoreCase))
		{
			CopySelf(processPath, text2);
		}
		CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName), text2);
		CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName), text2);
		using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
		{
			registryKey.SetValue("WordEasy", "\"" + text2 + "\" --autostart");
		}
		// FIX: the caller (Program.Main) still holds the single-instance mutex while this
		// method returns, so starting the installed copy immediately made the child exit
		// silently. Start it after the current process is gone.
		Process.Start(new ProcessStartInfo
		{
			FileName = "cmd.exe",
			Arguments = "/c timeout /t 2 >nul & start \"\" \"" + text2 + "\"",
			CreateNoWindow = true,
			UseShellExecute = false
		});
	}

	private static void CopySelf(string source, string destination)
	{
		try
		{
			File.Copy(source, destination, overwrite: true);
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			// FIX: re-running the installer while the installed copy is running used to
			// crash with an unhandled IOException (the destination exe is locked). Ask the
			// running copy to exit, wait, then retry once.
			try
			{
				foreach (Process process in Process.GetProcessesByName("WordEasy"))
				{
					try
					{
						string fileName = process.MainModule?.FileName;
						if (fileName != null && string.Equals(Path.GetFullPath(fileName), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
						{
							process.Kill();
							process.WaitForExit(3000);
						}
					}
					catch
					{
					}
				}
				Thread.Sleep(500);
				File.Copy(source, destination, overwrite: true);
			}
			catch (Exception ex2)
			{
				Environment.SetEnvironmentVariable("WORDEASY_INSTALL_LAST_ERROR", ex2.Message);
				throw new IOException("无法写入 " + destination + "：" + ex2.Message, ex2);
			}
		}
	}

	public static void Uninstall()
	{
		DialogResult dialogResult = MessageBox.Show("将退出程序，并删除开机自启项与快捷方式。\n\n是否同时删除单词本、历史记录和配置？\n（选择“否”只卸载程序，保留数据）", "卸载沃得易", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
		if (dialogResult == DialogResult.Cancel)
		{
			return;
		}
		bool flag = dialogResult == DialogResult.Yes;
		string processPath = Environment.ProcessPath;
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "WordEasy");
		// FIX: a portable copy must not delete the shortcuts/autostart entry that belong
		// to an installed copy of the app. Only machine-level artifacts are removed when
		// the running executable actually is the installed one.
		bool flag2 = processPath != null && processPath.StartsWith(text, StringComparison.OrdinalIgnoreCase);
		if (flag2)
		{
			using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true))
			{
				registryKey?.DeleteValue("WordEasy", throwOnMissingValue: false);
			}
			TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName));
			TryDelete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName));
		}
		if (flag)
		{
			try
			{
				if (Directory.Exists(Paths.DataDir))
				{
					Directory.Delete(Paths.DataDir, recursive: true);
				}
			}
			catch
			{
			}
		}
		if (flag2)
		{
			try
			{
				Process.Start(new ProcessStartInfo
				{
					FileName = "cmd.exe",
					Arguments = "/c timeout /t 2 >nul & rmdir /s /q \"" + text + "\"",
					CreateNoWindow = true,
					UseShellExecute = false
				});
			}
			catch
			{
			}
		}
		Application.Exit();
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch
		{
		}
	}

	// FIX: WScript.Shell (late-bound) saves .lnk files through an ANSI path on systems
	// whose non-Unicode codepage cannot represent Chinese characters (this test machine
	// has ACP=1252 + en-US locale), so "沃得易.lnk" failed with a FileNotFoundException and
	// the installer printed 无法保存快捷方式"????.lnk". The Unicode IShellLink/IPersistFile
	// COM interfaces take LPWSTR paths and work regardless of the ANSI codepage.
	private static void CreateShortcut(string path, string target)
	{
		try
		{
			IShellLinkW shellLink = (IShellLinkW)new ShellLink();
			shellLink.SetPath(target);
			shellLink.SetWorkingDirectory(Path.GetDirectoryName(target) ?? "");
			shellLink.SetDescription("沃得易 (Easy Word)");
			((IPersistFile)shellLink).Save(path, true);
		}
		catch (Exception ex)
		{
			MessageBox.Show("创建快捷方式失败：" + ex.Message, "沃得易安装");
		}
	}

	[ComImport]
	[Guid("00021401-0000-0000-C000-000000000046")]
	private class ShellLink
	{
	}

	[ComImport]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	[Guid("000214F9-0000-0000-C000-000000000046")]
	private interface IShellLinkW
	{
		void GetPath([Out][MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);

		void GetIDList(out IntPtr ppidl);

		void SetIDList(IntPtr pidl);

		void GetDescription([Out][MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);

		void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);

		void GetWorkingDirectory([Out][MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);

		void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);

		void GetArguments([Out][MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);

		void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);

		void GetHotkey(out short pwHotkey);

		void SetHotkey(short wHotkey);

		void GetShowCmd(out int piShowCmd);

		void SetShowCmd(int iShowCmd);

		void GetIconLocation([Out][MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);

		void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);

		void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);

		void Resolve(IntPtr hwnd, uint fFlags);

		void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
	}

	[ComImport]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	[Guid("0000010b-0000-0000-C000-000000000046")]
	private interface IPersistFile
	{
		void GetClassID(out Guid pClassID);

		[PreserveSig]
		int IsDirty();

		void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);

		void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);

		void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);

		void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
	}
}
