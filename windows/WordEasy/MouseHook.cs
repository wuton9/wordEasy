using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace WordEasy;

public sealed class MouseHook : IDisposable
{
	private delegate nint HookProc(int nCode, nint wParam, nint lParam);

	private struct POINT
	{
		public int X;

		public int Y;
	}

	private struct MSLLHOOKSTRUCT
	{
		public POINT pt;

		public uint mouseData;

		public uint flags;

		public uint time;

		public nint dwExtraInfo;
	}

	private const int WH_MOUSE_LL = 14;

	private const int WM_LBUTTONDOWN = 513;

	private const int WM_LBUTTONUP = 514;

	private const int WM_MOUSEMOVE = 512;

	private const int WM_RBUTTONDOWN = 516;

	private const int WM_MBUTTONDOWN = 519;

	private const int WM_XBUTTONDOWN = 523;

	private nint _hook = IntPtr.Zero;

	private HookProc _proc;

	public bool Paused;

	public string TriggerButton = "xbutton2";

	private Point _downPoint;

	private DateTime _downTime = DateTime.MinValue;

	private double _dragDistance;

	private DateTime _lastAuto = DateTime.MinValue;

	private DateTime _lastClickTime = DateTime.MinValue;

	private Point _lastClickPoint;

	public event Action<MouseButton, Point> ButtonDown;

	public event Action<Point> AutoSelect;

	public event Action<Point> LeftUp;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern nint SetWindowsHookEx(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool UnhookWindowsHookEx(nint hhk);

	[DllImport("user32.dll")]
	private static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

	[DllImport("kernel32.dll")]
	private static extern nint GetModuleHandle(string lpModuleName);

	public void Start()
	{
		_proc = Callback;
		_hook = SetWindowsHookEx(14, _proc, GetModuleHandle(null), 0u);
	}

	private nint Callback(int nCode, nint wParam, nint lParam)
	{
		if (nCode >= 0 && !Paused)
		{
			MSLLHOOKSTRUCT mSLLHOOKSTRUCT = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
			Point point = new Point(mSLLHOOKSTRUCT.pt.X, mSLLHOOKSTRUCT.pt.Y);
			switch (((IntPtr)wParam).ToInt32())
			{
			case 523:
			{
				MouseButton mouseButton = ((((mSLLHOOKSTRUCT.mouseData >> 16) & 0xFFFF) == 1) ? MouseButton.XButton1 : MouseButton.XButton2);
				this.ButtonDown?.Invoke(mouseButton, point);
				if (MatchesTrigger(mouseButton))
				{
					return 1;
				}
				break;
			}
			case 519:
				this.ButtonDown?.Invoke(MouseButton.Middle, point);
				if (MatchesTrigger(MouseButton.Middle))
				{
					return 1;
				}
				break;
			case 516:
				this.ButtonDown?.Invoke(MouseButton.Right, point);
				if (MatchesTrigger(MouseButton.Right))
				{
					return 1;
				}
				break;
			case 513:
				_downPoint = point;
				_downTime = DateTime.Now;
				_dragDistance = 0.0;
				break;
			case 512:
				if ((DateTime.Now - _downTime).TotalSeconds < 2.0)
				{
					_dragDistance = Math.Max(_dragDistance, Math.Sqrt(Math.Pow(point.X - _downPoint.X, 2.0) + Math.Pow(point.Y - _downPoint.Y, 2.0)));
				}
				break;
			case 514:
			{
				this.LeftUp?.Invoke(point);
				double totalSeconds = (DateTime.Now - _downTime).TotalSeconds;
				bool num = _dragDistance > 6.0 && totalSeconds < 1.6;
				bool flag = false;
				if (totalSeconds < 0.4 && _dragDistance < 5.0)
				{
					double totalMilliseconds = (DateTime.Now - _lastClickTime).TotalMilliseconds;
					double num2 = Math.Sqrt(Math.Pow(point.X - _lastClickPoint.X, 2.0) + Math.Pow(point.Y - _lastClickPoint.Y, 2.0));
					if (totalMilliseconds < 450.0 && num2 < 8.0)
					{
						flag = true;
					}
					_lastClickTime = DateTime.Now;
					_lastClickPoint = point;
				}
				if ((num || flag) && (DateTime.Now - _lastAuto).TotalMilliseconds > 350.0)
				{
					_lastAuto = DateTime.Now;
					this.AutoSelect?.Invoke(point);
				}
				break;
			}
			}
		}
		return CallNextHookEx(_hook, nCode, wParam, lParam);
	}

	private bool MatchesTrigger(MouseButton button)
	{
		if ((!(TriggerButton == "xbutton1") || button != MouseButton.XButton1) && (!(TriggerButton == "xbutton2") || button != MouseButton.XButton2) && (!(TriggerButton == "middle") || button != MouseButton.Middle))
		{
			if (TriggerButton == "right")
			{
				return button == MouseButton.Right;
			}
			return false;
		}
		return true;
	}

	public void Dispose()
	{
		if (_hook != IntPtr.Zero)
		{
			UnhookWindowsHookEx(_hook);
			_hook = IntPtr.Zero;
		}
	}
}
