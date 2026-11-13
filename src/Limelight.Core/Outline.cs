using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Limelight.Core;

/// <summary>The script from an outline: its text, the number of its scenes, and the texts of the outline that are in no scene.</summary>
public sealed record OutlineScript(string Text, int Scenes, IReadOnlyList<string> Left);

/// <summary>
/// Writes a first script from a Markdown outline. The script uses the library of parts. A heading of the first level
/// becomes a title scene. Each other heading starts a section: a list becomes a list scene, a code block becomes a
/// code scene, an image becomes an image scene, and a table becomes a table scene. A paragraph beside a code block or an image becomes the text
/// beside it. A comment becomes a note for the presenter in the scene of its section.
/// </summary>
public static partial class Outline
{
    /// <summary>The largest number of points in one list scene. A longer list continues in a subsequent scene.</summary>
    public const int MaxItems = 6;

    /// <summary>The largest number of rows below the header in one table scene. A longer table continues in a subsequent scene.</summary>
    public const int MaxRows = 6;

    /// <summary>The largest number of characters of a note beside a code block or an image.</summary>
    public const int MaxNote = 160;

    private abstract record Block;
    private sealed record Heading(int Level, string Text) : Block;
    private sealed record Paragraph(string Text) : Block;
    private sealed record Items(List<string> Texts) : Block;
    private sealed record Code(string Language, string Text) : Block;
    private sealed record Image(string Title, string Path) : Block;
    private sealed record Comment(string Text) : Block;
    private sealed record Table(List<string[]> Rows) : Block;

    /// <summary>One call of a scene function in the script. A text of the outline that is in no scene has no function, and it is a comment in the script.</summary>
    private sealed class Call
    {
        public string Function = "", Name = "", Heading = "", Arguments = "", Text = "";
        public List<string> Options = [];
        public string Note = "";
    }

    /// <param name="markdown">The text of the outline.</param>
    /// <param name="source">The name of the outline file, for the first comment of the script.</param>
    /// <param name="imagePath">Changes the path of an image in the outline into its path in the script.</param>
    public static OutlineScript ToScript(string markdown, string source = "", Func<string, string>? imagePath = null)
    {
        var blocks = Parse(markdown);
        var calls = new List<Call>();
        // The comments of the outline that wait for a scene. A comment is a note for the presenter.
        var notes = new List<string>();
        Call? last = null;
        // The last scene of the current section, or null if the section has no scene yet.
        Call? sectionLast = null;
        var used = new SortedSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>();
        var left = new List<string>();
        var pending = new List<string>();
        string? title = null;
        var scenes = 0;
        var sectionScenes = 0;
        var sectionOpen = false;

        string Name(string text)
        {
            var slug = NotWord().Replace(text.ToLowerInvariant(), "-").Trim('-');
            if (slug.Length > 40) slug = slug[..40].Trim('-');
            if (slug.Length == 0) slug = "scene";
            var name = slug;
            for (var i = 2; !names.Add(name); i++) name = $"{slug}-{i}";
            return name;
        }

        void Call(string function, string heading, string arguments, params string[] options)
        {
            used.Add(function);
            // A section with more than one scene gives a number to each scene after the first.
            var shown = sectionScenes == 0 ? heading : $"{heading} ({sectionScenes + 1})";
            last = new Call { Function = function, Name = Name(shown), Heading = shown, Arguments = arguments, Options = [.. options], Note = string.Join(" ", notes) };
            calls.Add(last);
            sectionLast = last;
            notes.Clear();
            scenes++;
            sectionScenes++;
        }

        void Leave(IEnumerable<string> texts)
        {
            foreach (var text in texts)
            {
                left.Add(text);
                calls.Add(new Call { Text = text.ReplaceLineEndings(" ") });
            }
        }

        // The paragraphs of a section with no other content become the points of a list scene.
        void Flush()
        {
            if (pending.Count > 0 && sectionScenes == 0) List(pending);
            else Leave(pending);
            pending.Clear();
            // A heading with no content is a scene that starts a part of the presentation.
            if (sectionOpen && sectionScenes == 0 && title is not null) Call("titleScene", title, "");
            sectionOpen = false;
            // A comment after the last scene of a section is a note of that scene.
            if (notes.Count > 0 && sectionLast is not null)
            {
                sectionLast.Note = string.Join(" ", notes.Prepend(sectionLast.Note).Where(n => n.Length > 0));
                notes.Clear();
            }
            sectionLast = null;
        }

        void List(IReadOnlyList<string> items)
        {
            foreach (var part in items.Chunk(MaxItems))
                Call("listScene", title ?? "", ", [\n" + string.Concat(part.Select(item => $"  {Quote(item)},\n")) + "]");
        }

        // The note of a code block or an image: the paragraphs before it, or the paragraph after it.
        string Note(ref int index)
        {
            var note = string.Join(" ", pending);
            pending.Clear();
            if (note.Length == 0 && index + 1 < blocks.Count && blocks[index + 1] is Paragraph after)
            {
                note = after.Text;
                index++;
            }
            if (note.Length <= MaxNote) return note;
            Leave([note]);
            return "";
        }

        for (var i = 0; i < blocks.Count; i++)
        {
            switch (blocks[i])
            {
                case Heading { Level: 1 } heading:
                    Flush();
                    var subtitle = i + 1 < blocks.Count && blocks[i + 1] is Paragraph line ? line.Text : null;
                    if (subtitle is not null) i++;
                    sectionScenes = 0;
                    Call("titleScene", heading.Text, subtitle is null ? "" : $", {Quote(subtitle)}");
                    // Content below the title, before the next heading, is a section with the same title.
                    title = heading.Text;
                    sectionScenes = 0;
                    break;
                case Heading heading:
                    Flush();
                    title = heading.Text;
                    sectionScenes = 0;
                    sectionOpen = true;
                    break;
                case Paragraph paragraph:
                    pending.Add(paragraph.Text);
                    break;
                case Comment comment:
                    notes.Add(comment.Text);
                    break;
                case Items items:
                    Leave(pending);
                    pending.Clear();
                    List(items.Texts);
                    break;
                case Table table:
                    Leave(pending);
                    pending.Clear();
                    // Each part of a long table has the header of the table.
                    foreach (var part in table.Rows.Skip(1).Chunk(MaxRows))
                        Call("tableScene", title ?? "", ", [\n" + string.Concat(part.Prepend(table.Rows[0]).Select(row => $"  [{string.Join(", ", row.Select(Quote))}],\n")) + "]");
                    break;
                case Code code:
                    var codeNote = Note(ref i);
                    var language = Syntax.Names.Contains(code.Language) ? code.Language : "text";
                    Call("codeScene", title ?? "", $", {QuoteLines(code.Text)}", [$"language: {Quote(language)}", .. codeNote.Length > 0 ? (string[])[$"note: {Quote(codeNote)}"] : []]);
                    break;
                case Image image when image.Path.Contains("://"):
                    Leave([$"the image {image.Path}. Limelight does not download an image. Put the file beside the script."]);
                    break;
                case Image image:
                    var imageNote = Note(ref i);
                    Call("imageScene", title ?? image.Title, $", {Quote(imagePath?.Invoke(image.Path) ?? image.Path)}", imageNote.Length > 0 ? [$"note: {Quote(imageNote)}"] : []);
                    break;
            }
        }
        Flush();
        // A comment with no scene after it and no scene in its section is a note of the last scene.
        if (notes.Count > 0 && last is not null) last.Note = string.Join(" ", notes.Prepend(last.Note).Where(n => n.Length > 0));

        if (scenes == 0)
            throw new ScriptException("The outline has no content for a scene. Write a heading, a list, a code block or an image.");

        var script = $"""
            // A first script from {(source.Length > 0 ? source : "an outline")}. Change it as necessary.
            // Each call adds one scene. The command "limelight types" shows the functions of the library of parts.
            import {"{"} start, {string.Join(", ", used)} {"}"} from "limelight/parts";

            start();

            {string.Concat(calls.Select(Line))}
            """;
        return new OutlineScript(script, scenes, left);
    }

    /// <summary>The line of the script for one call.</summary>
    private static string Line(Call call)
    {
        if (call.Function.Length == 0) return $"// The outline has this text, which is in no scene: {call.Text}\n";
        var options = call.Note.Length > 0 ? [.. call.Options, $"presenterNote: {Quote(call.Note)}"] : call.Options;
        // The options of a title scene come after its line of text, thus a title scene with options has that argument.
        var arguments = call.Function == "titleScene" && call.Arguments.Length == 0 && options.Count > 0 ? ", \"\"" : call.Arguments;
        return $"{call.Function}({Quote(call.Name)}, {Quote(call.Heading)}{arguments}{(options.Count > 0 ? $", {{ {string.Join(", ", options)} }}" : "")});\n";
    }

    private static List<Block> Parse(string markdown)
    {
        var blocks = new List<Block>();
        var paragraph = new List<string>();
        var lines = markdown.ReplaceLineEndings("\n").Split('\n');

        void EndParagraph()
        {
            if (paragraph.Count > 0) blocks.Add(new Paragraph(Plain(string.Join(" ", paragraph))));
            paragraph.Clear();
        }

        var i = 0;
        // Front matter is data about the file, and not content.
        if (lines.Length > 0 && lines[0].Trim() == "---")
        {
            i = Array.FindIndex(lines, 1, line => line.Trim() == "---") + 1;
        }

        for (; i < lines.Length; i++)
        {
            var line = lines[i];
            var text = line.Trim();

            if (Fence().Match(text) is { Success: true } fence)
            {
                EndParagraph();
                var code = new List<string>();
                var marker = fence.Groups[1].Value;
                for (i++; i < lines.Length && !lines[i].Trim().StartsWith(marker, StringComparison.Ordinal); i++) code.Add(lines[i]);
                var indent = code.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
                blocks.Add(new Code(fence.Groups[2].Value.ToLowerInvariant(), string.Join("\n", code.Select(l => l.Length >= indent ? l[indent..] : l)).TrimEnd()));
            }
            else if (text.StartsWith("<!--", StringComparison.Ordinal))
            {
                EndParagraph();
                var comment = new List<string>();
                for (; i < lines.Length; i++)
                {
                    comment.Add(lines[i]);
                    if (lines[i].Contains("-->")) break;
                }
                var note = Spaces().Replace(string.Join(" ", comment).Replace("<!--", "").Split("-->")[0], " ").Trim();
                if (note.Length > 0) blocks.Add(new Comment(note));
            }
            else if (text.StartsWith('|') && i + 1 < lines.Length && TableRule().IsMatch(lines[i + 1].Trim()))
            {
                // A table: a header row, a row of hyphens, and the rows of the table.
                EndParagraph();
                var rows = new List<string[]> { Cells(text) };
                for (i += 2; i < lines.Length && lines[i].Trim().StartsWith('|'); i++) rows.Add(Cells(lines[i].Trim()));
                i--;
                if (rows.Count > 1) blocks.Add(new Table(rows));
            }
            else if (text.Length == 0 || Rule().IsMatch(text))
            {
                EndParagraph();
            }
            else if (HeadingLine().Match(text) is { Success: true } heading)
            {
                EndParagraph();
                blocks.Add(new Heading(heading.Groups[1].Length, Plain(heading.Groups[2].Value)));
            }
            else if (ImageLine().Match(text) is { Success: true } image)
            {
                EndParagraph();
                blocks.Add(new Image(Plain(image.Groups[1].Value), image.Groups[2].Value));
            }
            else if (ItemLine().Match(text) is { Success: true } item)
            {
                EndParagraph();
                if (blocks.LastOrDefault() is not Items) blocks.Add(new Items([]));
                ((Items)blocks[^1]).Texts.Add(Plain(item.Groups[1].Value));
            }
            else if (blocks.LastOrDefault() is Items list && paragraph.Count == 0 && i > 0 && lines[i - 1].Trim().Length > 0)
            {
                // A line below a list item with no empty line between them continues the item.
                list.Texts[^1] += " " + Plain(text);
            }
            else
            {
                paragraph.Add(text.StartsWith('>') ? text.TrimStart('>', ' ') : text);
            }
        }
        EndParagraph();
        return blocks;
    }

    /// <summary>The texts of the cells of one row of a table.</summary>
    private static string[] Cells(string row) => [.. row.Trim('|').Split('|').Select(cell => Plain(cell.Trim()))];

    /// <summary>The text with no Markdown marks: no emphasis, no code marks, and a link as its text.</summary>
    private static string Plain(string text)
    {
        text = Link().Replace(text, "$1");
        text = Strong().Replace(text, "$2");
        text = Emphasis().Replace(text, "$2");
        text = CodeSpan().Replace(text, "$1");
        return Escape().Replace(text, "$1").Trim();
    }

    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Quote(string text) => JsonSerializer.Serialize(text, Readable);

    /// <summary>A text of more than one line as one string for each line, thus the author can read and change the code.</summary>
    private static string QuoteLines(string text) => text.Contains('\n')
        ? "[\n" + string.Concat(text.Split('\n').Select(line => $"  {Quote(line)},\n")) + "].join(\"\\n\")"
        : Quote(text);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?$")]
    private static partial Regex TableRule();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NotWord();

    [GeneratedRegex(@"^(```+|~~~+)\s*([A-Za-z0-9#+_-]*)")]
    private static partial Regex Fence();

    [GeneratedRegex(@"^(#{1,6})\s+(.*?)\s*#*$")]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"^!\[([^\]]*)\]\(\s*<?([^)\s>]+)>?(\s+""[^""]*"")?\s*\)$")]
    private static partial Regex ImageLine();

    [GeneratedRegex(@"^(?:[-*+]|\d+[.)])\s+(?:\[[ xX]\]\s+)?(.*)$")]
    private static partial Regex ItemLine();

    [GeneratedRegex(@"^([-*_])(\s*\1){2,}$")]
    private static partial Regex Rule();

    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"(\*\*|__|~~)(.+?)\1")]
    private static partial Regex Strong();

    [GeneratedRegex(@"(?<![\w\\])(\*|_)(?!\s)(.+?)(?<!\s)\1(?!\w)")]
    private static partial Regex Emphasis();

    [GeneratedRegex(@"`([^`]+)`")]
    private static partial Regex CodeSpan();

    [GeneratedRegex(@"\\([\\`*_{}\[\]()#+\-.!>])")]
    private static partial Regex Escape();
}
