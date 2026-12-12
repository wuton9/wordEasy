using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WordEasy;

public static class Native
{
	private struct INPUT
	{
		public int type;

		public InputUnion u;
	}

	[StructLayout(LayoutKind.Explicit)]
	private struct InputUnion
	{
		[FieldOffset(0)]
		public MOUSEINPUT mi;

		[FieldOffset(0)]
		public KEYBDINPUT ki;

		[FieldOffset(0)]
		public HARDWAREINPUT hi;
	}

	private struct MOUSEINPUT
	{
		public int dx;

		public int dy;

		public uint mouseData;

		public uint dwFlags;

		public uint time;

		public nint dwExtraInfo;
	}

	private struct KEYBDINPUT
	{
		public ushort wVk;

		public ushort wScan;

		public uint dwFlags;

		public uint time;

		public nint dwExtraInfo;
	}

	private struct HARDWAREINPUT
	{
		public uint uMsg;

		public ushort wParamL;

		public ushort wParamH;
	}

	private struct RECT
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private struct MONITORINFO
	{
		public int cbSize;

		public RECT rcMonitor;

		public RECT rcWork;

		public uint dwFlags;
	}

	private const int INPUT_KEYBOARD = 1;

	private const uint KEYEVENTF_KEYUP = 2u;

	private const ushort VK_CONTROL = 17;

	private const ushort VK_C = 67;

	public static Point CursorPosition => Cursor.Position;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

	[DllImport("user32.dll")]
	private static extern uint GetClipboardSequenceNumber();

	[DllImport("user32.dll")]
	private static extern bool OpenClipboard(nint hWndNewOwner);

	[DllImport("user32.dll")]
	private static extern bool CloseClipboard();

	[DllImport("user32.dll")]
	private static extern bool EmptyClipboard();

	[DllImport("user32.dll")]
	private static extern nint SetClipboardData(uint uFormat, nint hMem);

	[DllImport("kernel32.dll")]
	private static extern nint GlobalAlloc(uint uFlags, UIntPtr dwBytes);

	[DllImport("kernel32.dll")]
	private static extern nint GlobalFree(nint hMem);

	[DllImport("user32.dll")]
	private static extern nint GetClipboardData(uint uFormat);

	[DllImport("kernel32.dll")]
	private static extern nint GlobalLock(nint hMem);

	[DllImport("kernel32.dll")]
	private static extern bool GlobalUnlock(nint hMem);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint hWnd);

	[DllImport("user32.dll")]
	private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, nuint dwExtraInfo);

	public static void SendCtrlC()
	{
		INPUT[] array = new INPUT[4];
		array[0].type = 1;
		array[0].u.ki.wVk = 17;
		array[1].type = 1;
		array[1].u.ki.wVk = 67;
		array[2].type = 1;
		array[2].u.ki.wVk = 67;
		array[2].u.ki.dwFlags = 2u;
		array[3].type = 1;
		array[3].u.ki.wVk = 17;
		array[3].u.ki.dwFlags = 2u;
		SendInput(4u, array, Marshal.SizeOf<INPUT>());
	}

	public static string CopySelection(int timeoutMs = 700)
	{
		string previous = ReadClipboardText();
		uint clipboardSequenceNumber = GetClipboardSequenceNumber();
		SendCtrlC();
		Stopwatch stopwatch = Stopwatch.StartNew();
		while (stopwatch.ElapsedMilliseconds < timeoutMs && GetClipboardSequenceNumber() == clipboardSequenceNumber)
		{
			Thread.Sleep(20);
		}
		// FIX: if Ctrl+C did not change the clipboard within the timeout, there was no
		// selection (or the target app ignored the keystroke). Returning the previous
		// clipboard content here made the app translate stale text from the clipboard.
		bool copied = GetClipboardSequenceNumber() != clipboardSequenceNumber;
		string text = (copied ? ReadClipboardText() : null);
		// Restore the user's clipboard: looking a word up must not silently destroy
		// whatever they had copied before.
		if (!string.IsNullOrEmpty(previous) && !string.Equals(previous, text, StringComparison.Ordinal))
		{
			RestoreClipboardText(previous);
		}
		return text;
	}

	private static void RestoreClipboardText(string text)
	{
		try
		{
			for (int i = 0; i < 5; i++)
			{
				if (!OpenClipboard(IntPtr.Zero))
				{
					Thread.Sleep(30);
					continue;
				}
				try
				{
					byte[] bytes = Encoding.Unicode.GetBytes(text + "\0");
					nint hMem = GlobalAlloc(0x0042u, (UIntPtr)(uint)bytes.Length);
					if (hMem == IntPtr.Zero)
					{
						return;
					}
					nint dest = GlobalLock(hMem);
					if (dest == IntPtr.Zero)
					{
						GlobalFree(hMem);
						return;
					}
					Marshal.Copy(bytes, 0, dest, bytes.Length);
					GlobalUnlock(hMem);
					EmptyClipboard();
					if (SetClipboardData(13u, hMem) == IntPtr.Zero)
					{
						GlobalFree(hMem);
					}
					return;
				}
				finally
				{
					CloseClipboard();
				}
			}
		}
		catch
		{
		}
	}

	public static string ReadClipboardText()
	{
		for (int i = 0; i < 5; i++)
		{
			if (OpenClipboard(IntPtr.Zero))
			{
				try
				{
					nint clipboardData = GetClipboardData(13u);
					if (clipboardData == IntPtr.Zero)
					{
						return null;
					}
					nint num = GlobalLock(clipboardData);
					if (num != IntPtr.Zero)
					{
						try
						{
							return Marshal.PtrToStringUni(num)?.Trim();
						}
						finally
						{
							GlobalUnlock(clipboardData);
						}
					}
					return null;
				}
				finally
				{
					CloseClipboard();
				}
			}
			Thread.Sleep(30);
		}
		return null;
	}

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint hWnd, out RECT rect);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint hwnd, uint flags);

	[DllImport("user32.dll")]
	private static extern bool GetMonitorInfo(nint monitor, ref MONITORINFO info);

	public static bool IsForegroundFullscreen()
	{
		try
		{
			nint foregroundWindow = GetForegroundWindow();
			if (foregroundWindow == IntPtr.Zero)
			{
				return false;
			}
			if (!GetWindowRect(foregroundWindow, out var rect))
			{
				return false;
			}
			nint monitor = MonitorFromWindow(foregroundWindow, 2u);
			MONITORINFO info = new MONITORINFO
			{
				cbSize = Marshal.SizeOf<MONITORINFO>()
			};
			if (!GetMonitorInfo(monitor, ref info))
			{
				return false;
			}
			RECT rcMonitor = info.rcMonitor;
			return rect.Left <= rcMonitor.Left + 1 && rect.Top <= rcMonitor.Top + 1 && rect.Right >= rcMonitor.Right - 1 && rect.Bottom >= rcMonitor.Bottom - 1;
		}
		catch
		{
			return false;
		}
	}

	public static void Speak(string text, string language)
	{
		Thread thread = new Thread((ThreadStart)delegate
		{
			try
			{
				Type typeFromProgID = Type.GetTypeFromProgID("SAPI.SpVoice");
				if (!(typeFromProgID == null))
				{
					dynamic val = Activator.CreateInstance(typeFromProgID);
					// FIX: the language argument was ignored, so an English/French word was
					// read with whatever voice happened to be the system default (usually
					// the Chinese one on a Chinese Windows). Pick the installed voice whose
					// SAPI language matches; fall back to the default voice.
					try
					{
						SelectVoice(val, language);
					}
					catch
					{
					}
					val.Speak(text, 0);
				}
			}
			catch
			{
			}
		});
		thread.SetApartmentState(ApartmentState.STA);
		thread.IsBackground = true;
		thread.Start();
	}

	private static void SelectVoice(dynamic voice, string language)
	{
		string lcid = LanguageToLcid(language);
		if (lcid == null)
		{
			return;
		}
		dynamic tokens = voice.GetVoices();
		int count = (int)tokens.Count;
		for (int i = 0; i < count; i++)
		{
			dynamic token = tokens.Item(i);
			string tokenLanguage = null;
			try
			{
				tokenLanguage = (string)token.GetAttribute("Language");
			}
			catch
			{
			}
			if (!string.IsNullOrEmpty(tokenLanguage) && tokenLanguage.Replace("0x", "").TrimStart('0').Equals(lcid.TrimStart('0'), StringComparison.OrdinalIgnoreCase))
			{
				voice.Voice = token;
				return;
			}
		}
	}

	private static string LanguageToLcid(string language)
	{
		switch (language)
		{
		case "en":
			return "409";
		case "fr":
			return "40C";
		case "zh-CN":
			return "804";
		case "zh-TW":
			return "404";
		case "de":
			return "407";
		case "es":
			return "C0A";
		case "ja":
			return "411";
		case "ko":
			return "412";
		case "ru":
			return "419";
		case "it":
			return "410";
		case "pt":
			return "816";
		case "ar":
			return "401";
		default:
			return null;
		}
	}
}
