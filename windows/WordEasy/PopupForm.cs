using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WordEasy
{
    public sealed class PopupForm : Form
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 2;

        private readonly Translator translator = new();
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
        private TailEdge tail = TailEdge.None;
        private Size expandedSize = new(430, 220);

        public event Action OpenSettingsRequested;
        public event Action OpenWordbookRequested;

        private enum TailEdge { None, Top, Bottom }

        public bool HasResult => current != null;

        public PopupForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(252, 252, 252);
            DoubleBuffered = true;
            MinimumSize = new Size(320, 120);
            Text = "沃得易";
            Padding = new Padding(0);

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

            languageButton = CreateIconButton("🌐", "翻译语言");
            languageButton.Click += (_, _) => ShowLanguageMenu();
            speakButton = CreateIconButton("🔊", "朗读");
            speakButton.Click += (_, _) => Speak();
            copyButton = CreateIconButton("📋", "复制译文");
            copyButton.Click += (_, _) => Copy();
            favoriteButton = CreateIconButton("☆", "收藏");
            favoriteButton.Click += (_, _) => ToggleFavorite();
            wordbookButton = CreateIconButton("📖", "单词本");
            wordbookButton.Click += (_, _) => OpenWordbookRequested?.Invoke();
            settingsButton = CreateIconButton("⚙", "设置");
            settingsButton.Click += (_, _) => OpenSettingsRequested?.Invoke();
            collapseButton = CreateIconButton("－", "折叠");
            collapseButton.Click += (_, _) => Collapse();
            closeButton = CreateIconButton("✕", "关闭");
            closeButton.Click += (_, _) => HidePopup();

            footer.Controls.AddRange(new Control[]
            {
                languageButton, speakButton, copyButton, favoriteButton, wordbookButton, settingsButton
            });

            Controls.Add(header);
            Controls.Add(content);
            Controls.Add(footer);
            Controls.Add(collapseButton);
            Controls.Add(closeButton);

            MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) StartDrag(); };
            header.MouseDown += (_, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (collapsed) Expand();
                else StartDrag();
            };
            LocationChanged += (_, _) => { };
            Resize += (_, _) =>
            {
                if (collapsed || adjustingLayout) return;
                userResized = true;
                int tailSize = tail == TailEdge.None ? 0 : 13;
                expandedSize = new Size(Width, Math.Max(120, Height - tailSize));
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation => true;

        private static Button CreateIconButton(string glyph, string tooltip)
        {
            var button = new Button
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
            var tip = new ToolTip();
            tip.SetToolTip(button, tooltip);
            return button;
        }

        // MARK: - public API

        public void ShowLoading(string text, string context, Point? anchor, string source = "auto")
        {
            lastText = text;
            lastContext = context;
            sourceOverride = source;
            current = null;
            header.Text = L10n.T("translating");
            content.Clear();
            AppendText(text, new Font("Microsoft YaHei UI", 9.5f), Color.FromArgb(110, 110, 110));
            AppendText(Environment.NewLine + L10n.T("translating"), new Font("Microsoft YaHei UI", 12f, FontStyle.Bold), Color.FromArgb(120, 120, 120));
            expandedSize = new Size(expandedSize.Width, Math.Max(160, EstimateHeight()));
            ApplyMode();
            if (!userMoved) Position(anchor);
            Show();
            Render();
        }

        public async Task TranslateAsync(string text, string context, Point? anchor, string source = "auto")
        {
            ShowLoading(text, context, anchor, source);
            try
            {
                var config = Store.Config;
                var result = await translator.TranslateAsync(text, config.TargetLang, config.SourceLang, source);
                result.Context = ValidContext(context, result);
                var final = await ResolveAsync(result);
                current = final;
                Store.AddHistory(final.Text, final.Translation, final.Detected, final.Context);
                Render();
            }
            catch (Exception ex)
            {
                header.Text = L10n.T("error");
                content.Clear();
                AppendText(text, new Font("Microsoft YaHei UI", 9.5f), Color.FromArgb(110, 110, 110));
                AppendText(Environment.NewLine + ex.Message, new Font("Microsoft YaHei UI", 10f), Color.FromArgb(200, 60, 60));
                ApplyMode();
                expandedSize = new Size(expandedSize.Width, Math.Max(140, EstimateHeight()));
                Position(anchor);
                Render();
            }
        }

        public void ShowError(string message)
        {
            current = null;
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
            if (!Store.Config.ShowContext || string.IsNullOrWhiteSpace(context)) return null;
            if (context == result.Text || context.Length > 240) return null;
            if (Languages.Normalize(result.Detected) == Languages.Normalize(Store.Config.TargetLang)) return null;
            return context;
        }

        private async Task<TranslationResult> ResolveAsync(TranslationResult result)
        {
            var config = Store.Config;
            if (string.IsNullOrEmpty(result.Context)) return result;

            bool isWord = result.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length == 1;
            var contextTask = SafeTranslate(result.Context, config.TargetLang);
            var groupsTask = isWord ? translator.GroupsAsync(result.Text, config.TargetLang) : Task.FromResult(new List<DictGroup>());
            var sensesTask = isWord && Languages.Normalize(result.Detected) == "en"
                ? translator.SensesAsync(result.Text, result.Context)
                : Task.FromResult(new List<Sense>());
            var glossTask = isWord ? BuildGlossAsync(result.Text, result.Context) : Task.FromResult<string>(null);
            var ipaTask = Store.Config.ShowIPA
                ? translator.IpaAsync(result.Text, Languages.Normalize(result.Detected))
                : Task.FromResult<string>(null);

            var all = Task.WhenAll(new Task[] { contextTask, groupsTask, sensesTask, glossTask, ipaTask });
            await Task.WhenAny(all, Task.Delay(2000));

            result.ContextTranslation = contextTask.IsCompletedSuccessfully ? contextTask.Result : null;
            result.Groups = groupsTask.IsCompletedSuccessfully ? groupsTask.Result : new List<DictGroup>();
            result.Senses = sensesTask.IsCompletedSuccessfully ? sensesTask.Result : new List<Sense>();
            string gloss = glossTask.IsCompletedSuccessfully ? glossTask.Result : null;
            if (string.IsNullOrEmpty(result.Ipa) && ipaTask.IsCompletedSuccessfully)
            {
                result.Ipa = ipaTask.Result;
            }

            if (!string.IsNullOrWhiteSpace(gloss))
            {
                result.Translation = gloss;
            }
            else if (!string.IsNullOrWhiteSpace(result.ContextTranslation))
            {
                var term = result.Groups.SelectMany(g => g.Terms)
                    .OrderByDescending(t => t.Length)
                    .FirstOrDefault(t => !string.IsNullOrEmpty(t) && t != result.Translation &&
                                         result.ContextTranslation.Contains(t));
                if (term != null) result.Translation = term;
            }
            return result;
        }

        private Task<string> SafeTranslate(string text, string target) =>
            translator.TranslateAsync(text, target).ContinueWith(t => t.IsCompletedSuccessfully ? t.Result.Translation : "");

        private Task<string> BuildGlossAsync(string word, string sentence)
        {
            var phrase = PhraseWindow(word, sentence);
            return phrase == null ? Task.FromResult<string>(null) : translator.PhraseAsync(phrase, Store.Config.TargetLang);
        }

        private static string PhraseWindow(string word, string sentence)
        {
            var tokens = sentence.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length <= 1) return null;
            int index = Array.FindIndex(tokens, t =>
                string.Equals(t.Trim(new[] { '.', ',', '!', '?', ';', ':', '"', '\'', '(', ')', '，', '。', '！', '？' }),
                    word, StringComparison.OrdinalIgnoreCase));
            if (index < 0) return null;
            int end = Math.Min(tokens.Length, index + 4);
            var phrase = string.Join(" ", tokens.Skip(index).Take(end - index));
            return string.Equals(phrase, word, StringComparison.OrdinalIgnoreCase) ? null : phrase;
        }

        // MARK: - rendering

        private void Render()
        {
            if (current == null) return;
            var config = Store.Config;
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
                foreach (var sense in current.Senses)
                {
                    string pos = config.ShowPOS ? LocalizedPos(sense.Pos) + " " : "";
                    AppendText(Environment.NewLine + pos + sense.Definition,
                        new Font("Microsoft YaHei UI", 9.5f), Color.FromArgb(90, 90, 90));
                    if (config.ShowExamples && !string.IsNullOrEmpty(sense.Example))
                    {
                        AppendText(Environment.NewLine + "  例: " + sense.Example,
                            new Font("Microsoft YaHei UI", 9f), Color.FromArgb(150, 150, 150));
                    }
                }
                foreach (var group in current.Groups)
                {
                    string pos = config.ShowPOS ? LocalizedPos(group.Pos) + " " : "";
                    AppendText(Environment.NewLine + pos + string.Join("、", group.Terms),
                        new Font("Microsoft YaHei UI", 9.5f), Color.FromArgb(90, 90, 90));
                }
            }

            header.Text = L10n.T("detected") + " " + Languages.Name(Languages.Normalize(current.Detected ?? "auto"));
            favoriteButton.Text = Store.IsFavorite(current.Text) ? "★" : "☆";
            expandedSize = new Size(expandedSize.Width, Math.Max(140, Math.Min(620, EstimateHeight())));
            ApplyMode();
            if (!userMoved) Position(null);
            content.SelectionStart = 0;
        }

        private static string LocalizedPos(string pos)
        {
            if (string.IsNullOrEmpty(pos)) return "";
            return pos.ToLowerInvariant() switch
            {
                "noun" => L10n.IsChinese ? "名词" : "noun",
                "verb" => L10n.IsChinese ? "动词" : "verb",
                "adjective" => L10n.IsChinese ? "形容词" : "adj.",
                "adverb" => L10n.IsChinese ? "副词" : "adv.",
                "pronoun" => L10n.IsChinese ? "代词" : "pron.",
                _ => pos
            };
        }

        private void AppendText(string text, Font font, Color color)
        {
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
            int height = 36 + 46; // header + footer
            foreach (var block in MeasureBlocks(width))
            {
                height += block;
            }
            return height + 12;
        }

        private IEnumerable<int> MeasureBlocks(int width)
        {
            var lines = content.Text.Split('\n');
            var font = content.Font;
            foreach (var line in lines)
            {
                var measured = TextRenderer.MeasureText(line.Length == 0 ? " " : line, font,
                    new Size(width, int.MaxValue), TextFormatFlags.WordBreak);
                yield return Math.Max(measured.Height, 6);
            }
        }

        private void ApplyMode()
        {
            var config = Store.Config;
            string mode = string.IsNullOrEmpty(config.DisplayMode) ? "card" : config.DisplayMode;
            Opacity = mode == "bubble" ? Math.Clamp(config.BubbleOpacity, 0.3, 1.0) : 0.98;
            tail = mode == "bubble" ? (tail == TailEdge.None ? TailEdge.Bottom : tail) : TailEdge.None;
            adjustingLayout = true;
            SetBounds(Left, Top, expandedSize.Width, expandedSize.Height + (tail != TailEdge.None ? 13 : 0));
            adjustingLayout = false;
            UpdateRegion();
        }

        private void UpdateRegion()
        {
            int tailSize = tail == TailEdge.None ? 0 : 13;
            var path = new GraphicsPath();
            var body = new Rectangle(0, tail == TailEdge.Bottom ? 0 : tailSize, Width, Height - tailSize);
            int radius = 14;
            path.AddArc(body.Left, body.Top, radius, radius, 180, 90);
            path.AddArc(body.Right - radius, body.Top, radius, radius, 270, 90);
            path.AddArc(body.Right - radius, body.Bottom - radius, radius, radius, 0, 90);
            path.AddArc(body.Left, body.Bottom - radius, radius, radius, 90, 90);
            path.CloseFigure();
            if (tail != TailEdge.None)
            {
                int x = Math.Clamp(tailAnchorX > 0 ? tailAnchorX : Width / 2, 30, Math.Max(30, Width - 30));
                var triangle = new GraphicsPath();
                if (tail == TailEdge.Bottom)
                {
                    triangle.AddPolygon(new[] { new Point(x - 11, body.Bottom - 1), new Point(x + 11, body.Bottom - 1), new Point(x, Height - 1) });
                }
                else
                {
                    triangle.AddPolygon(new[] { new Point(x - 11, body.Top + 1), new Point(x + 11, body.Top + 1), new Point(x, 1) });
                }
                path.AddPath(triangle, false);
            }
            Region = new Region(path);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(BackColor);
            g.FillRectangle(brush, ClientRectangle);
        }

        // MARK: - layout

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int tailSize = tail == TailEdge.None ? 0 : 13;
            int top = tail == TailEdge.Top ? tailSize : 0;
            int bodyHeight = Height - tailSize;
            int width = Width;
            header.SetBounds(16, top + 12, width - 100, 22);
            collapseButton.SetBounds(width - 58, top + 11, 22, 22);
            closeButton.SetBounds(width - 32, top + 11, 22, 22);
            footer.SetBounds(12, top + bodyHeight - 38, width - 24, 30);
            content.SetBounds(16, top + 40, width - 32, Math.Max(20, bodyHeight - 40 - 44));
        }

        // MARK: - positioning

        private void Position(Point? anchor)
        {
            var screen = Screen.FromPoint(anchor ?? Cursor.Position).WorkingArea;
            var point = anchor ?? Cursor.Position;
            string mode = Store.Config.DisplayMode;
            if (mode == "fixed")
            {
                string corner = Store.Config.FixedCorner;
                int x = corner is "topLeft" or "bottomLeft" ? screen.Left + 24 : screen.Right - Width - 24;
                int y = corner is "topLeft" or "topRight" ? screen.Top + 24 : screen.Bottom - Height - 24;
                Location = new Point(x, y);
                return;
            }
            if (mode == "bubble")
            {
                bool fitsAbove = point.Y - Height - 24 > screen.Top;
                int y = fitsAbove ? point.Y - Height - 12 : point.Y + 24;
                int x = Math.Clamp(point.X - Width / 2, screen.Left + 8, screen.Right - Width - 8);
                Location = new Point(x, y);
                tail = fitsAbove ? TailEdge.Bottom : TailEdge.Top;
                tailAnchorX = Math.Clamp(point.X - x, 30, Math.Max(30, Width - 30));
                return;
            }
            int cardX = Math.Min(point.X + 12, screen.Right - Width - 8);
            int cardY = point.Y - Height - 12;
            if (cardY < screen.Top + 8) cardY = point.Y + 24;
            Location = new Point(Math.Max(screen.Left + 8, cardX), cardY);
        }

        private void StartDrag()
        {
            userMoved = true;
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
        }

        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                var pos = new Point(m.LParam.ToInt32() & 0xFFFF, (m.LParam.ToInt32() >> 16) & 0xFFFF);
                pos = PointToClient(pos);
                int edge = 8;
                bool left = pos.X <= edge, right = pos.X >= ClientSize.Width - edge;
                bool top = pos.Y <= edge, bottom = pos.Y >= ClientSize.Height - edge;
                if (left && top) { m.Result = (IntPtr)13; return; }
                if (right && top) { m.Result = (IntPtr)14; return; }
                if (left && bottom) { m.Result = (IntPtr)16; return; }
                if (right && bottom) { m.Result = (IntPtr)17; return; }
                if (left) { m.Result = (IntPtr)10; return; }
                if (right) { m.Result = (IntPtr)11; return; }
                if (top) { m.Result = (IntPtr)12; return; }
                if (bottom) { m.Result = (IntPtr)15; return; }
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (!collapsed && WindowState == FormWindowState.Normal)
            {
                userResized = true;
                expandedSize = Size;
                UpdateRegion();
            }
        }

        // MARK: - actions

        private void Collapse()
        {
            if (collapsed) return;
            collapsed = true;
            expandedSize = Size;
            content.Visible = false;
            footer.Visible = false;
            collapseButton.Visible = false;
            Size = new Size(168, 44);
            tail = TailEdge.None;
            header.Text = "沃得易  ▸";
            UpdateRegion();
        }

        private void Expand()
        {
            if (!collapsed) return;
            collapsed = false;
            content.Visible = true;
            footer.Visible = true;
            collapseButton.Visible = true;
            Size = expandedSize;
            tail = Store.Config.DisplayMode == "bubble" ? TailEdge.Bottom : TailEdge.None;
            if (current != null) Render();
        }

        private void HidePopup()
        {
            Hide();
            current = null;
            userMoved = false;
            userResized = false;
            collapsed = false;
            content.Visible = true;
            footer.Visible = true;
            collapseButton.Visible = true;
        }

        private void Copy()
        {
            if (current == null) return;
            Clipboard.SetText(current.Translation ?? "");
        }

        private void ToggleFavorite()
        {
            if (current == null) return;
            var sense = current.Senses.FirstOrDefault();
            Store.ToggleFavorite(current.Text, current.Translation, current.Detected,
                current.Ipa ?? "",
                sense?.Pos ?? current.Groups.FirstOrDefault()?.Pos ?? "",
                sense?.Example ?? "",
                current.Context ?? "");
            favoriteButton.Text = Store.IsFavorite(current.Text) ? "★" : "☆";
        }

        private void Speak()
        {
            if (current == null) return;
            var text = current.Text;
            var lang = current.Detected;
            Task.Run(() => Native.Speak(text, lang));
        }

        private void ShowLanguageMenu()
        {
            var menu = new ContextMenuStrip();
            var auto = new ToolStripMenuItem(L10n.T("auto"));
            auto.Click += (_, _) => Retranslate("auto");
            menu.Items.Add(auto);
            menu.Items.Add(new ToolStripSeparator());
            foreach (var language in Languages.All)
            {
                var item = new ToolStripMenuItem(language.ToString());
                item.Click += (_, _) => Retranslate(language.Code);
                menu.Items.Add(item);
            }
            menu.Show(languageButton, new Point(0, languageButton.Height));
        }

        private async void Retranslate(string source)
        {
            if (string.IsNullOrEmpty(lastText)) return;
            await TranslateAsync(lastText, lastContext, null, source == "auto" ? "auto" : source);
            userMoved = true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HidePopup();
                return;
            }
            base.OnFormClosing(e);
        }
    }
}
