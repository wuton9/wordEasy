namespace WordEasy;

public sealed class TargetLanguage
{
	public string Code { get; init; }

	public string Chinese { get; init; }

	public string English { get; init; }

	public override string ToString()
	{
		if (!L10n.IsChinese)
		{
			return English;
		}
		return Chinese;
	}
}
