using System;
using System.Drawing;
using Interop.UIAutomationClient;

namespace WordEasy;

public static class ContextReader
{
	public static (Rectangle? rect, string sentence) Read()
	{
		try
		{
			IUIAutomationElement focusedElement = ((IUIAutomation)new CUIAutomationClass()).GetFocusedElement();
			if (focusedElement == null)
			{
				return (rect: null, sentence: null);
			}
			if (focusedElement.GetCurrentPattern(10014) is IUIAutomationTextPattern iUIAutomationTextPattern)
			{
				IUIAutomationTextRangeArray selection = iUIAutomationTextPattern.GetSelection();
				if (selection != null && selection.Length > 0)
				{
					IUIAutomationTextRange element = selection.GetElement(0);
					if (string.IsNullOrWhiteSpace(element.GetText(-1)))
					{
						return (rect: null, sentence: null);
					}
					// FIX: read the selection bounding rectangle BEFORE expanding the range
					// to the enclosing paragraph, otherwise the popup is anchored to the
					// paragraph rectangle instead of the selected text.
					Rectangle? rect = RectFrom(element.GetBoundingRectangles());
					IUIAutomationTextRange iUIAutomationTextRange = element.Clone();
					iUIAutomationTextRange.ExpandToEnclosingUnit(TextUnit.TextUnit_Paragraph);
					string text = iUIAutomationTextRange.GetText(-1);
					if (rect == null)
					{
						rect = RectFrom(iUIAutomationTextRange.GetBoundingRectangles());
					}
					return (rect: rect, sentence: text?.Trim());
				}
			}
			return (rect: null, sentence: null);
		}
		catch
		{
			return (rect: null, sentence: null);
		}
	}

	private static Rectangle? RectFrom(double[] boundingRectangles)
	{
		if (boundingRectangles == null || boundingRectangles.Length < 4)
		{
			return null;
		}
		double num = boundingRectangles[0];
		double num2 = boundingRectangles[1];
		double num3 = boundingRectangles[0];
		double num4 = boundingRectangles[1];
		for (int i = 0; i + 3 < boundingRectangles.Length; i += 4)
		{
			num = Math.Min(num, boundingRectangles[i]);
			num2 = Math.Min(num2, boundingRectangles[i + 1]);
			num3 = Math.Max(num3, boundingRectangles[i] + boundingRectangles[i + 2]);
			num4 = Math.Max(num4, boundingRectangles[i + 1] + boundingRectangles[i + 3]);
		}
		if (num3 <= num || num4 <= num2)
		{
			return null;
		}
		return Rectangle.FromLTRB((int)num, (int)num2, (int)num3, (int)num4);
	}
}
