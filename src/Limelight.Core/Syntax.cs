using System.Text.RegularExpressions;

namespace Limelight.Core;

/// <summary>A part of a text node with its own color or weight. The start and the end are positions in the text.</summary>
public sealed record TextSpan(int Start, int End, string? Fill = null, bool Bold = false, bool Mono = false);

/// <summary>Gives the parts of a code text their syntax colors.</summary>
public static class Syntax
{
    /// <summary>The default color of each kind of token, for a dark background.</summary>
    public static readonly IReadOnlyDictionary<string, string> Theme = new Dictionary<string, string>
    {
        ["keyword"] = "#c792ea",
        ["string"] = "#c3e88d",
        ["number"] = "#f78c6c",
        ["comment"] = "#7f89a8",
        ["function"] = "#82aaff",
        ["type"] = "#ffcb6b",
    };

    private sealed record Language(Regex Tokens, HashSet<string> Keywords);

    private const string Number = @"(?<number>\b\d[\d_]*(\.\d+)?([eE][+-]?\d+)?\b|\b0x[0-9a-fA-F]+\b)";
    private const string Word = @"(?<word>[A-Za-z_$][\w$]*)";

    private static readonly Dictionary<string, Language> Languages = new()
    {
        ["js"] = new(
            new Regex(@"(?<comment>//[^\n]*|/\*[\s\S]*?\*/)|(?<string>""(\\.|[^""\\\n])*""|'(\\.|[^'\\\n])*'|`(\\.|[^`\\])*`)|" + Number + "|" + Word, RegexOptions.Compiled),
            Words("async await break case catch class const continue default delete do else export extends false finally for from function if import in instanceof let new null of return static super switch this throw true try typeof undefined var void while yield interface type enum implements readonly declare")),
        ["csharp"] = new(
            new Regex(@"(?<comment>//[^\n]*|/\*[\s\S]*?\*/)|(?<string>[$@]*""(\\.|""""|[^""\\\n])*""|'(\\.|[^'\\\n])')|" + Number + "|" + Word, RegexOptions.Compiled),
            Words("abstract as async await base bool break byte case catch char class const continue decimal default do double else enum false finally float for foreach if in init int interface internal is long namespace new null object out override params private protected public readonly record ref required return sealed short static string struct switch this throw true try typeof using var virtual void while with yield get set")),
        ["python"] = new(
            new Regex(@"(?<comment>#[^\n]*)|(?<string>""""""[\s\S]*?""""""|'''[\s\S]*?'''|[fr]?""(\\.|[^""\\\n])*""|[fr]?'(\\.|[^'\\\n])*')|" + Number + "|" + Word, RegexOptions.Compiled),
            Words("and as assert async await break class continue def del elif else except False finally for from global if import in is lambda None nonlocal not or pass raise return True try while with yield self")),
        ["json"] = new(
            new Regex(@"(?<property>""(\\.|[^""\\\n])*""(?=\s*:))|(?<string>""(\\.|[^""\\\n])*"")|" + Number + "|" + Word, RegexOptions.Compiled),
            Words("true false null")),
    };

    static Syntax()
    {
        Languages["ts"] = Languages["js"];
        Languages["javascript"] = Languages["js"];
        Languages["typescript"] = Languages["js"];
        Languages["cs"] = Languages["csharp"];
        Languages["py"] = Languages["python"];
        // Text with no syntax colors, for a language that Limelight does not know.
        Languages["text"] = new(new Regex("(?!)", RegexOptions.Compiled), []);
    }

    public static IEnumerable<string> Names => Languages.Keys;

    /// <summary>The spans of a code text for a language, with the colors of a theme.</summary>
    /// <param name="code">The code.</param>
    /// <param name="language">The name of the language.</param>
    /// <param name="theme">The color of each kind of token. A kind that is not there has the default color.</param>
    public static IReadOnlyList<TextSpan> Spans(string code, string language, IReadOnlyDictionary<string, string>? theme = null)
    {
        if (!Languages.TryGetValue(language, out var rules))
            throw new ScriptException($"Limelight has no syntax colors for the language \"{language}\". Use {string.Join(", ", Languages.Keys.Order())}.");
        string Color(string kind) => theme is not null && theme.TryGetValue(kind, out var color) ? color : Theme[kind];

        var spans = new List<TextSpan>();
        foreach (Match match in rules.Tokens.Matches(code))
        {
            var kind = match.Groups["comment"].Success ? "comment"
                : match.Groups["string"].Success ? "string"
                : match.Groups["property"].Success ? "function"
                : match.Groups["number"].Success ? "number"
                : Classify(match.Value, code, match.Index + match.Length, rules.Keywords);
            if (kind is not null) spans.Add(new TextSpan(match.Index, match.Index + match.Length, Color(kind)));
        }
        return spans;
    }

    /// <summary>The kind of a word: a keyword, a function that the code calls, a type, or null for a plain name.</summary>
    private static string? Classify(string word, string code, int after, HashSet<string> keywords)
    {
        if (keywords.Contains(word)) return "keyword";
        while (after < code.Length && code[after] == ' ') after++;
        if (after < code.Length && code[after] == '(') return "function";
        return char.IsUpper(word[0]) ? "type" : null;
    }

    private static HashSet<string> Words(string list) => [.. list.Split(' ')];
}
