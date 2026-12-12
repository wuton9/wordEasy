using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WordEasy;

public sealed class AppContext : ApplicationContext
{
	private readonly NotifyIcon tray;

	private readonly MouseHook hook;

	private readonly PopupForm popup;

	private readonly HotkeyWindow hotkeyWindow = new HotkeyWindow();

	private SettingsForm settings;

	private HistoryForm history;

	private WordbookForm wordbook;

	private readonly EventWaitHandle activation;

	private readonly System.Windows.Forms.Timer activationTimer;

	private volatile bool activationRequested;

	private Action<MouseButton> captureCallback;

	private bool manualPaused;

	private bool fullscreenPaused;

	private readonly System.Windows.Forms.Timer fullscreenTimer;

	public AppContext()
	{
		Store.Load();
		hook = new MouseHook
		{
			TriggerButton = MousePart(Store.Config.Trigger)
		};
		popup = new PopupForm();
		popup.OpenSettingsRequested += ShowSettings;
		popup.OpenWordbookRequested += ShowWordbook;
		hook.ButtonDown += OnButtonDown;
		hook.AutoSelect += OnAutoSelect;
		hook.Start();
		hotkeyWindow.Pressed += delegate(int id)
		{
			switch (id)
			{
			case 1:
				HandleTrigger(Cursor.Position);
				break;
			case 2:
				Quit();
				break;
			}
		};
		RegisterHotkey();
		ContextMenuStrip contextMenuStrip = new ContextMenuStrip
		{
			Items = 
			{
				{
					"设置…",
					(Image?)null,
					(EventHandler?)delegate
					{
						ShowSettings();
					}
				},
				{
					"单词本…",
					(Image?)null,
					(EventHandler?)delegate
					{
						ShowWordbook();
					}
				},
				{
					"历史记录…",
					(Image?)null,
					(EventHandler?)delegate
					{
						ShowHistory();
					}
				},
				(ToolStripItem)new ToolStripSeparator()
			}
		};
		ToolStripMenuItem pauseItem = new ToolStripMenuItem("暂停取词");
		pauseItem.Click += delegate
		{
			manualPaused = !manualPaused;
			pauseItem.Checked = manualPaused;
			pauseItem.Text = (manualPaused ? "恢复取词" : "暂停取词");
			ApplyPause();
			if (manualPaused)
			{
				popup.Hide();
			}
		};
		contextMenuStrip.Items.Add(pauseItem);
		contextMenuStrip.Items.Add(new ToolStripSeparator());
		contextMenuStrip.Items.Add("打开日志", null, delegate
		{
			OpenPath(Paths.LogFile);
		});
		contextMenuStrip.Items.Add("打开数据文件夹", null, delegate
		{
			OpenPath(Paths.DataDir);
		});
		contextMenuStrip.Items.Add(new ToolStripSeparator());
		contextMenuStrip.Items.Add("卸载沃得易…", null, delegate
		{
			Installer.Uninstall();
		});
		contextMenuStrip.Items.Add("退出", null, delegate
		{
			Quit();
		});
		Icon icon = null;
		try
		{
			icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
		}
		catch
		{
		}
		tray = new NotifyIcon
		{
			Icon = (icon ?? SystemIcons.Application),
			Visible = true,
			Text = "沃得易 (Easy Word)",
			ContextMenuStrip = contextMenuStrip
		};
		tray.DoubleClick += delegate
		{
			ShowSettings();
		};
		activation = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, "Local\\WordEasy_Activate");
		Thread thread = new Thread((ThreadStart)delegate
		{
			while (true)
			{
				activation.WaitOne();
				activationRequested = true;
			}
		});
		thread.IsBackground = true;
		thread.Start();
		activationTimer = new System.Windows.Forms.Timer
		{
			Interval = 300
		};
		activationTimer.Tick += delegate
		{
			if (activationRequested)
			{
				activationRequested = false;
				ShowSettings();
			}
		};
		activationTimer.Start();
		fullscreenTimer = new System.Windows.Forms.Timer
		{
			Interval = 1000
		};
		fullscreenTimer.Tick += delegate
		{
			bool flag = !popup.Visible && Native.IsForegroundFullscreen();
			if (flag != fullscreenPaused)
			{
				fullscreenPaused = flag;
				Store.Log(flag ? "paused: fullscreen app detected" : "resumed");
			}
			ApplyPause();
		};
		fullscreenTimer.Start();
		// 与参考实现一致：auto 模式首次启动（或超过 7 天）后台自动测速，之后按最快源优先。
		try
		{
			if (Store.Config.TranslationSource == "auto" && Translator.NeedsSpeedTest())
			{
				Task.Run(async delegate
				{
					await Translator.AutoSpeedTestAsync();
				});
			}
		}
		catch
		{
		}
		if (!Store.Config.FirstRunDone)
		{
			Store.Config.FirstRunDone = true;
			Store.SaveConfig();
			System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer
			{
				Interval = 400
			};
			timer.Tick += delegate
			{
				timer.Stop();
				timer.Dispose();
				ShowSettings();
			};
			timer.Start();
		}
	}

	private void ApplyPause()
	{
		hook.Paused = manualPaused || fullscreenPaused;
		if (hook.Paused)
		{
			popup.Hide();
		}
	}

	private static string MousePart(string trigger)
	{
		trigger = string.IsNullOrWhiteSpace(trigger) ? "xbutton2" : trigger;
		if (!trigger.StartsWith("hotkey:"))
		{
			return trigger;
		}
		return "none";
	}

	private void OnButtonDown(MouseButton button, Point point)
	{
		if (captureCallback != null)
		{
			Action<MouseButton> action = captureCallback;
			captureCallback = null;
			action(button);
		}
		else if (Store.Config.Trigger switch
		{
			"xbutton1" => button == MouseButton.XButton1, 
			"xbutton2" => button == MouseButton.XButton2, 
			"middle" => button == MouseButton.Middle, 
			"right" => button == MouseButton.Right, 
			_ => false, 
		})
		{
			HandleTrigger(point);
		}
	}

	private void OnAutoSelect(Point point)
	{
		if (!Store.Config.AutoTranslateSelection || !popup.Visible)
		{
			return;
		}
		// FIX: dragging/resizing the popup itself also produces mouse LButton drags,
		// which used to re-trigger a translation of stale clipboard content. Never
		// auto-translate for clicks that land on the popup window.
		if (popup.Bounds.Contains(point))
		{
			return;
		}
		HandleTrigger(point);
	}

	private async void HandleTrigger(Point anchor)
	{
		if (manualPaused || fullscreenPaused)
		{
			return;
		}
		// A fresh selection may follow the new selection position even if the user had
		// moved/resized the previous popup (documented behaviour).
		popup.ResetUserPlacement();
		popup.ShowLoading("", null, anchor);
		try
		{
			var (text, context, rectangle) = await Task.Run(delegate
			{
				(Rectangle?, string) tuple2 = ContextReader.Read();
				return (selected: Native.CopySelection(), sentence: tuple2.Item2, rect: tuple2.Item1);
			});
			if (string.IsNullOrWhiteSpace(text))
			{
				popup.ShowError(L10n.T("empty"));
				return;
			}
			Point value = (rectangle.HasValue ? new Point(rectangle.Value.X + rectangle.Value.Width / 2, rectangle.Value.Bottom) : anchor);
			await popup.TranslateAsync(text, context, value);
		}
		catch (Exception ex)
		{
			Store.Log("trigger error: " + ex.Message);
			popup.ShowError(PopupForm.FriendlyError(ex));
		}
	}

	public void CaptureTrigger(SettingsForm owner)
	{
		CaptureForm dialog = new CaptureForm();
		try
		{
			captureCallback = delegate(MouseButton button)
			{
				string text = button switch
				{
					MouseButton.XButton2 => "xbutton2", 
					MouseButton.XButton1 => "xbutton1", 
					MouseButton.Middle => "middle", 
					MouseButton.Right => "right", 
					_ => null, 
				};
				if (text != null)
				{
					dialog.SetResult(text);
				}
			};
			DialogResult num = dialog.ShowDialog(owner);
			captureCallback = null;
			if (num == DialogResult.OK && !string.IsNullOrEmpty(dialog.Result))
			{
				Store.Config.Trigger = dialog.Result;
				Store.SaveConfig();
				hook.TriggerButton = MousePart(dialog.Result);
				RegisterHotkey();
				owner.RefreshTrigger();
			}
		}
		finally
		{
			if (dialog != null)
			{
				((IDisposable)dialog).Dispose();
			}
		}
	}

	private void RegisterHotkey()
	{
		UnregisterHotkey();
		RegisterQuitHotkey();
		string trigger = Store.Config.Trigger ?? "xbutton2";
		if (!trigger.StartsWith("hotkey:"))
		{
			return;
		}
		string[] array = trigger.Substring(7).Split('+');
		uint num = 0u;
		Keys keys = Keys.None;
		string[] array2 = array;
		foreach (string text in array2)
		{
			switch (text.ToLowerInvariant())
			{
			case "ctrl":
				num |= 2;
				continue;
			case "alt":
				num |= 1;
				continue;
			case "shift":
				num |= 4;
				continue;
			case "win":
				num |= 8;
				continue;
			}
			if (Enum.TryParse<Keys>(text, ignoreCase: true, out var result))
			{
				keys = result;
			}
		}
		if (keys != Keys.None)
		{
			num |= 0x4000u;
			RegisterHotKey(hotkeyWindow.Handle, 1, num, (uint)keys);
		}
	}

	private void RegisterQuitHotkey()
	{
		RegisterHotKey(hotkeyWindow.Handle, 2, 3u | 0x4000u, 81u);
	}

	private void UnregisterHotkey()
	{
		UnregisterHotKey(hotkeyWindow.Handle, 1);
		UnregisterHotKey(hotkeyWindow.Handle, 2);
	}

	[DllImport("user32.dll")]
	private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

	[DllImport("user32.dll")]
	private static extern bool UnregisterHotKey(nint hWnd, int id);

	public void ShowSettings()
	{
		if (settings == null || settings.IsDisposed)
		{
			settings = new SettingsForm(this);
		}
		settings.Show();
		settings.WindowState = FormWindowState.Normal;
		settings.BringToFront();
		settings.Activate();
	}

	public void ShowWordbook()
	{
		if (wordbook == null || wordbook.IsDisposed)
		{
			wordbook = new WordbookForm();
		}
		wordbook.Reload();
		wordbook.Show();
		wordbook.BringToFront();
		wordbook.Activate();
	}

	public void ShowHistory()
	{
		if (history == null || history.IsDisposed)
		{
			history = new HistoryForm();
		}
		history.Reload();
		history.Show();
		history.BringToFront();
		history.Activate();
	}

	private void OpenPath(string path)
	{
		try
		{
			if (File.Exists(path) || Directory.Exists(path))
			{
				Process.Start(new ProcessStartInfo
				{
					FileName = path,
					UseShellExecute = true
				});
			}
		}
		catch
		{
		}
	}

	private void Quit()
	{
		tray.Visible = false;
		hook.Dispose();
		hotkeyWindow.Dispose();
		activationTimer.Stop();
		fullscreenTimer?.Stop();
		try
		{
			popup.Dispose();
			tray.Dispose();
		}
		catch
		{
		}
		Application.Exit();
	}
}
