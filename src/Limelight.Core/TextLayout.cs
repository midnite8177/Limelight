using SkiaSharp;

namespace Limelight.Core;

public enum TextAlign { Center, Left, Right }

/// <summary>The lines of a text and their size, for one font.</summary>
public sealed record TextBlock(IReadOnlyList<string> Lines, float Width, float Height, float LineHeight);

/// <summary>Divides a text into lines and measures them.</summary>
public static class TextLayout
{
    /// <summary>The lines and the size of the text of a text node.</summary>
    public static TextBlock Of(Node node, SKFont font) =>
        Of(node.Text, font, (float)node.Width, (float)(node.Size * node.LineHeight));

    /// <summary>
    /// Divides a text into the smallest number of lines that fit the wrap width, then makes the lines as equal in
    /// width as possible. A caption uses this, thus its last line is not one short word.
    /// </summary>
    public static TextBlock Balanced(string text, SKFont font, float wrapWidth, float lineHeight)
    {
        var block = Of(text, font, wrapWidth, lineHeight);
        if (wrapWidth <= 0 || block.Lines.Count == text.Split('\n').Length) return block;

        // The search finds the smallest wrap width that gives the same number of lines.
        float low = 0, high = wrapWidth;
        for (var step = 0; step < 12; step++)
        {
            var middle = (low + high) / 2;
            var candidate = Of(text, font, middle, lineHeight);
            if (candidate.Lines.Count <= block.Lines.Count && candidate.Width <= wrapWidth)
            {
                block = candidate;
                high = middle;
            }
            else
            {
                low = middle;
            }
        }
        return block;
    }

    /// <summary>
    /// Divides a text into lines. A line break in the text starts a new line. If the wrap width is more than zero, a
    /// line that is wider goes on at the last space that fits. A word that is wider than the wrap width stays whole.
    /// </summary>
    public static TextBlock Of(string text, SKFont font, float wrapWidth, float lineHeight)
    {
        var lines = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            if (wrapWidth <= 0 || font.MeasureText(line) <= wrapWidth)
            {
                lines.Add(line);
                continue;
            }

            // The spaces at the start of a line stay, because they are the indent of a line of code.
            var indent = line.Length - line.TrimStart(' ').Length;
            var current = line[..indent];
            foreach (var word in line[indent..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var longer = current.Trim().Length == 0 ? current + word : current + " " + word;
                if (current.Trim().Length > 0 && font.MeasureText(longer) > wrapWidth)
                {
                    lines.Add(current);
                    current = word;
                }
                else
                {
                    current = longer;
                }
            }
            lines.Add(current);
        }

        var width = lines.Count == 0 ? 0 : lines.Max(line => font.MeasureText(line));
        return new TextBlock(lines, width, lines.Count * lineHeight, lineHeight);
    }
}
