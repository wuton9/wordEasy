using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WordEasy;

public sealed class HistoryForm : Form
{
	private readonly DataGridView grid;

	private readonly TextBox search;

	private readonly Label countLabel;

	public HistoryForm()
	{
		Text = "历史记录";
		base.Width = 760;
		base.Height = 480;
		base.StartPosition = FormStartPosition.CenterScreen;
		Font = new Font("Microsoft YaHei UI", 9.5f);
		search = new TextBox
		{
			Dock = DockStyle.Top,
			Margin = new Padding(8)
		};
		search.TextChanged += delegate
		{
			Reload();
		};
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
		grid.Columns.Add(new DataGridViewTextBoxColumn
		{
			Name = "text",
			HeaderText = "单词",
			FillWeight = 25f
		});
		grid.Columns.Add(new DataGridViewTextBoxColumn
		{
			Name = "meanings",
			HeaderText = "释义",
			FillWeight = 45f
		});
		grid.Columns.Add(new DataGridViewTextBoxColumn
		{
			Name = "count",
			HeaderText = "次数",
			FillWeight = 10f,
			ReadOnly = true
		});
		grid.Columns.Add(new DataGridViewTextBoxColumn
		{
			Name = "last",
			HeaderText = "最近查询",
			FillWeight = 20f
		});
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
		{
			Dock = DockStyle.Bottom,
			Height = 44,
			Padding = new Padding(8)
		};
		Button button = new Button
		{
			Text = "复制译文",
			Width = 88
		};
		button.Click += delegate
		{
			CopySelected();
		};
		Button button2 = new Button
		{
			Text = "收藏",
			Width = 72
		};
		button2.Click += delegate
		{
			FavoriteSelected();
		};
		Button button3 = new Button
		{
			Text = "清空",
			Width = 72
		};
		button3.Click += delegate
		{
			ClearHistory();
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
		countLabel = new Label
		{
			Dock = DockStyle.Bottom,
			Height = 24,
			TextAlign = ContentAlignment.MiddleLeft
		};
		base.Controls.Add(grid);
		base.Controls.Add(search);
		base.Controls.Add(countLabel);
		base.Controls.Add(flowLayoutPanel);
		Reload();
	}

	public void Reload()
	{
		string query = search.Text.Trim();
		List<HistoryEntry> list = (from h in Store.History
			where query.Length == 0 || h.Text.Contains(query, StringComparison.OrdinalIgnoreCase) || string.Join(" ", h.Meanings).Contains(query, StringComparison.OrdinalIgnoreCase)
			orderby h.LastTime descending
			select h).ToList();
		grid.Rows.Clear();
		foreach (HistoryEntry item in list)
		{
			grid.Rows.Add(item.Text, string.Join(" / ", item.Meanings), item.Count, item.LastTime);
		}
		countLabel.Text = $"{list.Count} 条记录";
	}

	private HistoryEntry Selected()
	{
		if (grid.CurrentRow == null)
		{
			return null;
		}
		string text = grid.CurrentRow.Cells[0].Value?.ToString();
		return Store.History.FirstOrDefault((HistoryEntry h) => h.Text == text);
	}

	private void CopySelected()
	{
		HistoryEntry historyEntry = Selected();
		if (historyEntry != null)
		{
			try
			{
				Clipboard.SetText(string.Join(" / ", historyEntry.Meanings));
			}
			catch (Exception ex)
			{
				Store.Log("history copy failed: " + ex.Message);
			}
		}
	}

	private void FavoriteSelected()
	{
		HistoryEntry historyEntry = Selected();
		if (historyEntry != null)
		{
			Store.ToggleFavorite(historyEntry.Text, historyEntry.Meanings.FirstOrDefault() ?? "", historyEntry.Lang);
		}
	}

	private void ClearHistory()
	{
		if (MessageBox.Show("确定清空全部历史记录吗？", "清空", MessageBoxButtons.OKCancel) == DialogResult.OK)
		{
			Store.ClearHistory();
			Reload();
		}
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (e.CloseReason == CloseReason.UserClosing)
		{
			// AppContext caches this form instance; disposing it would break reopening.
			e.Cancel = true;
			Hide();
		}
		base.OnFormClosing(e);
	}
}
