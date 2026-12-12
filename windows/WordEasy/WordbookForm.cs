using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WordEasy;

public sealed class WordbookForm : Form
{
	private readonly DataGridView grid;

	public WordbookForm()
	{
		Text = "单词本";
		base.Width = 720;
		base.Height = 460;
		base.StartPosition = FormStartPosition.CenterScreen;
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
		grid.Columns.Add(new DataGridViewTextBoxColumn
		{
			Name = "text",
			HeaderText = "原文",
			FillWeight = 30f
		});
		grid.Columns.Add(new DataGridViewTextBoxColumn
		{
			Name = "translation",
			HeaderText = "译文",
			FillWeight = 40f
		});
		grid.Columns.Add(new DataGridViewTextBoxColumn
		{
			Name = "lang",
			HeaderText = "语言",
			FillWeight = 12f
		});
		grid.Columns.Add(new DataGridViewTextBoxColumn
		{
			Name = "time",
			HeaderText = "收藏时间",
			FillWeight = 18f
		});
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
		{
			Dock = DockStyle.Bottom,
			Height = 44,
			Padding = new Padding(8)
		};
		Button button = new Button
		{
			Text = "朗读",
			Width = 72
		};
		button.Click += delegate
		{
			SpeakSelected();
		};
		Button button2 = new Button
		{
			Text = "删除",
			Width = 72
		};
		button2.Click += delegate
		{
			DeleteSelected();
		};
		Button button3 = new Button
		{
			Text = "导出…",
			Width = 88
		};
		button3.Click += delegate
		{
			Export();
		};
		Button button4 = new Button
		{
			Text = "关闭",
			Width = 72
		};
		button4.Click += delegate
		{
			Hide();
		};
		flowLayoutPanel.Controls.Add(button);
		flowLayoutPanel.Controls.Add(button2);
		flowLayoutPanel.Controls.Add(button3);
		flowLayoutPanel.Controls.Add(button4);
		base.Controls.Add(grid);
		base.Controls.Add(flowLayoutPanel);
		Reload();
	}

	public void Reload()
	{
		grid.Rows.Clear();
		foreach (WordEntry item in Store.Wordbook)
		{
			grid.Rows.Add(item.Text, item.Translation, Languages.Name(item.Lang), item.Time);
		}
	}

	private void Export()
	{
		using SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Title = "导出单词本",
			FileName = "沃得易-单词本",
			Filter = "CSV (*.csv)|*.csv|Anki 牌组 (*.apkg)|*.apkg|PDF (*.pdf)|*.pdf",
			AddExtension = true,
			DefaultExt = "csv"
		};
		if (saveFileDialog.ShowDialog() != DialogResult.OK)
		{
			return;
		}
		try
		{
			List<WordEntry> wordbook = Store.Wordbook;
			if (saveFileDialog.FilterIndex == 2)
			{
				Exporter.ExportApkg(saveFileDialog.FileName, wordbook);
			}
			else if (saveFileDialog.FilterIndex == 3)
			{
				Exporter.ExportPdf(saveFileDialog.FileName, wordbook);
			}
			else
			{
				Exporter.ExportCsv(saveFileDialog.FileName, wordbook);
			}
			MessageBox.Show("导出完成：\n" + saveFileDialog.FileName, "沃得易");
		}
		catch (Exception ex)
		{
			MessageBox.Show("导出失败：" + ex.Message, "沃得易");
		}
	}

	private WordEntry Selected()
	{
		if (grid.CurrentRow == null)
		{
			return null;
		}
		string text = grid.CurrentRow.Cells[0].Value?.ToString();
		return Store.Wordbook.FirstOrDefault((WordEntry w) => w.Text == text);
	}

	private void SpeakSelected()
	{
		WordEntry entry = Selected();
		if (entry != null)
		{
			Task.Run(delegate
			{
				Native.Speak(entry.Text, entry.Lang);
			});
		}
	}

	private void DeleteSelected()
	{
		WordEntry wordEntry = Selected();
		if (wordEntry != null)
		{
			Store.RemoveFavorite(wordEntry);
			Reload();
		}
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (e.CloseReason == CloseReason.UserClosing)
		{
			// AppContext caches this form instance; disposing it would make every later
			// "单词本" menu click throw ObjectDisposedException. Hide instead.
			e.Cancel = true;
			Hide();
		}
		base.OnFormClosing(e);
	}
}
