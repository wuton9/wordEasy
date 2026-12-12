using System.Collections.Generic;

namespace WordEasy;

public class DictGroup
{
	public string Pos { get; set; }

	public List<string> Terms { get; set; } = new List<string>();
}
