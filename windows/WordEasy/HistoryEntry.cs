using System.Collections.Generic;

namespace WordEasy;

public class HistoryEntry
{
	public string Text { get; set; }

	public string Lang { get; set; }

	public List<string> Meanings { get; set; } = new List<string>();

	public int Count { get; set; }

	public string FirstTime { get; set; }

	public string LastTime { get; set; }

	public string Context { get; set; }
}
