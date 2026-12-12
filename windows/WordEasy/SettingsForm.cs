using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WordEasy
{
    public sealed class SettingsForm : Form
    {
        private readonly AppContext app;
        private readonly Label triggerValue;
        private readonly ComboBox targetBox;
        private readonly ComboBox modeBox;
        private readonly ComboBox cornerBox;
        private readonly TrackBar opacityBar;
        private readonly CheckBox autoTranslate;
        private readonly CheckBox showIpa;
        private readonly CheckBox showPos;
        private readonly CheckBox showExamples;
        private readonly CheckBox showContext;
        private readonly CheckBox autostart;

        public SettingsForm(AppContext app)
        {
            this.app = app;
            Text = "沃得易 设置";
            Width = 560;
            Height = 640;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9.5f);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(18),
                AutoScroll = true
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));

            int row = 0;
            void AddRow(string label, Control control)
            {
                root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                root.Controls.Add(new Label
                {
                    Text = label,
                    AutoSize = true,
                    Anchor = AnchorStyles.Left,
                    Margin = new Padding(0, 8, 0, 8)
                }, 0, row);
                control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                root.Controls.Add(control, 1, row);
                row++;
            }

            triggerValue = new Label
            {
                Text = TriggerText(),
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold)
            };
            var changeButton = new Button { Text = "修改", Width = 64, Height = 26 };
            changeButton.Click += (_, _) => app.CaptureTrigger(this);
            var triggerPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            triggerPanel.Controls.Add(triggerValue);
            triggerPanel.Controls.Add(changeButton);
            AddRow("触发按键", triggerPanel);

            targetBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240 };
            foreach (var language in Languages.All) targetBox.Items.Add(language);
            targetBox.SelectedIndex = Math.Max(0, Languages.All.FindIndex(l => l.Code == Store.Config.TargetLang));
            targetBox.SelectedIndexChanged += (_, _) =>
            {
                if (targetBox.SelectedItem is TargetLanguage language)
                {
                    Store.Config.TargetLang = language.Code;
                    Store.SaveConfig();
                }
            };
            AddRow("翻译目标语言", targetBox);

            var speedButton = new Button { Text = "测速", Width = 64, Height = 26 };
            var speedLabel = new Label { AutoSize = true, ForeColor = Color.Gray };
            speedButton.Click += async (_, _) =>
            {
                speedButton.Enabled = false;
                speedLabel.Text = "测速中…";
                var results = await new Translator().TestLatencyAsync(Store.Config.TargetLang);
                Store.Config.Latency = results;
                Store.SaveConfig();
                speedLabel.Text = string.Join("  ", results.Select(kv =>
                    $"{kv.Key} {(kv.Value >= 90 ? "-" : kv.Value.ToString("0.00") + "s")}"));
                speedButton.Enabled = true;
            };
            var speedPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            speedPanel.Controls.Add(speedButton);
            speedPanel.Controls.Add(speedLabel);
            AddRow("翻译源测速", speedPanel);

            modeBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
            modeBox.Items.AddRange(new object[] { L10n.T("card"), L10n.T("bubble"), L10n.T("fixed") });
            modeBox.SelectedIndex = Store.Config.DisplayMode switch
            {
                "bubble" => 1,
                "fixed" => 2,
                _ => 0
            };
            modeBox.SelectedIndexChanged += (_, _) =>
            {
                Store.Config.DisplayMode = modeBox.SelectedIndex switch { 1 => "bubble", 2 => "fixed", _ => "card" };
                Store.SaveConfig();
            };
            AddRow("显示模式", modeBox);

            opacityBar = new TrackBar { Minimum = 30, Maximum = 100, TickFrequency = 10, Value = (int)Math.Round(Store.Config.BubbleOpacity * 100) };
            opacityBar.ValueChanged += (_, _) =>
            {
                Store.Config.BubbleOpacity = opacityBar.Value / 100.0;
                Store.SaveConfig();
            };
            AddRow("气泡不透明度 (%)", opacityBar);

            cornerBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
            cornerBox.Items.AddRange(new object[] { "右下", "左下", "右上", "左上" });
            cornerBox.SelectedIndex = Store.Config.FixedCorner switch
            {
                "bottomLeft" => 1,
                "topRight" => 2,
                "topLeft" => 3,
                _ => 0
            };
            cornerBox.SelectedIndexChanged += (_, _) =>
            {
                Store.Config.FixedCorner = cornerBox.SelectedIndex switch
                {
                    1 => "bottomLeft",
                    2 => "topRight",
                    3 => "topLeft",
                    _ => "bottomRight"
                };
                Store.SaveConfig();
            };
            AddRow("固定位置", cornerBox);

            autoTranslate = new CheckBox { Text = "鼠标选中文字后自动翻译", Checked = Store.Config.AutoTranslateSelection, AutoSize = true };
            autoTranslate.CheckedChanged += (_, _) => { Store.Config.AutoTranslateSelection = autoTranslate.Checked; Store.SaveConfig(); };
            AddRow("", autoTranslate);

            showIpa = new CheckBox { Text = "显示音标", Checked = Store.Config.ShowIPA, AutoSize = true };
            showIpa.CheckedChanged += (_, _) => { Store.Config.ShowIPA = showIpa.Checked; Store.SaveConfig(); };
            AddRow("显示内容", showIpa);

            showPos = new CheckBox { Text = "显示词性", Checked = Store.Config.ShowPOS, AutoSize = true };
            showPos.CheckedChanged += (_, _) => { Store.Config.ShowPOS = showPos.Checked; Store.SaveConfig(); };
            AddRow("", showPos);

            showExamples = new CheckBox { Text = "显示例句", Checked = Store.Config.ShowExamples, AutoSize = true };
            showExamples.CheckedChanged += (_, _) => { Store.Config.ShowExamples = showExamples.Checked; Store.SaveConfig(); };
            AddRow("", showExamples);

            showContext = new CheckBox { Text = "显示上下文句子", Checked = Store.Config.ShowContext, AutoSize = true };
            showContext.CheckedChanged += (_, _) => { Store.Config.ShowContext = showContext.Checked; Store.SaveConfig(); };
            AddRow("", showContext);

            autostart = new CheckBox { Text = "开机自启", Checked = IsAutostartEnabled(), AutoSize = true };
            autostart.CheckedChanged += (_, _) => SetAutostart(autostart.Checked);
            AddRow("", autostart);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(10) };
            var wordbook = new Button { Text = "单词本", Width = 88 };
            wordbook.Click += (_, _) => app.ShowWordbook();
            var history = new Button { Text = "历史记录", Width = 88 };
            history.Click += (_, _) => app.ShowHistory();
            var uninstall = new Button { Text = "卸载…", Width = 72 };
            uninstall.Click += (_, _) => Installer.Uninstall();
            var close = new Button { Text = "关闭", Width = 72 };
            close.Click += (_, _) => Hide();
            buttons.Controls.Add(wordbook);
            buttons.Controls.Add(history);
            buttons.Controls.Add(uninstall);
            buttons.Controls.Add(close);

            Controls.Add(root);
            Controls.Add(buttons);
        }

        public void RefreshTrigger()
        {
            triggerValue.Text = TriggerText();
        }

        private static string TriggerText()
        {
            var trigger = Store.Config.Trigger;
            if (trigger.StartsWith("hotkey:")) return "键盘 " + trigger.Substring(7).ToUpperInvariant();
            return trigger switch
            {
                "xbutton2" => "鼠标前侧键",
                "xbutton1" => "鼠标后侧键",
                "middle" => "鼠标中键",
                "right" => "鼠标右键",
                _ => trigger
            };
        }

        private static string RunKey => @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static bool IsAutostartEnabled()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("WordEasy") != null;
        }

        public static void SetAutostart(bool enabled)
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
            {
                key.SetValue("WordEasy", "\"" + Application.ExecutablePath + "\" --autostart");
            }
            else
            {
                key.DeleteValue("WordEasy", false);
            }
            Store.Config.LaunchAtLogin = enabled;
            Store.SaveConfig();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
            base.OnFormClosing(e);
        }
    }
}
