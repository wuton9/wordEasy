using System.Collections.Generic;

namespace WordEasy;

public class TranslationResult
{
	public string Text { get; set; }

	public string Translation { get; set; }

	public string Detected { get; set; }

	public string Provider { get; set; }

	public string Ipa { get; set; }

	public string Context { get; set; }

	public string ContextTranslation { get; set; }

	public List<Sense> Senses { get; set; } = new List<Sense>();

	public List<DictGroup> Groups { get; set; } = new List<DictGroup>();
}
