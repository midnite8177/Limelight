using System.Text;

namespace Limelight.Core;

/// <summary>
/// Reads the marks of a rich text: **bold**, `code` and [text](#color). The result is the text with no marks, and
/// one span for each part that has a weight, a typeface or a color of its own.
/// </summary>
public static class RichText
{
    /// <summary>The characters that start a mark. A backslash before one of them makes it a normal character.</summary>
    private const string Marks = "*`[\\";

    /// <summary>True if the text can have a mark, thus a text with no such character needs no more work.</summary>
    public static bool HasMarks(string text) => text.Contains("**", StringComparison.Ordinal) || text.Contains('`') || text.Contains("](#", StringComparison.Ordinal) || text.Contains('\\');

    /// <summary>
    /// The text with no marks, and its spans. A mark with no end stays in the text as it is. If the text has a
    /// span, each sequence of spaces in a line becomes one space, because a line that goes on to a new line
    /// replaces one space.
    /// </summary>
    public static (string Text, IReadOnlyList<TextSpan> Spans) Parse(string text)
    {
        var plain = new StringBuilder();
        var styles = new List<(bool Bold, bool Mono, string? Fill)>();

        void Read(string part, bool bold, string? fill)
        {
            for (var i = 0; i < part.Length;)
            {
                if (part[i] == '\\' && i + 1 < part.Length && Marks.Contains(part[i + 1]))
                {
                    Add(part[i + 1], bold, false, fill);
                    i += 2;
                }
                else if (part[i] == '`' && part.IndexOf('`', i + 1) is var close and > 0)
                {
                    // The text of a code mark is as it is: a mark in it is a normal character.
                    foreach (var character in part[(i + 1)..close]) Add(character, bold, true, fill);
                    i = close + 1;
                }
                else if (part.AsSpan(i).StartsWith("**") && part.IndexOf("**", i + 2, StringComparison.Ordinal) is var end and > 0 && end > i + 2)
                {
                    Read(part[(i + 2)..end], true, fill);
                    i = end + 2;
                }
                else if (part[i] == '[' && Link(part, i) is var (label, color, next))
                {
                    Read(label, bold, color);
                    i = next;
                }
                else
                {
                    Add(part[i], bold, false, fill);
                    i++;
                }
            }
        }

        void Add(char character, bool bold, bool mono, string? fill)
        {
            plain.Append(character);
            styles.Add((bold, mono, fill));
        }

        Read(text, false, null);
        if (styles.All(style => style == default)) return (plain.ToString(), []);

        // One space between two words, thus the place of each character stays correct after a wrap.
        var result = new StringBuilder();
        var kept = new List<(bool Bold, bool Mono, string? Fill)>();
        for (var i = 0; i < plain.Length; i++)
        {
            var indent = result.Length == 0 || result[^1] == '\n' || kept.Count > 0 && result[^1] == ' ' && Indent(result);
            if (plain[i] == ' ' && result.Length > 0 && result[^1] == ' ' && !indent && !styles[i].Mono) continue;
            result.Append(plain[i]);
            kept.Add(styles[i]);
        }

        var spans = new List<TextSpan>();
        for (var i = 0; i < kept.Count;)
        {
            var end = i + 1;
            while (end < kept.Count && kept[end] == kept[i] && result[end] != '\n') end++;
            if (kept[i] != default) spans.Add(new TextSpan(i, end, kept[i].Fill, kept[i].Bold, kept[i].Mono));
            i = end;
        }
        return (result.ToString(), spans);
    }

    /// <summary>True if the text ends with spaces that are the start of a line.</summary>
    private static bool Indent(StringBuilder text)
    {
        for (var i = text.Length - 1; i >= 0; i--)
        {
            if (text[i] == '\n') return true;
            if (text[i] != ' ') return false;
        }
        return true;
    }

    /// <summary>Reads [label](#color) at a position. Returns null if the text there is not such a mark.</summary>
    private static (string Label, string Color, int Next)? Link(string text, int start)
    {
        var close = text.IndexOf("](#", start, StringComparison.Ordinal);
        if (close < 0 || text.IndexOf('\n', start, close - start) >= 0) return null;
        var end = text.IndexOf(')', close);
        if (end < 0) return null;
        var color = text[(close + 2)..end];
        if (color.Length is not (4 or 7) || !color.Skip(1).All(Uri.IsHexDigit)) return null;
        return (text[(start + 1)..close], color, end + 1);
    }
}
