using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WordEasy;

public sealed class PopupForm : Form
{
	private enum TailEdge
	{
		None,
		Top,
		Bottom
	}

	private const int WS_EX_NOACTIVATE = 134217728;

	private const int WS_EX_TOOLWINDOW = 128;

	private const int WM_NCHITTEST = 132;

	private const int WM_NCLBUTTONDOWN = 161;

	private const int HTCAPTION = 2;

	private readonly Translator translator = new Translator();

	private readonly Label header;

	private readonly RichTextBox content;

	private readonly FlowLayoutPanel footer;

	private readonly Button closeButton;

	private readonly Button collapseButton;

	private readonly Button languageButton;

	private readonly Button speakButton;

	private readonly Button copyButton;

	private readonly Button favoriteButton;

	private readonly Button wordbookButton;

	private readonly Button settingsButton;

	private TranslationResult current;

	private string lastText;

	private string lastContext;

	private string sourceOverride = "auto";

	private bool collapsed;

	private bool userMoved;

	private bool userResized;

	private bool adjustingLayout;

	private int tailAnchorX = -1;

	private TailEdge tail;

	private Size expandedSize = new Size(430, 220);

	private int translationVersion;

	private Point? lastAnchor;

	public bool HasResult => current != null;

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams createParams = base.CreateParams;
			createParams.ExStyle |= 134217856;
			return createParams;
		}
	}

	protected override bool ShowWithoutActivation => true;

	public event Action OpenSettingsRequested;

	public event Action OpenWordbookRequested;

	public PopupForm()
	{
		base.FormBorderStyle = FormBorderStyle.None;
		base.ShowInTaskbar = false;
		base.TopMost = true;
		base.StartPosition = FormStartPosition.Manual;
		BackColor = Color.FromArgb(252, 252, 252);
		DoubleBuffered = true;
		Text = "沃得易";
		base.Padding = new Padding(0);
		header = new Label
		{
			AutoSize = false,
			Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold),
			ForeColor = Color.FromArgb(90, 90, 90),
			BackColor = Color.Transparent,
			Text = "",
			TextAlign = ContentAlignment.MiddleLeft
		};
		content = new RichTextBox
		{
			BorderStyle = BorderStyle.None,
			ReadOnly = true,
			ScrollBars = RichTextBoxScrollBars.Vertical,
			DetectUrls = false,
			BackColor = Color.FromArgb(252, 252, 252),
			ForeColor = Color.FromArgb(30, 30, 30),
			Font = new Font("Microsoft YaHei UI", 10.5f),
			WordWrap = true,
			TabStop = false
		};
		footer = new FlowLayoutPanel
		{
			FlowDirection = FlowDirection.LeftToRight,
			WrapContents = false,
			BackColor = Color.Transparent,
			AutoSize = false
		};
		languageButton = CreateIconButton("\ud83c\udf10", "翻译语言");
		languageButton.Click += delegate
		{
			ShowLanguageMenu();
		};
		speakButton = CreateIconButton("\ud83d\udd0a", "朗读");
		speakButton.Click += delegate
		{
			Speak();
		};
		copyButton = CreateIconButton("\ud83d\udccb", "复制译文");
		copyButton.Click += delegate
		{
			Copy();
		};
		favoriteButton = CreateIconButton("☆", "收藏");
		favoriteButton.Click += delegate
		{
			ToggleFavorite();
		};
		wordbookButton = CreateIconButton("\ud83d\udcd6", "单词本");
		wordbookButton.Click += delegate
		{
			this.OpenWordbookRequested?.Invoke();
		};
		settingsButton = CreateIconButton("⚙", "设置");
		settingsButton.Click += delegate
		{
			this.OpenSettingsRequested?.Invoke();
		};
		collapseButton = CreateIconButton("－", "折叠");
		collapseButton.Click += delegate
		{
			Collapse();
		};
		closeButton = CreateIconButton("✕", "关闭");
		closeButton.Click += delegate
		{
			HidePopup();
		};
		footer.Controls.AddRange(new Control[6] { languageButton, speakButton, copyButton, favoriteButton, wordbookButton, settingsButton });
		base.Controls.Add(header);
		base.Controls.Add(content);
		base.Controls.Add(footer);
		base.Controls.Add(collapseButton);
		base.Controls.Add(closeButton);
		base.MouseDown += delegate(object? _, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Left)
			{
				StartDrag();
			}
		};
		header.MouseDown += delegate(object? _, MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Left)
			{
				if (collapsed)
				{
					Expand();
				}
				else
				{
					StartDrag();
				}
			}
		};
		base.LocationChanged += delegate
		{
		};
		// FIX: the old Resize handler marked every programmatic size change (including
		// the one Show() performs while creating the window) as a "user resize" and
		// overwrote expandedSize with the clamped default width (320px), so translated
		// cards were 110px narrower than designed. User resizes are now detected only in
		// OnResizeEnd (WM_EXITSIZEMOVE).
		// FIX: MinimumSize must be applied only after all layout fields exist, because
		// Form.set_MinimumSize shrinks/expands the form and synchronously raises
		// OnResize -> OnLayout, which dereferences header/content/footer/buttons.
		MinimumSize = new Size(320, 120);
	}

	private static Button CreateIconButton(string glyph, string tooltip)
	{
		Button button = new Button
		{
			Text = glyph,
			Width = 30,
			Height = 28,
			FlatStyle = FlatStyle.Flat,
			BackColor = Color.Transparent,
			ForeColor = Color.FromArgb(80, 80, 80),
			Font = new Font("Segoe UI", 11f),
			TabStop = false
		};
		button.FlatAppearance.BorderSize = 0;
		button.FlatAppearance.MouseOverBackColor = Color.FromArgb(232, 232, 232);
		new ToolTip().SetToolTip(button, tooltip);
		return button;
	}

	public void ShowLoading(string text, string context, Point? anchor, string source = "auto")
	{
		lastText = text;
		lastContext = context;
		sourceOverride = source;
		if (anchor.HasValue)
		{
			lastAnchor = anchor;
		}
		current = null;
		header.Text = L10n.T("translating");
		content.Clear();
		AppendText(text, new Font("Microsoft YaHei UI", 9.5f), Color.FromArgb(110, 110, 110));
		AppendText(Environment.NewLine + L10n.T("translating"), new Font("Microsoft YaHei UI", 12f, FontStyle.Bold), Color.FromArgb(120, 120, 120));
		expandedSize = new Size(expandedSize.Width, Math.Clamp(EstimateHeight(), 160, 620));
		ApplyMode();
		if (!userMoved && !userResized)
		{
			Position(anchor);
		}
		Show();
		Render();
	}

	/// <summary>Called when a new selection is captured; the popup should follow it again.</summary>
	public void ResetUserPlacement()
	{
		userMoved = false;
		userResized = false;
	}

	public async Task TranslateAsync(string text, string context, Point? anchor, string source = "auto")
	{
		ShowLoading(text, context, anchor, source);
		int version = ++translationVersion;
		try
		{
			Config config = Store.Config;
			TranslationResult translationResult = await translator.TranslateAsync(text, config.TargetLang, config.TranslationSource, source);
			if (version != translationVersion)
			{
				return;
			}
			translationResult.Context = ValidContext(context, translationResult);
			TranslationResult translationResult2 = await ResolveAsync(translationResult);
			if (version != translationVersion)
			{
				return;
			}
			current = translationResult2;
			Store.AddHistory(translationResult2.Text, translationResult2.Translation, translationResult2.Detected, translationResult2.Context);
			Render();
		}
		catch (Exception ex)
		{
			if (version != translationVersion)
			{
				return;
			}
			header.Text = L10n.T("error");
			content.Clear();
			AppendText(text, new Font("Microsoft YaHei UI", 9.5f), Color.FromArgb(110, 110, 110));
			AppendText(Environment.NewLine + FriendlyError(ex), new Font("Microsoft YaHei UI", 10f), Color.FromArgb(200, 60, 60));
			ApplyMode();
			expandedSize = new Size(expandedSize.Width, Math.Max(140, EstimateHeight()));
			Position(anchor);
			Render();
		}
	}

	/// <summary>
	/// Converts provider/network exceptions into a short message the end user can act on.
	/// The raw exception text (English, sometimes a stack-trace-ish HttpRequestException
	/// message) used to be shown verbatim inside the otherwise Chinese UI.
	/// </summary>
	internal static string FriendlyError(Exception ex)
	{
		if (ex == null)
		{
			return L10n.T("err_generic");
		}
		if (ex is System.Net.Http.HttpRequestException httpEx)
		{
			if ((int?)httpEx.StatusCode == 429)
			{
				return L10n.T("err_rate");
			}
			return L10n.T("err_network");
		}
		if (ex is OperationCanceledException || ex is TimeoutException)
		{
			return L10n.T("err_timeout");
		}
		string message = ex.Message ?? "";
		if (message.Contains("rate limited") || message.Contains("429") || message.Contains("quota exhausted"))
		{
			return L10n.T("err_rate");
		}
		if (message.Contains("timed out") || message.Contains("timeout", StringComparison.OrdinalIgnoreCase) || message.Contains("TaskCanceled"))
		{
			return L10n.T("err_timeout");
		}
		if (message.Contains("all providers failed") || message.Contains("empty translation") || message.Contains("invalid mymemory") || message.Contains("bad response"))
		{
			return L10n.T("err_service");
		}
		return L10n.T("err_generic") + message;
	}

	public void ShowError(string message)
	{
		current = null;
		translationVersion++;
		header.Text = L10n.T("error");
		content.Clear();
		AppendText(message, new Font("Microsoft YaHei UI", 10f), Color.FromArgb(200, 60, 60));
		expandedSize = new Size(expandedSize.Width, 160);
		ApplyMode();
		Show();
		Render();
	}

	private static string ValidContext(string context, TranslationResult result)
	{
		if (!Store.Config.ShowContext || string.IsNullOrWhiteSpace(context))
		{
			return null;
		}
		if (context == result.Text || context.Length > 240)
		{
			return null;
		}
		if (Languages.Normalize(result.Detected) == Languages.Normalize(Store.Config.TargetLang))
		{
			return null;
		}
		return context;
	}

	private async Task<TranslationResult> ResolveAsync(TranslationResult result)
	{
		Config config = Store.Config;
		// FIX: the old code returned immediately when there was no context sentence, so
		// single words never got phonetics/dictionary definitions unless UI Automation
		// provided a paragraph. Dictionary and IPA lookups now run even without context;
		// only context-dependent work (context translation, phrase gloss) is skipped.
		bool flag = result.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length == 1;
		bool hasContext = !string.IsNullOrEmpty(result.Context);
		// FIX: when the surrounding sentence is already in the target language (e.g. an
		// English word inside a Chinese sentence with target zh-CN), translating the
		// sentence again produced a duplicate "语境" block (original + identical
		// translation). Only translate the context when it is in another language.
		bool translateContext = hasContext && NeedsContextTranslation(result.Context, config.TargetLang);
		Task<string> contextTask = (translateContext ? SafeTranslate(result.Context, config.TargetLang) : Task.FromResult<string>(null));
		Task<List<DictGroup>> groupsTask = (flag ? translator.GroupsAsync(result.Text, config.TargetLang) : Task.FromResult(new List<DictGroup>()));
		Task<List<Sense>> sensesTask = ((flag && Languages.Normalize(result.Detected) == "en") ? translator.SensesAsync(result.Text, result.Context) : Task.FromResult(new List<Sense>()));
		Task<string> glossTask = ((flag && hasContext) ? BuildGlossAsync(result.Text, result.Context) : Task.FromResult<string>(null));
		Task<string> ipaTask = (Store.Config.ShowIPA ? translator.IpaAsync(result.Text, Languages.Normalize(result.Detected)) : Task.FromResult<string>(null));
		await Task.WhenAny(Task.WhenAll(contextTask, groupsTask, sensesTask, glossTask, ipaTask), Task.Delay(2000));
		string contextTranslation = (translateContext && contextTask.IsCompletedSuccessfully ? contextTask.Result : null);
		if (SameText(contextTranslation, result.Context))
		{
			contextTranslation = null;
		}
		result.ContextTranslation = contextTranslation;
		result.Groups = (groupsTask.IsCompletedSuccessfully ? groupsTask.Result : new List<DictGroup>());
		result.Senses = (sensesTask.IsCompletedSuccessfully ? sensesTask.Result : new List<Sense>());
		string text = (glossTask.IsCompletedSuccessfully ? glossTask.Result : null);
		if (string.IsNullOrEmpty(result.Ipa) && ipaTask.IsCompletedSuccessfully)
		{
			result.Ipa = ipaTask.Result;
		}
		if (!string.IsNullOrWhiteSpace(text))
		{
			result.Translation = text;
		}
		else if (!string.IsNullOrWhiteSpace(result.ContextTranslation))
		{
			string text2 = (from t in result.Groups.SelectMany((DictGroup g) => g.Terms)
				orderby t.Length descending
				select t).FirstOrDefault((string t) => !string.IsNullOrEmpty(t) && t != result.Translation && result.ContextTranslation.Contains(t));
			if (text2 != null)
			{
				result.Translation = text2;
			}
		}
		return result;
	}

	private Task<string> SafeTranslate(string text, string target)
	{
		return translator.TranslateAsync(text, target).ContinueWith((Task<TranslationResult> t) => (!t.IsCompletedSuccessfully) ? "" : t.Result.Translation);
	}

	private Task<string> BuildGlossAsync(string word, string sentence)
	{
		string text = PhraseWindow(word, sentence);
		if (text != null)
		{
			return translator.PhraseAsync(text, Store.Config.TargetLang);
		}
		return Task.FromResult<string>(null);
	}

	private static string PhraseWindow(string word, string sentence)
	{
		string[] array = sentence.Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		if (array.Length <= 1)
		{
			return null;
		}
		int num = Array.FindIndex(array, (string t) => string.Equals(t.Trim('.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '，', '。', '！', '？'), word, StringComparison.OrdinalIgnoreCase));
		if (num < 0)
		{
			return null;
		}
		int num2 = Math.Min(array.Length, num + 4);
		string text = string.Join(" ", array.Skip(num).Take(num2 - num));
		// FIX: for an English word inside a Chinese sentence, the "phrase window" was a
		// mix of Chinese and English; translating it produced nonsense that replaced the
		// real word translation. Only build a phrase window for Latin-script sentences.
		if (!string.Equals(text, word, StringComparison.OrdinalIgnoreCase) && IsLatinPhrase(text))
		{
			return text;
		}
		return null;
	}

	private static bool IsLatinPhrase(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		foreach (char c in text)
		{
			if (IsCjk(c))
			{
				num2++;
			}
			else if (IsLatinLetter(c))
			{
				num++;
			}
			else
			{
				num3++;
			}
		}
		int num4 = num + num2 + num3;
		return num2 == 0 && num4 > 0 && (double)num / (double)num4 >= 0.5;
	}

	private static bool NeedsContextTranslation(string context, string target)
	{
		if (string.IsNullOrWhiteSpace(context) || string.IsNullOrWhiteSpace(target))
		{
			return false;
		}
		string text = target.ToLowerInvariant();
		double num = CjkRatio(context);
		double num2 = LatinLetterRatio(context);
		if (text.StartsWith("zh"))
		{
			return num < 0.15;
		}
		if (text.StartsWith("ja") || text.StartsWith("ko"))
		{
			return num < 0.1;
		}
		if (text.StartsWith("en"))
		{
			return num2 < 0.75;
		}
		return true;
	}

	private static double CjkRatio(string text)
	{
		int num = 0;
		int num2 = 0;
		foreach (char c in text)
		{
			if (!char.IsWhiteSpace(c))
			{
				num2++;
				if (IsCjk(c))
				{
					num++;
				}
			}
		}
		return (num2 == 0) ? 0.0 : ((double)num / (double)num2);
	}

	private static double LatinLetterRatio(string text)
	{
		int num = 0;
		int num2 = 0;
		foreach (char c in text)
		{
			if (!char.IsWhiteSpace(c))
			{
				num2++;
				if (IsLatinLetter(c))
				{
					num++;
				}
			}
		}
		return (num2 == 0) ? 0.0 : ((double)num / (double)num2);
	}

	private static bool IsCjk(char c)
	{
		if (c < 0x4E00 || c > 0x9FFF)
		{
			if (c >= 0x3400 && c <= 0x4DBF)
			{
				return true;
			}
			return false;
		}
		return true;
	}

	private static bool IsLatinLetter(char c)
	{
		if ((c < 'A' || c > 'Z') && (c < 'a' || c > 'z'))
		{
			return c >= '\u00c0' && c <= '\u024f';
		}
		return true;
	}

	private static bool SameText(string a, string b)
	{
		return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
	}

	private void Render()
	{
		if (current == null)
		{
			return;
		}
		Config config = Store.Config;
		content.Clear();
		AppendText(current.Text, new Font("Microsoft YaHei UI", 9.5f), Color.FromArgb(110, 110, 110));
		if (config.ShowIPA && !string.IsNullOrEmpty(current.Ipa))
		{
			AppendText(Environment.NewLine + current.Ipa, new Font("Segoe UI", 9f, FontStyle.Italic), Color.FromArgb(140, 140, 140));
		}
		AppendDivider();
		AppendText(current.Translation, new Font("Microsoft YaHei UI", 17f, FontStyle.Bold), Color.FromArgb(20, 20, 20));
		if (config.ShowContext && !string.IsNullOrEmpty(current.Context))
		{
			AppendDivider();
			AppendText("语境", new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold), Color.FromArgb(150, 150, 150));
			AppendText(Environment.NewLine + current.Context, new Font("Microsoft YaHei UI", 9.5f), Color.FromArgb(90, 90, 90));
			if (!string.IsNullOrEmpty(current.ContextTranslation))
			{
				AppendText(Environment.NewLine + current.ContextTranslation, new Font("Microsoft YaHei UI", 9.5f), Color.FromArgb(140, 140, 140));
			}
		}
		if ((config.ShowPOS || config.ShowExamples) && (current.Groups.Count > 0 || current.Senses.Count > 0))
		{
			AppendDivider();
			AppendText("词典释义", new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold), Color.FromArgb(150, 150, 150));
			foreach (Sense sense in current.Senses)
			{
				string text = (config.ShowPOS ? (LocalizedPos(sense.Pos) + " ") : "");
				AppendText(Environment.NewLine + text + sense.Definition, new Font("Microsoft YaHei UI", 9.5f), Color.FromArgb(90, 90, 90));
				if (config.ShowExamples && !string.IsNullOrEmpty(sense.Example))
				{
					AppendText(Environment.NewLine + "  例: " + sense.Example, new Font("Microsoft YaHei UI", 9f), Color.FromArgb(150, 150, 150));
				}
			}
			foreach (DictGroup group in current.Groups)
			{
				string text2 = (config.ShowPOS ? (LocalizedPos(group.Pos) + " ") : "");
				AppendText(Environment.NewLine + text2 + string.Join("、", group.Terms), new Font("Microsoft YaHei UI", 9.5f), Color.FromArgb(90, 90, 90));
			}
		}
		header.Text = L10n.T("detected") + " " + (string.IsNullOrWhiteSpace(current.Detected) || current.Detected == "auto" ? L10n.T("auto") : Languages.Name(Languages.Normalize(current.Detected)));
		favoriteButton.Text = (Store.IsFavorite(current.Text) ? "★" : "☆");
		expandedSize = new Size(expandedSize.Width, Math.Max(140, Math.Min(620, EstimateHeight())));
		ApplyMode();
		if (!userMoved && !userResized)
		{
			// FIX: after the translation finished, Render() used to re-position the popup
			// at the mouse cursor instead of the selection anchor.
			Position(lastAnchor);
		}
		content.SelectionStart = 0;
	}

	private static string LocalizedPos(string pos)
	{
		if (string.IsNullOrEmpty(pos))
		{
			return "";
		}
		return pos.ToLowerInvariant() switch
		{
			"noun" => L10n.IsChinese ? "名词" : "noun", 
			"verb" => L10n.IsChinese ? "动词" : "verb", 
			"adjective" => L10n.IsChinese ? "形容词" : "adj.", 
			"adverb" => L10n.IsChinese ? "副词" : "adv.", 
			"pronoun" => L10n.IsChinese ? "代词" : "pron.", 
			_ => pos, 
		};
	}

	private void AppendText(string text, Font font, Color color)
	{
		if (text == null)
		{
			text = "";
		}
		content.SelectionStart = content.TextLength;
		content.SelectionLength = 0;
		content.SelectionFont = font;
		content.SelectionColor = color;
		content.AppendText(text);
	}

	private void AppendDivider()
	{
		content.SelectionStart = content.TextLength;
		content.SelectionLength = 0;
		content.SelectionFont = new Font("Microsoft YaHei UI", 7f);
		content.SelectionColor = Color.FromArgb(210, 210, 210);
		content.AppendText(Environment.NewLine + new string('─', 46) + Environment.NewLine);
	}

	private int EstimateHeight()
	{
		int width = Math.Max(200, expandedSize.Width - 40);
		int num = 82;
		foreach (int item in MeasureBlocks(width))
		{
			num += item;
		}
		return num + 12;
	}

	private IEnumerable<int> MeasureBlocks(int width)
	{
		string[] array = content.Text.Split('\n');
		Font font = content.Font;
		string[] array2 = array;
		foreach (string text in array2)
		{
			yield return Math.Max(TextRenderer.MeasureText((text.Length == 0) ? " " : text, font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak).Height, 6);
		}
	}

	private void ApplyMode()
	{
		Config config = Store.Config;
		string text = (string.IsNullOrEmpty(config.DisplayMode) ? "card" : config.DisplayMode);
		base.Opacity = ((text == "bubble") ? Math.Clamp(config.BubbleOpacity, 0.3, 1.0) : 0.98);
		tail = ((text == "bubble") ? ((tail == TailEdge.None) ? TailEdge.Bottom : tail) : TailEdge.None);
		adjustingLayout = true;
		SetBounds(base.Left, base.Top, expandedSize.Width, expandedSize.Height + ((tail != TailEdge.None) ? 13 : 0));
		adjustingLayout = false;
		UpdateRegion();
	}

	private void UpdateRegion()
	{
		int num = ((tail != TailEdge.None) ? 13 : 0);
		GraphicsPath graphicsPath = new GraphicsPath();
		Rectangle rectangle = new Rectangle(0, (tail != TailEdge.Bottom) ? num : 0, base.Width, base.Height - num);
		int num2 = 14;
		graphicsPath.AddArc(rectangle.Left, rectangle.Top, num2, num2, 180f, 90f);
		graphicsPath.AddArc(rectangle.Right - num2, rectangle.Top, num2, num2, 270f, 90f);
		graphicsPath.AddArc(rectangle.Right - num2, rectangle.Bottom - num2, num2, num2, 0f, 90f);
		graphicsPath.AddArc(rectangle.Left, rectangle.Bottom - num2, num2, num2, 90f, 90f);
		graphicsPath.CloseFigure();
		if (tail != TailEdge.None)
		{
			int num3 = Math.Clamp((tailAnchorX > 0) ? tailAnchorX : (base.Width / 2), 30, Math.Max(30, base.Width - 30));
			GraphicsPath graphicsPath2 = new GraphicsPath();
			if (tail == TailEdge.Bottom)
			{
				graphicsPath2.AddPolygon(new Point[3]
				{
					new Point(num3 - 11, rectangle.Bottom - 1),
					new Point(num3 + 11, rectangle.Bottom - 1),
					new Point(num3, base.Height - 1)
				});
			}
			else
			{
				graphicsPath2.AddPolygon(new Point[3]
				{
					new Point(num3 - 11, rectangle.Top + 1),
					new Point(num3 + 11, rectangle.Top + 1),
					new Point(num3, 1)
				});
			}
			graphicsPath.AddPath(graphicsPath2, connect: false);
		}
		base.Region = new Region(graphicsPath);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		Graphics graphics = e.Graphics;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		using SolidBrush brush = new SolidBrush(BackColor);
		graphics.FillRectangle(brush, base.ClientRectangle);
	}

	protected override void OnLayout(LayoutEventArgs e)
	{
		base.OnLayout(e);
		// FIX: WinForms can raise OnLayout from inside the constructor (minimum size,
		// padding, control adds) before every field below is assigned. Never dereference
		// them unguarded.
		if (header == null || content == null || footer == null || collapseButton == null || closeButton == null)
		{
			return;
		}
		int num = ((tail != TailEdge.None) ? 13 : 0);
		int num2 = ((tail == TailEdge.Top) ? num : 0);
		int num3 = base.Height - num;
		int width = base.Width;
		header.SetBounds(16, num2 + 12, width - 100, 22);
		collapseButton.SetBounds(width - 58, num2 + 11, 22, 22);
		closeButton.SetBounds(width - 32, num2 + 11, 22, 22);
		footer.SetBounds(12, num2 + num3 - 38, width - 24, 30);
		content.SetBounds(16, num2 + 40, width - 32, Math.Max(20, num3 - 40 - 44));
	}

	private void Position(Point? anchor)
	{
		Rectangle workingArea = Screen.FromPoint(anchor ?? System.Windows.Forms.Cursor.Position).WorkingArea;
		Point point = anchor ?? System.Windows.Forms.Cursor.Position;
		string displayMode = Store.Config.DisplayMode;
		if (displayMode == "fixed")
		{
			string fixedCorner = Store.Config.FixedCorner;
			bool flag = ((fixedCorner == "topLeft" || fixedCorner == "bottomLeft") ? true : false);
			int x = (flag ? (workingArea.Left + 24) : (workingArea.Right - base.Width - 24));
			flag = ((fixedCorner == "topLeft" || fixedCorner == "topRight") ? true : false);
			int y = (flag ? (workingArea.Top + 24) : (workingArea.Bottom - base.Height - 24));
			base.Location = new Point(x, y);
		}
		else if (displayMode == "bubble")
		{
			bool flag2 = point.Y - base.Height - 24 > workingArea.Top;
			int y2 = (flag2 ? (point.Y - base.Height - 12) : (point.Y + 24));
			y2 = Math.Clamp(y2, workingArea.Top + 8, Math.Max(workingArea.Top + 8, workingArea.Bottom - base.Height - 8));
			int lo = workingArea.Left + 8;
			int hi = workingArea.Right - base.Width - 8;
			int num = ((hi >= lo) ? Math.Clamp(point.X - base.Width / 2, lo, hi) : lo);
			base.Location = new Point(num, y2);
			tail = ((!flag2) ? TailEdge.Top : TailEdge.Bottom);
			tailAnchorX = Math.Clamp(point.X - num, 30, Math.Max(30, base.Width - 30));
			// The tail edge may have changed after ApplyMode() already built the region.
			UpdateRegion();
		}
		else
		{
			int val = Math.Min(point.X + 12, workingArea.Right - base.Width - 8);
			int num2 = point.Y - base.Height - 12;
			if (num2 < workingArea.Top + 8)
			{
				num2 = point.Y + 24;
			}
			// FIX: keep the card fully inside the monitor work area even when the
			// selection is near the bottom edge of the screen.
			num2 = Math.Clamp(num2, workingArea.Top + 8, Math.Max(workingArea.Top + 8, workingArea.Bottom - base.Height - 8));
			base.Location = new Point(Math.Max(workingArea.Left + 8, val), num2);
		}
	}

	private void StartDrag()
	{
		userMoved = true;
		ReleaseCapture();
		SendMessage(base.Handle, 161, 2, 0);
	}

	[DllImport("user32.dll")]
	private static extern bool ReleaseCapture();

	[DllImport("user32.dll")]
	private static extern nint SendMessage(nint hWnd, int msg, int wParam, int lParam);

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 132)
		{
			base.WndProc(ref m);
			Point p = new Point(((IntPtr)m.LParam).ToInt32() & 0xFFFF, (((IntPtr)m.LParam).ToInt32() >> 16) & 0xFFFF);
			p = PointToClient(p);
			int num = 8;
			bool flag = p.X <= num;
			bool flag2 = p.X >= base.ClientSize.Width - num;
			bool flag3 = p.Y <= num;
			bool flag4 = p.Y >= base.ClientSize.Height - num;
			if (flag && flag3)
			{
				m.Result = 13;
			}
			else if (flag2 && flag3)
			{
				m.Result = 14;
			}
			else if (flag && flag4)
			{
				m.Result = 16;
			}
			else if (flag2 && flag4)
			{
				m.Result = 17;
			}
			else if (flag)
			{
				m.Result = 10;
			}
			else if (flag2)
			{
				m.Result = 11;
			}
			else if (flag3)
			{
				m.Result = 12;
			}
			else if (flag4)
			{
				m.Result = 15;
			}
		}
		else
		{
			base.WndProc(ref m);
		}
	}

	protected override void OnResizeEnd(EventArgs e)
	{
		base.OnResizeEnd(e);
		if (!collapsed && base.WindowState == FormWindowState.Normal)
		{
			userResized = true;
			userMoved = true;
			int num = ((tail != TailEdge.None) ? 13 : 0);
			// FIX: strip the bubble tail from the stored expanded size, otherwise every
			// render added another 13px and the window slowly grew on each translation.
			expandedSize = new Size(base.Width, Math.Max(120, base.Height - num));
			UpdateRegion();
		}
	}

	private void Collapse()
	{
		if (!collapsed)
		{
			collapsed = true;
			int num = ((tail != TailEdge.None) ? 13 : 0);
			expandedSize = new Size(base.Width, Math.Max(120, base.Height - num));
			content.Visible = false;
			footer.Visible = false;
			collapseButton.Visible = false;
			// FIX: the documented collapsed bar is 168x44, but MinimumSize=320x120 clamped
			// every size change, so "collapse" left a mostly-empty 320x120 window. Relax the
			// minimum while collapsed and restore it on expand.
			MinimumSize = new Size(120, 40);
			base.Size = new Size(168, 44);
			tail = TailEdge.None;
			header.Text = "沃得易  ▸";
			UpdateRegion();
		}
	}

	private void Expand()
	{
		if (collapsed)
		{
			collapsed = false;
			content.Visible = true;
			footer.Visible = true;
			collapseButton.Visible = true;
			MinimumSize = new Size(320, 120);
			base.Size = expandedSize;
			tail = ((Store.Config.DisplayMode == "bubble") ? TailEdge.Bottom : TailEdge.None);
			if (current != null)
			{
				Render();
			}
		}
	}

	private void HidePopup()
	{
		translationVersion++;
		Hide();
		current = null;
		userMoved = false;
		userResized = false;
		collapsed = false;
		MinimumSize = new Size(320, 120);
		content.Visible = true;
		footer.Visible = true;
		collapseButton.Visible = true;
	}

	private void Copy()
	{
		if (current != null)
		{
			string text = current.Translation ?? "";
			if (text.Length == 0)
			{
				return;
			}
			try
			{
				Clipboard.SetText(text);
			}
			catch (Exception ex)
			{
				// Another process can hold the clipboard open; never crash the popup for this.
				Store.Log("copy failed: " + ex.Message);
			}
		}
	}

	private void ToggleFavorite()
	{
		if (current != null)
		{
			Sense sense = current.Senses.FirstOrDefault();
			Store.ToggleFavorite(current.Text, current.Translation, current.Detected, current.Ipa ?? "", sense?.Pos ?? current.Groups.FirstOrDefault()?.Pos ?? "", sense?.Example ?? "", current.Context ?? "");
			favoriteButton.Text = (Store.IsFavorite(current.Text) ? "★" : "☆");
		}
	}

	private void Speak()
	{
		if (current != null)
		{
			string text = current.Text;
			string lang = current.Detected;
			Task.Run(delegate
			{
				Native.Speak(text, lang);
			});
		}
	}

	private void ShowLanguageMenu()
	{
		ContextMenuStrip contextMenuStrip = new ContextMenuStrip();
		ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem(L10n.T("auto"));
		toolStripMenuItem.Click += delegate
		{
			Retranslate("auto");
		};
		contextMenuStrip.Items.Add(toolStripMenuItem);
		contextMenuStrip.Items.Add(new ToolStripSeparator());
		foreach (TargetLanguage language in Languages.All)
		{
			ToolStripMenuItem toolStripMenuItem2 = new ToolStripMenuItem(language.ToString());
			toolStripMenuItem2.Click += delegate
			{
				Retranslate(language.Code);
			};
			contextMenuStrip.Items.Add(toolStripMenuItem2);
		}
		contextMenuStrip.Show(languageButton, new Point(0, languageButton.Height));
	}

	private async void Retranslate(string source)
	{
		if (!string.IsNullOrEmpty(lastText))
		{
			// Keep the current position: a language switch must not re-anchor the popup
			// at the mouse cursor.
			userMoved = true;
			await TranslateAsync(lastText, lastContext, lastAnchor, (source == "auto") ? "auto" : source);
		}
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (e.CloseReason == CloseReason.UserClosing)
		{
			e.Cancel = true;
			HidePopup();
		}
		else
		{
			base.OnFormClosing(e);
		}
	}
}
