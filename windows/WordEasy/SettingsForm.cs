using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WordEasy;

public sealed class SettingsForm : Form
{
	private readonly AppContext app;

	private readonly Label triggerValue;

	private readonly ComboBox targetBox;

	private readonly ComboBox translationSourceBox;

	private readonly ComboBox modeBox;

	private readonly ComboBox cornerBox;

	private readonly TrackBar opacityBar;

	private readonly CheckBox autoTranslate;

	private readonly CheckBox showIpa;

	private readonly CheckBox showPos;

	private readonly CheckBox showExamples;

	private readonly CheckBox showContext;

	private readonly CheckBox autostart;

	private static string RunKey => "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	public SettingsForm(AppContext app)
	{
		SettingsForm settingsForm = this;
		this.app = app;
		Text = "沃得易 设置";
		base.Width = 560;
		base.Height = 640;
		base.StartPosition = FormStartPosition.CenterScreen;
		base.FormBorderStyle = FormBorderStyle.FixedDialog;
		base.MaximizeBox = false;
		base.MinimizeBox = false;
		Font = new Font("Microsoft YaHei UI", 9.5f);
		TableLayoutPanel root = new TableLayoutPanel
		{
			Dock = DockStyle.Fill,
			ColumnCount = 2,
			Padding = new Padding(18),
			AutoScroll = true
		};
		root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
		root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
		int row = 0;
		triggerValue = new Label
		{
			Text = TriggerText(),
			AutoSize = true,
			Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold)
		};
		Button button = new Button
		{
			Text = "修改",
			Width = 64,
			Height = 26
		};
		button.Click += delegate
		{
			app.CaptureTrigger(settingsForm);
		};
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
		{
			AutoSize = true,
			WrapContents = false
		};
		flowLayoutPanel.Controls.Add(triggerValue);
		flowLayoutPanel.Controls.Add(button);
		AddRow("触发按键", flowLayoutPanel);
		targetBox = new ComboBox
		{
			DropDownStyle = ComboBoxStyle.DropDownList,
			Width = 240
		};
		foreach (TargetLanguage item in Languages.All)
		{
			targetBox.Items.Add(item);
		}
		targetBox.SelectedIndex = Math.Max(0, Languages.All.FindIndex((TargetLanguage l) => l.Code == Store.Config.TargetLang));
		targetBox.SelectedIndexChanged += delegate
		{
			if (settingsForm.targetBox.SelectedItem is TargetLanguage targetLanguage)
			{
				Store.Config.TargetLang = targetLanguage.Code;
				Store.SaveConfig();
			}
		};
		AddRow("翻译目标语言", targetBox);
		translationSourceBox = new ComboBox
		{
			DropDownStyle = ComboBoxStyle.DropDownList,
			Width = 240
		};
		translationSourceBox.Items.Add("自动（测速选择最快）");
		for (int i = 0; i < Translator.ProviderNames.Length; i++)
		{
			translationSourceBox.Items.Add(Translator.ProviderNames[i]);
		}
		translationSourceBox.SelectedIndex = SourceIndex(Store.Config.TranslationSource);
		translationSourceBox.SelectedIndexChanged += delegate
		{
			Store.Config.TranslationSource = SourceCode(settingsForm.translationSourceBox.SelectedIndex);
			Translator.ClearCooldowns();
			Store.SaveConfig();
			if (Store.Config.TranslationSource == "auto" && Translator.NeedsSpeedTest())
			{
				System.Threading.Tasks.Task.Run(async delegate
				{
					await Translator.AutoSpeedTestAsync();
				});
			}
		};
		AddRow("翻译源", translationSourceBox);
		Button speedButton = new Button
		{
			Text = "测速",
			Width = 64,
			Height = 26
		};
		Label speedLabel = new Label
		{
			AutoSize = true,
			ForeColor = Color.Gray
		};
		speedButton.Click += async delegate
		{
			speedButton.Enabled = false;
			speedLabel.Text = "测速中…";
			try
			{
				Dictionary<string, double> dictionary = await new Translator().TestLatencyAsync(Store.Config.TargetLang);
				// FIX: failed measurements (99) must not be persisted, otherwise one
				// speed test during a rate-limit window permanently ranks a dead provider
				// first (which matters for the MyMemory fallback quality).
				Store.Config.Latency = dictionary.Where((KeyValuePair<string, double> kv) => kv.Value < 90.0).ToDictionary((KeyValuePair<string, double> kv) => kv.Key, (KeyValuePair<string, double> kv) => kv.Value);
				Store.Config.LatencyTestedAt = DateTime.Now.ToString("o");
				Translator.ClearCooldowns();
				Store.SaveConfig();
				speedLabel.Text = string.Join("  ", dictionary.Select((KeyValuePair<string, double> kv) => ProviderDisplay(kv.Key) + " " + ((kv.Value >= 90.0) ? "-" : (kv.Value.ToString("0.00") + "s"))));
			}
			catch (Exception ex)
			{
				speedLabel.Text = "测速失败：" + ex.Message;
			}
			finally
			{
				if (!speedButton.IsDisposed)
				{
					speedButton.Enabled = true;
				}
			}
		};
		FlowLayoutPanel flowLayoutPanel2 = new FlowLayoutPanel
		{
			AutoSize = true,
			WrapContents = false
		};
		flowLayoutPanel2.Controls.Add(speedButton);
		flowLayoutPanel2.Controls.Add(speedLabel);
		AddRow("翻译源测速", flowLayoutPanel2);
		modeBox = new ComboBox
		{
			DropDownStyle = ComboBoxStyle.DropDownList,
			Width = 200
		};
		modeBox.Items.AddRange(new object[3]
		{
			L10n.T("card"),
			L10n.T("bubble"),
			L10n.T("fixed")
		});
		ComboBox comboBox = modeBox;
		string displayMode = Store.Config.DisplayMode;
		comboBox.SelectedIndex = ((displayMode == "bubble") ? 1 : ((displayMode == "fixed") ? 2 : 0));
		modeBox.SelectedIndexChanged += delegate
		{
			Config config = Store.Config;
			config.DisplayMode = settingsForm.modeBox.SelectedIndex switch
			{
				1 => "bubble", 
				2 => "fixed", 
				_ => "card", 
			};
			Store.SaveConfig();
		};
		AddRow("显示模式", modeBox);
		opacityBar = new TrackBar
		{
			Minimum = 30,
			Maximum = 100,
			TickFrequency = 10,
			Value = Math.Clamp((int)Math.Round(Store.Config.BubbleOpacity * 100.0), 30, 100)
		};
		opacityBar.ValueChanged += delegate
		{
			Store.Config.BubbleOpacity = (double)settingsForm.opacityBar.Value / 100.0;
			Store.SaveConfig();
		};
		AddRow("气泡不透明度 (%)", opacityBar);
		cornerBox = new ComboBox
		{
			DropDownStyle = ComboBoxStyle.DropDownList,
			Width = 160
		};
		cornerBox.Items.AddRange(new object[4] { "右下", "左下", "右上", "左上" });
		comboBox = cornerBox;
		comboBox.SelectedIndex = Store.Config.FixedCorner switch
		{
			"bottomLeft" => 1, 
			"topRight" => 2, 
			"topLeft" => 3, 
			_ => 0, 
		};
		cornerBox.SelectedIndexChanged += delegate
		{
			Config config = Store.Config;
			config.FixedCorner = settingsForm.cornerBox.SelectedIndex switch
			{
				1 => "bottomLeft", 
				2 => "topRight", 
				3 => "topLeft", 
				_ => "bottomRight", 
			};
			Store.SaveConfig();
		};
		AddRow("固定位置", cornerBox);
		autoTranslate = new CheckBox
		{
			Text = "鼠标选中文字后自动翻译",
			Checked = Store.Config.AutoTranslateSelection,
			AutoSize = true
		};
		autoTranslate.CheckedChanged += delegate
		{
			Store.Config.AutoTranslateSelection = settingsForm.autoTranslate.Checked;
			Store.SaveConfig();
		};
		AddRow("", autoTranslate);
		showIpa = new CheckBox
		{
			Text = "显示音标",
			Checked = Store.Config.ShowIPA,
			AutoSize = true
		};
		showIpa.CheckedChanged += delegate
		{
			Store.Config.ShowIPA = settingsForm.showIpa.Checked;
			Store.SaveConfig();
		};
		AddRow("显示内容", showIpa);
		showPos = new CheckBox
		{
			Text = "显示词性",
			Checked = Store.Config.ShowPOS,
			AutoSize = true
		};
		showPos.CheckedChanged += delegate
		{
			Store.Config.ShowPOS = settingsForm.showPos.Checked;
			Store.SaveConfig();
		};
		AddRow("", showPos);
		showExamples = new CheckBox
		{
			Text = "显示例句",
			Checked = Store.Config.ShowExamples,
			AutoSize = true
		};
		showExamples.CheckedChanged += delegate
		{
			Store.Config.ShowExamples = settingsForm.showExamples.Checked;
			Store.SaveConfig();
		};
		AddRow("", showExamples);
		showContext = new CheckBox
		{
			Text = "显示上下文句子",
			Checked = Store.Config.ShowContext,
			AutoSize = true
		};
		showContext.CheckedChanged += delegate
		{
			Store.Config.ShowContext = settingsForm.showContext.Checked;
			Store.SaveConfig();
		};
		AddRow("", showContext);
		autostart = new CheckBox
		{
			Text = "开机自启",
			Checked = IsAutostartEnabled(),
			AutoSize = true
		};
		autostart.CheckedChanged += delegate
		{
			SetAutostart(settingsForm.autostart.Checked);
		};
		AddRow("", autostart);
		FlowLayoutPanel flowLayoutPanel3 = new FlowLayoutPanel
		{
			Dock = DockStyle.Bottom,
			Height = 44,
			FlowDirection = FlowDirection.LeftToRight,
			Padding = new Padding(10)
		};
		Button button2 = new Button
		{
			Text = "单词本",
			Width = 88
		};
		button2.Click += delegate
		{
			app.ShowWordbook();
		};
		Button button3 = new Button
		{
			Text = "历史记录",
			Width = 88
		};
		button3.Click += delegate
		{
			app.ShowHistory();
		};
		Button button4 = new Button
		{
			Text = "卸载…",
			Width = 72
		};
		button4.Click += delegate
		{
			Installer.Uninstall();
		};
		Button button5 = new Button
		{
			Text = "关闭",
			Width = 72
		};
		button5.Click += delegate
		{
			settingsForm.Hide();
		};
		flowLayoutPanel3.Controls.Add(button2);
		flowLayoutPanel3.Controls.Add(button3);
		flowLayoutPanel3.Controls.Add(button4);
		flowLayoutPanel3.Controls.Add(button5);
		base.Controls.Add(root);
		base.Controls.Add(flowLayoutPanel3);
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
	}

	public void RefreshTrigger()
	{
		triggerValue.Text = TriggerText();
	}

	private static int SourceIndex(string code)
	{
		int num = Array.IndexOf(Translator.Providers, code);
		return (num >= 0) ? (num + 1) : 0;
	}

	private static string SourceCode(int index)
	{
		if (index > 0 && index - 1 < Translator.Providers.Length)
		{
			return Translator.Providers[index - 1];
		}
		return "auto";
	}

	private static string ProviderDisplay(string provider)
	{
		int num = Array.IndexOf(Translator.Providers, provider);
		return (num >= 0) ? Translator.ProviderNames[num] : provider;
	}

	private static string TriggerText()
	{
		string trigger = string.IsNullOrWhiteSpace(Store.Config.Trigger) ? "xbutton2" : Store.Config.Trigger;
		if (trigger.StartsWith("hotkey:"))
		{
			return "键盘 " + trigger.Substring(7).ToUpperInvariant();
		}
		return trigger switch
		{
			"xbutton2" => "鼠标前侧键", 
			"xbutton1" => "鼠标后侧键", 
			"middle" => "鼠标中键", 
			"right" => "鼠标右键", 
			_ => trigger, 
		};
	}

	public static bool IsAutostartEnabled()
	{
		using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey(RunKey);
		return registryKey?.GetValue("WordEasy") != null;
	}

	public static void SetAutostart(bool enabled)
	{
		using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey(RunKey);
		if (enabled)
		{
			registryKey.SetValue("WordEasy", "\"" + Application.ExecutablePath + "\" --autostart");
		}
		else
		{
			registryKey.DeleteValue("WordEasy", throwOnMissingValue: false);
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
