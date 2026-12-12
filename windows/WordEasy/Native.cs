using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WordEasy
{
    public enum MouseButton { Left, Right, Middle, XButton1, XButton2 }

    public sealed class MouseHook : IDisposable
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_MOUSEMOVE = 0x0200;
        private const int WM_RBUTTONDOWN = 0x0204, WM_MBUTTONDOWN = 0x0207;
        private const int WM_XBUTTONDOWN = 0x020B;

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        private IntPtr _hook = IntPtr.Zero;
        private HookProc _proc;

        public event Action<MouseButton, Point> ButtonDown;
        public event Action<Point> AutoSelect;
        public event Action<Point> LeftUp;
        public bool Paused;
        public string TriggerButton = "xbutton2";

        private Point _downPoint;
        private DateTime _downTime = DateTime.MinValue;
        private double _dragDistance;
        private DateTime _lastAuto = DateTime.MinValue;
        private DateTime _lastClickTime = DateTime.MinValue;
        private Point _lastClickPoint;

        public void Start()
        {
            _proc = Callback;
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
        }

        private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && !Paused)
            {
                var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                var point = new Point(data.pt.X, data.pt.Y);
                int message = wParam.ToInt32();

                if (message == WM_XBUTTONDOWN)
                {
                    int button = (int)((data.mouseData >> 16) & 0xFFFF);
                    var kind = button == 1 ? MouseButton.XButton1 : MouseButton.XButton2;
                    ButtonDown?.Invoke(kind, point);
                    if (MatchesTrigger(kind))
                    {
                        return (IntPtr)1; // swallow side button
                    }
                }
                else if (message == WM_MBUTTONDOWN)
                {
                    ButtonDown?.Invoke(MouseButton.Middle, point);
                    if (MatchesTrigger(MouseButton.Middle)) return (IntPtr)1;
                }
                else if (message == WM_RBUTTONDOWN)
                {
                    ButtonDown?.Invoke(MouseButton.Right, point);
                    if (MatchesTrigger(MouseButton.Right)) return (IntPtr)1;
                }
                else if (message == WM_LBUTTONDOWN)
                {
                    _downPoint = point;
                    _downTime = DateTime.Now;
                    _dragDistance = 0;
                }
                else if (message == WM_MOUSEMOVE)
                {
                    if ((DateTime.Now - _downTime).TotalSeconds < 2)
                    {
                        _dragDistance = Math.Max(_dragDistance,
                            Math.Sqrt(Math.Pow(point.X - _downPoint.X, 2) + Math.Pow(point.Y - _downPoint.Y, 2)));
                    }
                }
                else if (message == WM_LBUTTONUP)
                {
                    LeftUp?.Invoke(point);
                    double duration = (DateTime.Now - _downTime).TotalSeconds;
                    bool isDrag = _dragDistance > 6 && duration < 1.6;
                    bool isDouble = false;
                    if (duration < 0.4 && _dragDistance < 5)
                    {
                        double since = (DateTime.Now - _lastClickTime).TotalMilliseconds;
                        double distance = Math.Sqrt(Math.Pow(point.X - _lastClickPoint.X, 2) + Math.Pow(point.Y - _lastClickPoint.Y, 2));
                        if (since < 450 && distance < 8) isDouble = true;
                        _lastClickTime = DateTime.Now;
                        _lastClickPoint = point;
                    }
                    if (isDrag || isDouble)
                    {
                        if ((DateTime.Now - _lastAuto).TotalMilliseconds > 350)
                        {
                            _lastAuto = DateTime.Now;
                            AutoSelect?.Invoke(point);
                        }
                    }
                }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        private bool MatchesTrigger(MouseButton button) =>
            (TriggerButton == "xbutton1" && button == MouseButton.XButton1) ||
            (TriggerButton == "xbutton2" && button == MouseButton.XButton2) ||
            (TriggerButton == "middle" && button == MouseButton.Middle) ||
            (TriggerButton == "right" && button == MouseButton.Right);

        public void Dispose()
        {
            if (_hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
        }
    }

    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT { public int type; public InputUnion u; }
        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx, dy;
            public uint mouseData, dwFlags, time;
            public IntPtr dwExtraInfo;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk, wScan;
            public uint dwFlags, time;
            public IntPtr dwExtraInfo;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT { public uint uMsg; public ushort wParamL, wParamH; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
        [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] private static extern bool OpenClipboard(IntPtr hWndNewOwner);
        [DllImport("user32.dll")] private static extern bool CloseClipboard();
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint uFormat);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr hMem);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        private const int INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const ushort VK_CONTROL = 0x11;
        private const ushort VK_C = 0x43;

        public static void SendCtrlC()
        {
            var inputs = new INPUT[4];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].u.ki.wVk = VK_CONTROL;
            inputs[1].type = INPUT_KEYBOARD;
            inputs[1].u.ki.wVk = VK_C;
            inputs[2].type = INPUT_KEYBOARD;
            inputs[2].u.ki.wVk = VK_C;
            inputs[2].u.ki.dwFlags = KEYEVENTF_KEYUP;
            inputs[3].type = INPUT_KEYBOARD;
            inputs[3].u.ki.wVk = VK_CONTROL;
            inputs[3].u.ki.dwFlags = KEYEVENTF_KEYUP;
            SendInput(4, inputs, Marshal.SizeOf<INPUT>());
        }

        /// <summary>Copies the current selection with Ctrl+C and returns the text.</summary>
        public static string CopySelection(int timeoutMs = 700)
        {
            uint before = GetClipboardSequenceNumber();
            SendCtrlC();
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                if (GetClipboardSequenceNumber() != before)
                {
                    break;
                }
                Thread.Sleep(20);
            }
            return ReadClipboardText();
        }

        public static string ReadClipboardText()
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (OpenClipboard(IntPtr.Zero))
                {
                    try
                    {
                        IntPtr handle = GetClipboardData(13 /* CF_UNICODETEXT */);
                        if (handle == IntPtr.Zero) return null;
                        IntPtr pointer = GlobalLock(handle);
                        if (pointer == IntPtr.Zero) return null;
                        try
                        {
                            string text = Marshal.PtrToStringUni(pointer);
                            return text?.Trim();
                        }
                        finally { GlobalUnlock(handle); }
                    }
                    finally { CloseClipboard(); }
                }
                Thread.Sleep(30);
            }
            return null;
        }

        public static Point CursorPosition => Cursor.Position;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        public static bool IsForegroundFullscreen()
        {
            try
            {
                var handle = GetForegroundWindow();
                if (handle == IntPtr.Zero) return false;
                if (!GetWindowRect(handle, out var rect)) return false;
                var monitor = MonitorFromWindow(handle, 2 /* MONITOR_DEFAULTTONEAREST */);
                var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (!GetMonitorInfo(monitor, ref info)) return false;
                var bounds = info.rcMonitor;
                return rect.Left <= bounds.Left + 1 && rect.Top <= bounds.Top + 1 &&
                       rect.Right >= bounds.Right - 1 && rect.Bottom >= bounds.Bottom - 1;
            }
            catch { return false; }
        }

        public static void Speak(string text, string language)
        {
            var thread = new Thread(() =>
            {
                try
                {
                    var type = Type.GetTypeFromProgID("SAPI.SpVoice");
                    if (type == null) return;
                    dynamic voice = Activator.CreateInstance(type);
                    voice.Speak(text, 0);
                }
                catch { }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
        }
    }

    public sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        private const int WM_HOTKEY = 0x0312;
        public event Action<int> Pressed;

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                Pressed?.Invoke(m.WParam.ToInt32());
            }
            base.WndProc(ref m);
        }

        public void Dispose() => DestroyHandle();
    }
}
