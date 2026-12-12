using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WordEasy
{
    public sealed class HistoryForm : Form
    {
        private readonly DataGridView grid;
        private readonly TextBox search;
        private readonly Label countLabel;

        public HistoryForm()
        {
            Text = "历史记录";
            Width = 760;
            Height = 480;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9.5f);

            search = new TextBox { Dock = DockStyle.Top, Margin = new Padding(8) };
            search.TextChanged += (_, _) => Reload();

            grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                RowHeadersVisible = false,
                BackgroundColor = Color.White
            };
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "text", HeaderText = "单词", FillWeight = 25 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "meanings", HeaderText = "释义", FillWeight = 45 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "count", HeaderText = "次数", FillWeight = 10, ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "last", HeaderText = "最近查询", FillWeight = 20 });

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(8) };
            var copy = new Button { Text = "复制译文", Width = 88 };
            copy.Click += (_, _) => CopySelected();
            var favorite = new Button { Text = "收藏", Width = 72 };
            favorite.Click += (_, _) => FavoriteSelected();
            var clear = new Button { Text = "清空", Width = 72 };
            clear.Click += (_, _) => ClearHistory();
            var close = new Button { Text = "关闭", Width = 72 };
            close.Click += (_, _) => Hide();
            buttons.Controls.Add(copy);
            buttons.Controls.Add(favorite);
            buttons.Controls.Add(clear);
            buttons.Controls.Add(close);

            countLabel = new Label { Dock = DockStyle.Bottom, Height = 24, TextAlign = ContentAlignment.MiddleLeft };
            Controls.Add(grid);
            Controls.Add(search);
            Controls.Add(countLabel);
            Controls.Add(buttons);

            Reload();
        }

        public void Reload()
        {
            var query = search.Text.Trim();
            var rows = Store.History
                .Where(h => query.Length == 0 ||
                            h.Text.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            string.Join(" ", h.Meanings).Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(h => h.LastTime)
                .ToList();
            grid.Rows.Clear();
            foreach (var entry in rows)
            {
                grid.Rows.Add(entry.Text, string.Join(" / ", entry.Meanings), entry.Count, entry.LastTime);
            }
            countLabel.Text = $"{rows.Count} 条记录";
        }

        private HistoryEntry Selected()
        {
            if (grid.CurrentRow == null) return null;
            string text = grid.CurrentRow.Cells[0].Value?.ToString();
            return Store.History.FirstOrDefault(h => h.Text == text);
        }

        private void CopySelected()
        {
            var entry = Selected();
            if (entry == null) return;
            Clipboard.SetText(string.Join(" / ", entry.Meanings));
        }

        private void FavoriteSelected()
        {
            var entry = Selected();
            if (entry == null) return;
            Store.ToggleFavorite(entry.Text, entry.Meanings.FirstOrDefault() ?? "", entry.Lang);
        }

        private void ClearHistory()
        {
            if (MessageBox.Show("确定清空全部历史记录吗？", "清空", MessageBoxButtons.OKCancel) == DialogResult.OK)
            {
                Store.ClearHistory();
                Reload();
            }
        }
    }
}
