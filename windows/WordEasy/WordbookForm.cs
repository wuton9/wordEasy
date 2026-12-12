using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WordEasy
{
    public sealed class WordbookForm : Form
    {
        private readonly DataGridView grid;

        public WordbookForm()
        {
            Text = "单词本";
            Width = 720;
            Height = 460;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9.5f);

            grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                RowHeadersVisible = false,
                BackgroundColor = Color.White
            };
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "text", HeaderText = "原文", FillWeight = 30 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "translation", HeaderText = "译文", FillWeight = 40 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "lang", HeaderText = "语言", FillWeight = 12 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "time", HeaderText = "收藏时间", FillWeight = 18 });

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(8) };
            var speak = new Button { Text = "朗读", Width = 72 };
            speak.Click += (_, _) => SpeakSelected();
            var delete = new Button { Text = "删除", Width = 72 };
            delete.Click += (_, _) => DeleteSelected();
            var export = new Button { Text = "导出…", Width = 88 };
            export.Click += (_, _) => Export();
            var close = new Button { Text = "关闭", Width = 72 };
            close.Click += (_, _) => Hide();
            buttons.Controls.Add(speak);
            buttons.Controls.Add(delete);
            buttons.Controls.Add(export);
            buttons.Controls.Add(close);

            Controls.Add(grid);
            Controls.Add(buttons);
            Reload();
        }

        public void Reload()
        {
            grid.Rows.Clear();
            foreach (var entry in Store.Wordbook)
            {
                grid.Rows.Add(entry.Text, entry.Translation, Languages.Name(entry.Lang), entry.Time);
            }
        }

        private void Export()
        {
            using var dialog = new SaveFileDialog
            {
                Title = "导出单词本",
                FileName = "沃得易-单词本",
                Filter = "CSV (*.csv)|*.csv|Anki 牌组 (*.apkg)|*.apkg|PDF (*.pdf)|*.pdf",
                AddExtension = true,
                DefaultExt = "csv"
            };
            if (dialog.ShowDialog() != DialogResult.OK) return;
            try
            {
                var entries = Store.Wordbook;
                if (dialog.FilterIndex == 2)
                {
                    Exporter.ExportApkg(dialog.FileName, entries);
                }
                else if (dialog.FilterIndex == 3)
                {
                    Exporter.ExportPdf(dialog.FileName, entries);
                }
                else
                {
                    Exporter.ExportCsv(dialog.FileName, entries);
                }
                MessageBox.Show("导出完成：\n" + dialog.FileName, "沃得易");
            }
            catch (Exception ex)
            {
                MessageBox.Show("导出失败：" + ex.Message, "沃得易");
            }
        }

        private WordEntry Selected()
        {
            if (grid.CurrentRow == null) return null;
            var text = grid.CurrentRow.Cells[0].Value?.ToString();
            return Store.Wordbook.FirstOrDefault(w => w.Text == text);
        }

        private void SpeakSelected()
        {
            var entry = Selected();
            if (entry != null) Task.Run(() => Native.Speak(entry.Text, entry.Lang));
        }

        private void DeleteSelected()
        {
            var entry = Selected();
            if (entry == null) return;
            Store.RemoveFavorite(entry);
            Reload();
        }
    }
}
