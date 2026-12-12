using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace WordEasy;

[CompilerGenerated]
internal static class AppInit
{
	public static void Initialize()
	{
		// FIX: the app intentionally uses PerMonitorV2 (Program.Main also asks for it).
		// Calling SetHighDpiMode(SystemAware) here first made the later PerMonitorV2
		// request fail silently (first call wins), degrading DPI scaling on high-DPI
		// monitors. Set the intended mode once, before any window is created.
		Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(defaultValue: false);
	}
}
