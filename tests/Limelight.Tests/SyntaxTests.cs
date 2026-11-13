using Limelight.Core;

namespace Limelight.Tests;

public class SyntaxTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-syntax").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Timeline Record(string body) => ScriptHost.Record(
        "presentation({ width: 600, height: 200, fps: 10 });\nscene('one', s => {\n" + body + "\ns.wait(1);\n});");

    private static byte[] Frame(Timeline timeline, double time = 0)
    {
        using var renderer = new FrameRenderer(timeline);
        return renderer.Render(time).ToArray();
    }

    /// <summary>The columns that hold a pixel of a color.</summary>
    private static (int Left, int Right) Columns(byte[] pixels, Func<(int R, int G, int B), bool> match)
    {
        var found = Enumerable.Range(0, 600).Where(x => Enumerable.Range(0, 200).Any(y =>
        {
            var i = (y * 600 + x) * 4;
            return match((pixels[i], pixels[i + 1], pixels[i + 2]));
        })).ToArray();
        return found.Length == 0 ? (-1, -1) : (found[0], found[^1]);
    }

    private static bool Red((int R, int G, int B) c) => c is { R: > 200, G: < 80, B: < 80 };
    private static bool Blue((int R, int G, int B) c) => c is { B: > 200, R: < 80, G: < 80 };
    private static bool White((int R, int G, int B) c) => c is { R: > 200, G: > 200, B: > 200 };

    /// <summary>The text of each span of a kind, by its color in the default theme.</summary>
    private static string[] Tokens(string code, string language, string kind) =>
        [.. Syntax.Spans(code, language).Where(span => span.Fill == Syntax.Theme[kind]).Select(span => code[span.Start..span.End])];

    [Fact]
    public void A_span_gives_a_part_of_a_text_its_own_color()
    {
        // In the monospace typeface at size 40, each character is 24 pixels wide.
        var pixels = Frame(Record("s.text('HHHHHHHHHH', { x: 60, y: 100, size: 40, mono: true, align: 'left', spans: [{ start: 2, end: 5, fill: '#ff0000' }, { start: 7, end: 10, fill: '#0000ff' }] });"));

        var red = Columns(pixels, Red);
        var blue = Columns(pixels, Blue);
        var white = Columns(pixels, White);
        Assert.InRange(red.Left, 108, 114);
        Assert.InRange(red.Right, 172, 180);
        Assert.InRange(blue.Left, 228, 234);
        Assert.InRange(blue.Right, 292, 300);
        Assert.InRange(white.Left, 60, 66);
    }

    [Fact]
    public void A_text_with_spans_has_the_same_place_as_a_text_with_no_spans()
    {
        const string text = "s.text('HHHH\\nHHHHHH', { x: 300, y: 100, size: 40, OPTIONS });";
        foreach (var align in (string[])["'left'", "'center'", "'right'"])
        {
            var plain = Columns(Frame(Record(text.Replace("OPTIONS", $"align: {align}"))), c => c.R > 128);
            var spans = Columns(Frame(Record(text.Replace("OPTIONS", $"align: {align}, spans: [{{ start: 1, end: 3, fill: '#ffff00' }}]"))), c => c.R > 128);
            Assert.InRange(spans.Left, plain.Left - 1, plain.Left + 1);
            Assert.InRange(spans.Right, plain.Right - 1, plain.Right + 1);
        }
    }

    [Fact]
    public void A_bold_span_is_heavier_than_the_other_text()
    {
        static long Ink(byte[] pixels) => Enumerable.Range(0, pixels.Length / 4).Sum(i => (long)pixels[i * 4]);
        var plain = Ink(Frame(Record("s.text('MMMMMMMM', { x: 300, y: 100, size: 50 });")));
        var bold = Ink(Frame(Record("s.text('MMMMMMMM', { x: 300, y: 100, size: 50, spans: [{ start: 0, end: 8, bold: true }] });")));

        Assert.True(bold > plain * 1.1);
    }

    [Fact]
    public void The_reveal_of_a_text_with_spans_shows_its_characters_from_the_first_one()
    {
        var timeline = Record("const t = s.text('HHHHHHHHHH', { x: 60, y: 100, size: 40, mono: true, align: 'left', reveal: 0, spans: [{ start: 5, end: 10, fill: '#ff0000' }] }); s.play(t.to({ reveal: 1 }, 1, 'linear'));");

        Assert.Equal(-1, Columns(Frame(timeline, 0.4), Red).Left);
        Assert.InRange(Columns(Frame(timeline, 0.4), White).Right, 148, 156);
        Assert.InRange(Columns(Frame(timeline, 0.8), Red).Right, 244, 252);
    }

    [Theory]
    [InlineData("s.text('abc', { spans: [{ start: 2, end: 9 }] });", "3 characters")]
    [InlineData("s.text('abcdef', { spans: [{ start: 0, end: 3 }, { start: 2, end: 4 }] });", "same character")]
    [InlineData("s.text('abc def', { width: 100, spans: [{ start: 0, end: 3 }] });", "width")]
    [InlineData("s.code('x', { language: 'cobol' });", "cobol")]
    [InlineData("s.code('x', { theme: { operator: '#ffffff' } });", "operator")]
    public void A_span_error_names_its_cause(string body, string expected)
    {
        var error = Assert.Throws<ScriptException>(() => Record(body));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void The_tokens_of_javascript_get_their_kinds()
    {
        const string code = """
            // A comment
            const total = add(40, 2.5) + "text" + `more`;
            class Scene extends Node { /* inside */ }
            """;

        Assert.Equal(["// A comment", "/* inside */"], Tokens(code, "js", "comment"));
        Assert.Equal(["const", "class", "extends"], Tokens(code, "js", "keyword"));
        Assert.Equal(["add"], Tokens(code, "js", "function"));
        Assert.Equal(["40", "2.5"], Tokens(code, "js", "number"));
        Assert.Equal(["\"text\"", "`more`"], Tokens(code, "js", "string"));
        Assert.Equal(["Scene", "Node"], Tokens(code, "js", "type"));
    }

    [Fact]
    public void A_keyword_in_a_string_or_in_a_comment_is_not_a_keyword()
    {
        const string code = "let a = \"return if\"; // const here";

        Assert.Equal(["let"], Tokens(code, "js", "keyword"));
    }

    [Fact]
    public void The_tokens_of_csharp_python_and_json_get_their_kinds()
    {
        Assert.Equal(["public", "static", "void", "var", "new"], Tokens("public static void Run() { var x = new List<int>(); }", "csharp", "keyword").Where(k => k != "int"));
        Assert.Equal(["$\"a {b}\"", "'c'"], Tokens("var s = $\"a {b}\" + 'c';", "cs", "string"));

        Assert.Equal(["def", "return", "None"], Tokens("def area(r):\n    return None  # no value", "python", "keyword"));
        Assert.Equal(["# no value"], Tokens("def area(r):\n    return None  # no value", "py", "comment"));
        Assert.Equal(["area"], Tokens("def area(r):\n    return None", "python", "function"));

        const string json = "{ \"name\": \"Limelight\", \"fps\": 30, \"live\": true }";
        Assert.Equal(["\"name\"", "\"fps\"", "\"live\""], Tokens(json, "json", "function"));
        Assert.Equal(["\"Limelight\""], Tokens(json, "json", "string"));
        Assert.Equal(["30"], Tokens(json, "json", "number"));
        Assert.Equal(["true"], Tokens(json, "json", "keyword"));
    }

    [Fact]
    public void A_code_node_is_in_the_monospace_typeface_at_the_left_with_the_colors_of_its_tokens()
    {
        var timeline = Record("s.code('const a = 1;\\nreturn a;', { x: 40, y: 100, size: 40 });");
        var node = timeline.Scenes[0].Nodes[0];

        Assert.True(node.Mono);
        Assert.Equal(TextAlign.Left, node.Align);
        Assert.Equal(1.5, node.LineHeight);
        Assert.Equal(["const", "1", "return"], node.Spans.Select(span => node.Text[span.Start..span.End]));

        // The keyword const is 5 characters of 24 pixels, in the keyword color.
        var keyword = Columns(Frame(timeline), c => c is { R: > 180, B: > 210, G: < 170 });
        Assert.InRange(keyword.Left, 40, 46);
        Assert.InRange(keyword.Right, 148, 180);
    }

    [Fact]
    public void A_theme_replaces_the_color_of_a_token_kind()
    {
        var timeline = Record("s.code('return 1;', { x: 40, y: 100, size: 40, theme: { keyword: '#ff0000' } });");

        Assert.Equal("#ff0000", timeline.Scenes[0].Nodes[0].Spans[0].Fill);
        Assert.InRange(Columns(Frame(timeline), Red).Left, 40, 46);
    }

    [Fact]
    public void A_code_node_has_line_boxes_and_goes_into_a_container()
    {
        var timeline = Record("""
            s.column({ x: 300, y: 100, padding: 10, align: 'start', background: { fill: '#202020' } }, c => {
              const code = c.code('let a = 1;\nlet b = 2;', { size: 30 });
              c.rect({ ...code.lineBox(1), fill: '#ff0000', opacity: 0.5 });
            });
            """);

        Assert.Equal(3, timeline.Scenes[0].Nodes.Count(n => n.Kind != NodeKind.Group));
        Assert.Empty(Checker.Check(ScriptHost.Record("presentation({ width: 1920, height: 1080 }); scene('one', s => { s.code('let a = 1;', { x: 100, y: 500, size: 40 }); s.wait(1); });")));
    }

    [Fact]
    public void A_bundle_keeps_the_spans()
    {
        var script = Record("s.code('const total = add(40, 2);\\n// done', { x: 20, y: 100, size: 30, language: 'ts' }); s.text('Bold part', { x: 300, y: 170, size: 30, spans: [{ start: 0, end: 4, bold: true, fill: '#ffb000' }] });");
        Bundle.Write(script, _folder);
        var bundle = Bundle.Read(_folder);

        Assert.Equal(script.Scenes[0].Nodes[0].Spans, bundle.Scenes[0].Nodes[0].Spans);
        Assert.True(Frame(bundle).AsSpan().SequenceEqual(Frame(script)));
    }
}
