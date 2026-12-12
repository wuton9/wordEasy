using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WordEasy;

internal static class Program
{
	[STAThread]
	private static void Main(string[] args)
	{
		// FIX: log unhandled exceptions, otherwise app.log stays empty for exactly the
		// crashes the documentation asks users to report.
		Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
		Application.ThreadException += delegate(object? _, ThreadExceptionEventArgs e)
		{
			Store.Log("UI exception: " + e.Exception);
		};
		AppDomain.CurrentDomain.UnhandledException += delegate(object? _, UnhandledExceptionEventArgs e)
		{
			Store.Log("fatal exception: " + e.ExceptionObject);
		};
		TaskScheduler.UnobservedTaskException += delegate(object? _, UnobservedTaskExceptionEventArgs e)
		{
			Store.Log("unobserved task exception: " + e.Exception);
			e.SetObserved();
		};
		if (args.Contains("--install"))
		{
			try
			{
				Installer.Run();
			}
			catch (Exception ex)
			{
				Store.Log("install failed: " + ex);
				MessageBox.Show("安装失败：" + ex.Message, "沃得易安装");
			}
			return;
		}
		bool createdNew;
		using (new Mutex(initiallyOwned: true, "Local\\WordEasy_v1_mac_port", out createdNew))
		{
			if (!createdNew)
			{
				try
				{
					// FIX: the first instance may still be constructing AppContext when the
					// second launch arrives; retry briefly instead of exiting silently.
					for (int i = 0; i < 20; i++)
					{
						if (EventWaitHandle.TryOpenExisting("Local\\WordEasy_Activate", out EventWaitHandle result))
						{
							result.Set();
							result.Dispose();
							return;
						}
						Thread.Sleep(200);
					}
					return;
				}
				catch
				{
					return;
				}
			}
			AppInit.Initialize();
			Store.Load();
			string value = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "WordEasy");
			bool num = (Environment.ProcessPath ?? "").StartsWith(value, StringComparison.OrdinalIgnoreCase);
			bool flag = args.Contains("--autostart");
			if (!num && !Store.Config.FirstRunDone && !flag && !args.Contains("--portable") && !Paths.Portable && MessageBox.Show("是否把沃得易安装到本机？\n\n是：安装到用户目录，并创建桌面/开始菜单快捷方式、开机自启\n否：直接以绿色便携方式运行", "沃得易 安装", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
			{
				Installer.Run();
			}
			else
			{
				Application.Run(new AppContext());
			}
		}
	}
}
