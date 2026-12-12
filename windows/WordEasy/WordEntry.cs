using System.Collections.Generic;

namespace WordEasy;

public class WordEntry
{
	public string Id { get; set; } = "";

	public string Text { get; set; }

	public string Phonetic { get; set; } = "";

	public string Pos { get; set; } = "";

	public string Translation { get; set; }

	public string Example { get; set; } = "";

	public string ExampleTranslation { get; set; } = "";

	public string Context { get; set; } = "";

	public string Source { get; set; } = "";

	public string Lang { get; set; }

	public string Time { get; set; }

	public string Mastery { get; set; } = "Learning";

	public List<string> Tags { get; set; } = new List<string>();
}
