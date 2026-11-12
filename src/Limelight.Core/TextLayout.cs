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
