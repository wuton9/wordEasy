using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WordEasy
{
    public sealed class AppContext : ApplicationContext
    {
        private readonly NotifyIcon tray;
        private readonly MouseHook hook;
        private readonly PopupForm popup;
        private readonly HotkeyWindow hotkeyWindow = new();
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
            hook = new MouseHook { TriggerButton = MousePart(Store.Config.Trigger) };
            popup = new PopupForm();
            popup.OpenSettingsRequested += ShowSettings;
            popup.OpenWordbookRequested += ShowWordbook;

            hook.ButtonDown += OnButtonDown;
            hook.AutoSelect += OnAutoSelect;
            hook.Start();

            hotkeyWindow.Pressed += id =>
            {
                if (id == 1) HandleTrigger(Cursor.Position);
                else if (id == 2) Quit();
            };
            RegisterHotkey();

            var menu = new ContextMenuStrip();
            menu.Items.Add("设置…", null, (_, _) => ShowSettings());
            menu.Items.Add("单词本…", null, (_, _) => ShowWordbook());
            menu.Items.Add("历史记录…", null, (_, _) => ShowHistory());
            menu.Items.Add(new ToolStripSeparator());
            var pauseItem = new ToolStripMenuItem("暂停取词");
            pauseItem.Click += (_, _) =>
            {
                manualPaused = !manualPaused;
                pauseItem.Checked = manualPaused;
                pauseItem.Text = manualPaused ? "恢复取词" : "暂停取词";
                ApplyPause();
                if (manualPaused) popup.Hide();
            };
            menu.Items.Add(pauseItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("打开日志", null, (_, _) => OpenPath(Paths.LogFile));
            menu.Items.Add("打开数据文件夹", null, (_, _) => OpenPath(Paths.DataDir));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("卸载沃得易…", null, (_, _) => Installer.Uninstall());
            menu.Items.Add("退出", null, (_, _) => Quit());

            Icon icon = null;
            try { icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            tray = new NotifyIcon
            {
                Icon = icon ?? SystemIcons.Application,
                Visible = true,
                Text = "沃得易 (Easy Word)",
                ContextMenuStrip = menu
            };
            tray.DoubleClick += (_, _) => ShowSettings();

            activation = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\WordEasy_Activate");
            var thread = new Thread(() =>
            {
                while (true)
                {
                    activation.WaitOne();
                    activationRequested = true;
                }
            }) { IsBackground = true };
            thread.Start();

            activationTimer = new System.Windows.Forms.Timer { Interval = 300 };
            activationTimer.Tick += (_, _) =>
            {
                if (activationRequested)
                {
                    activationRequested = false;
                    ShowSettings();
                }
            };
            activationTimer.Start();

            fullscreenTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            fullscreenTimer.Tick += (_, _) =>
            {
                bool fullscreen = !popup.Visible && Native.IsForegroundFullscreen();
                if (fullscreen != fullscreenPaused)
                {
                    fullscreenPaused = fullscreen;
                    Store.Log(fullscreen ? "paused: fullscreen app detected" : "resumed");
                }
                ApplyPause();
            };
            fullscreenTimer.Start();

            if (!Store.Config.FirstRunDone)
            {
                Store.Config.FirstRunDone = true;
                Store.SaveConfig();
                var timer = new System.Windows.Forms.Timer { Interval = 400 };
                timer.Tick += (_, _) => { timer.Stop(); timer.Dispose(); ShowSettings(); };
                timer.Start();
            }
        }

        private void ApplyPause()
        {
            hook.Paused = manualPaused || fullscreenPaused;
            if (hook.Paused) popup.Hide();
        }

        private static string MousePart(string trigger) =>
            trigger.StartsWith("hotkey:") ? "none" : trigger;

        private void OnButtonDown(MouseButton button, Point point)
        {
            if (captureCallback != null)
            {
                var callback = captureCallback;
                captureCallback = null;
                callback(button);
                return;
            }
            string trigger = Store.Config.Trigger;
            bool matches = trigger switch
            {
                "xbutton1" => button == MouseButton.XButton1,
                "xbutton2" => button == MouseButton.XButton2,
                "middle" => button == MouseButton.Middle,
                "right" => button == MouseButton.Right,
                _ => false
            };
            if (matches) HandleTrigger(point);
        }

        private void OnAutoSelect(Point point)
        {
            if (!Store.Config.AutoTranslateSelection) return;
            if (!popup.Visible) return;
            HandleTrigger(point);
        }

        private async void HandleTrigger(Point anchor)
        {
            if (manualPaused || fullscreenPaused) return;
            popup.ShowLoading("", null, anchor);
            try
            {
                var (text, context, rect) = await Task.Run(() =>
                {
                    var ctx = ContextReader.Read();
                    var selected = Native.CopySelection();
                    return (selected, ctx.sentence, ctx.rect);
                });
                if (string.IsNullOrWhiteSpace(text))
                {
                    popup.ShowError(L10n.T("empty"));
                    return;
                }
                Point position = rect.HasValue
                    ? new Point(rect.Value.X + rect.Value.Width / 2, rect.Value.Bottom)
                    : anchor;
                await popup.TranslateAsync(text, context, position);
            }
            catch (Exception ex)
            {
                Store.Log("trigger error: " + ex.Message);
                popup.ShowError(ex.Message);
            }
        }

        public void CaptureTrigger(SettingsForm owner)
        {
            using var dialog = new CaptureForm();
            captureCallback = button =>
            {
                string name = button switch
                {
                    MouseButton.XButton2 => "xbutton2",
                    MouseButton.XButton1 => "xbutton1",
                    MouseButton.Middle => "middle",
                    MouseButton.Right => "right",
                    _ => null
                };
                if (name != null)
                {
                    dialog.SetResult(name);
                }
            };
            var result = dialog.ShowDialog(owner);
            captureCallback = null;
            if (result == DialogResult.OK && !string.IsNullOrEmpty(dialog.Result))
            {
                Store.Config.Trigger = dialog.Result;
                Store.SaveConfig();
                hook.TriggerButton = MousePart(dialog.Result);
                RegisterHotkey();
                owner.RefreshTrigger();
            }
        }

        private void RegisterHotkey()
        {
            UnregisterHotkey();
            RegisterQuitHotkey();
            var trigger = Store.Config.Trigger;
            if (!trigger.StartsWith("hotkey:")) return;
            var combo = trigger.Substring(7).Split('+');
            uint modifiers = 0;
            Keys key = Keys.None;
            foreach (var part in combo)
            {
                switch (part.ToLowerInvariant())
                {
                    case "ctrl": modifiers |= 0x0002; break;
                    case "alt": modifiers |= 0x0001; break;
                    case "shift": modifiers |= 0x0004; break;
                    case "win": modifiers |= 0x0008; break;
                    default:
                        if (Enum.TryParse<Keys>(part, true, out var parsed)) key = parsed;
                        break;
                }
            }
            if (key == Keys.None) return;
            RegisterHotKey(hotkeyWindow.Handle, 1, modifiers, (uint)key);
        }

        private void RegisterQuitHotkey()
        {
            RegisterHotKey(hotkeyWindow.Handle, 2, 0x0003 /* Ctrl+Alt */, 0x51 /* Q */);
        }

        private void UnregisterHotkey()
        {
            UnregisterHotKey(hotkeyWindow.Handle, 1);
            UnregisterHotKey(hotkeyWindow.Handle, 2);
        }

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public void ShowSettings()
        {
            settings ??= new SettingsForm(this);
            settings.Show();
            settings.WindowState = FormWindowState.Normal;
            settings.BringToFront();
            settings.Activate();
        }

        public void ShowWordbook()
        {
            wordbook ??= new WordbookForm();
            wordbook.Reload();
            wordbook.Show();
            wordbook.BringToFront();
            wordbook.Activate();
        }

        public void ShowHistory()
        {
            history ??= new HistoryForm();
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
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = path,
                        UseShellExecute = true
                    });
                }
            }
            catch { }
        }

        private void Quit()
        {
            tray.Visible = false;
            hook.Dispose();
            hotkeyWindow.Dispose();
            activationTimer.Stop();
            fullscreenTimer?.Stop();
            Application.Exit();
        }
    }

    public sealed class CaptureForm : Form
    {
        public string Result { get; private set; }
        private readonly Label label;
        private bool closed;

        public CaptureForm()
        {
            Text = "设置触发键";
            Width = 380;
            Height = 150;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            label = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Text = "请按下鼠标侧键，或组合键（如 Ctrl+Alt+T）\nEsc 取消",
                Font = new Font("Microsoft YaHei UI", 10f)
            };
            Controls.Add(label);
            KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                    return;
                }
                if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
                {
                    return;
                }
                var parts = new System.Collections.Generic.List<string>();
                if (e.Control) parts.Add("ctrl");
                if (e.Alt) parts.Add("alt");
                if (e.Shift) parts.Add("shift");
                if (parts.Count == 0 && !(e.KeyCode >= Keys.F1 && e.KeyCode <= Keys.F12))
                {
                    label.Text = "需要与 Ctrl / Alt / Shift 组合使用";
                    return;
                }
                parts.Add(e.KeyCode.ToString().ToLowerInvariant());
                SetResult("hotkey:" + string.Join("+", parts));
            };
        }

        public void SetResult(string value)
        {
            if (closed) return;
            closed = true;
            Result = value;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
