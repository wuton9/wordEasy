using System;
using System.Windows.Forms;

namespace WordEasy;

public sealed class HotkeyWindow : NativeWindow, IDisposable
{
	private const int WM_HOTKEY = 786;

	public event Action<int> Pressed;

	public HotkeyWindow()
	{
		CreateHandle(new CreateParams());
	}

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 786)
		{
			this.Pressed?.Invoke(((IntPtr)m.WParam).ToInt32());
		}
		base.WndProc(ref m);
	}

	public void Dispose()
	{
		DestroyHandle();
	}
}
