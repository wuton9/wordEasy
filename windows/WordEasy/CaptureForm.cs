using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace WordEasy;

public sealed class CaptureForm : Form
{
	private readonly Label label;

	private bool closed;

	public string Result { get; private set; }

	public CaptureForm()
	{
		Text = "设置触发键";
		base.Width = 380;
		base.Height = 150;
		base.StartPosition = FormStartPosition.CenterParent;
		base.FormBorderStyle = FormBorderStyle.FixedDialog;
		base.MaximizeBox = false;
		base.MinimizeBox = false;
		base.KeyPreview = true;
		label = new Label
		{
			Dock = DockStyle.Fill,
			TextAlign = ContentAlignment.MiddleCenter,
			Text = "请按下鼠标侧键，或组合键（如 Ctrl+Alt+T）\nEsc 取消",
			Font = new Font("Microsoft YaHei UI", 10f)
		};
		base.Controls.Add(label);
		base.KeyDown += delegate(object? _, KeyEventArgs e)
		{
			if (e.KeyCode == Keys.Escape)
			{
				base.DialogResult = DialogResult.Cancel;
				Close();
			}
			else
			{
				Keys keyCode = e.KeyCode;
				if (((uint)(keyCode - 16) > 2u && (uint)(keyCode - 91) > 1u) || 1 == 0)
				{
					List<string> list = new List<string>();
					if (e.Control)
					{
						list.Add("ctrl");
					}
					if (e.Alt)
					{
						list.Add("alt");
					}
					if (e.Shift)
					{
						list.Add("shift");
					}
					if (list.Count == 0 && (e.KeyCode < Keys.F1 || e.KeyCode > Keys.F12))
					{
						label.Text = "需要与 Ctrl / Alt / Shift 组合使用";
					}
					else
					{
						list.Add(e.KeyCode.ToString().ToLowerInvariant());
						SetResult("hotkey:" + string.Join("+", list));
					}
				}
			}
		};
	}

	public void SetResult(string value)
	{
		if (!closed)
		{
			closed = true;
			Result = value;
			base.DialogResult = DialogResult.OK;
			Close();
		}
	}
}
