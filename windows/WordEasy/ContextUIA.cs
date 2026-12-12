using System;
using System.Drawing;
using Interop.UIAutomationClient;

namespace WordEasy
{
    public static class ContextReader
    {
        public static (Rectangle? rect, string sentence) Read()
        {
            try
            {
                var automation = new CUIAutomation();
                var element = automation.GetFocusedElement();
                if (element == null) return (null, null);

                object patternObject = element.GetCurrentPattern(UIA_PatternIds.UIA_TextPatternId);
                if (patternObject is IUIAutomationTextPattern pattern)
                {
                    var selection = pattern.GetSelection();
                    if (selection != null && selection.Length > 0)
                    {
                        var range = selection.GetElement(0);
                        string selected = range.GetText(-1);
                        if (string.IsNullOrWhiteSpace(selected)) return (null, null);

                        var paragraph = range.Clone();
                        paragraph.ExpandToEnclosingUnit(TextUnit.TextUnit_Paragraph);
                        string sentence = paragraph.GetText(-1);

                        double[] rects = paragraph.GetBoundingRectangles();
                        Rectangle? bounds = null;
                        if (rects != null && rects.Length >= 4)
                        {
                            double left = rects[0], top = rects[1], right = rects[0], bottom = rects[1];
                            for (int i = 0; i + 3 < rects.Length; i += 4)
                            {
                                left = Math.Min(left, rects[i]);
                                top = Math.Min(top, rects[i + 1]);
                                right = Math.Max(right, rects[i] + rects[i + 2]);
                                bottom = Math.Max(bottom, rects[i + 1] + rects[i + 3]);
                            }
                            bounds = Rectangle.FromLTRB((int)left, (int)top, (int)right, (int)bottom);
                        }
                        return (bounds, sentence?.Trim());
                    }
                }
                return (null, null);
            }
            catch
            {
                return (null, null);
            }
        }
    }
}
