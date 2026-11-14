using Limelight.Core;

namespace Limelight.Tests;

public class RichTextTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-rich").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Timeline Record(string call) =>
        ScriptHost.Record($"presentation({{ width: 800, height: 400, fps: 10, background: '#000000' }});\nscene('a', s => {{ {call}; s.wait(1); }});");

    private static Node Text(string call) => Record(call).Scenes[0].Nodes[0];

    [Fact]
    public void A_text_with_no_mark_has_no_span()
    {
        var (text, spans) = RichText.Parse("2 * 3 = 6, and a [note] (#1)");

        Assert.Equal("2 * 3 = 6, and a [note] (#1)", text);
        Assert.Empty(spans);
    }

    [Fact]
    public void The_marks_are_bold_code_and_color()
    {
        var (text, spans) = RichText.Parse("A **bold** word, `code` and [green](#b7f04a).");

        Assert.Equal("A bold word, code and green.", text);
        Assert.Equal([new TextSpan(2, 6, null, true), new TextSpan(13, 17, null, false, true), new TextSpan(22, 27, "#b7f04a")], spans);
    }

    [Fact]
    public void A_mark_can_be_in_a_mark_and_the_text_of_a_code_mark_stays_as_it_is()
    {
        var (text, spans) = RichText.Parse("**all [red](#f00) bold** and `a ** b`");

        Assert.Equal("all red bold and a ** b", text);
        Assert.Equal([new TextSpan(0, 4, null, true), new TextSpan(4, 7, "#f00", true), new TextSpan(7, 12, null, true), new TextSpan(17, 23, null, false, true)], spans);
    }

    [Fact]
    public void A_backslash_makes_a_mark_a_normal_character_and_a_mark_with_no_end_stays()
    {
        Assert.Equal(("**not bold** and `code", 0), (RichText.Parse(@"\*\*not bold\*\* and \`code").Text, RichText.Parse(@"\*\*not bold\*\* and \`code").Spans.Count));
        Assert.Equal("an **open mark and an `open code", RichText.Parse("an **open mark and an `open code").Text);
        Assert.Equal("[words](#nothex)", RichText.Parse("[words](#nothex)").Text);
    }

    [Fact]
    public void A_text_node_reads_the_marks_and_keeps_the_usual_typeface()
    {
        var node = Text("s.text('A **bold** word', { x: 400, y: 200 })");

        Assert.Equal(("A bold word", false), (node.Text, node.Mono));
        Assert.Equal([new TextSpan(2, 6, null, true)], node.Spans);
    }

    [Fact]
    public void A_text_with_the_rich_option_off_a_text_in_the_code_typeface_and_a_code_node_keep_their_marks()
    {
        Assert.Equal("A **bold** word", Text("s.text('A **bold** word', { rich: false })").Text);
        Assert.Equal("a ** b ** c", Text("s.text('a ** b ** c', { mono: true })").Text);
        Assert.Equal("const a = `x ** y`;", Text("s.code('const a = `x ** y`;')").Text);
    }

    [Fact]
    public void A_color_mark_with_a_text_that_is_not_a_color_is_not_a_mark()
    {
        Assert.Equal("[x](#12)", Text("s.text('[x](#12)')").Text);
        Assert.Empty(Text("s.text('[x](#12)')").Spans);
    }

    [Fact]
    public void A_rich_text_with_a_width_keeps_each_mark_at_its_words_after_a_new_line()
    {
        // The text has two lines. The red word is the last word, thus it is on the second line.
        var timeline = Record("s.text('one two three four five six [seven](#ff0000)', { x: 400, y: 200, size: 60, width: 520, fill: '#ffffff' })");
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(0.5).ToArray();
        bool Red(int x, int y) => pixels[(y * 800 + x) * 4] > 200 && pixels[(y * 800 + x) * 4 + 1] < 60;
        var red = Enumerable.Range(0, 800 * 400).Where(i => Red(i % 800, i / 800)).Select(i => i / 800).ToArray();

        Assert.NotEmpty(red);
        Assert.All(red, y => Assert.True(y > 200, $"A red pixel is at the line {y}."));
        Assert.Equal("one two three four five six seven", timeline.Scenes[0].Nodes[0].Text);
    }

    [Fact]
    public void A_bold_part_makes_a_centered_line_wider_and_the_line_stays_centered()
    {
        (int Left, int Right) Edges(string text)
        {
            using var frames = new FrameRenderer(Record($"s.text('{text}', {{ x: 400, y: 200, size: 60 }})"));
            var pixels = frames.Render(0.5).ToArray();
            var columns = Enumerable.Range(0, 800).Where(x => Enumerable.Range(0, 400).Any(y => pixels[(y * 800 + x) * 4] > 100)).ToArray();
            return (columns.Min(), columns.Max());
        }
        var (plain, bold) = (Edges("wwwwwwwwww"), Edges("**wwwwwwwwww**"));

        Assert.True(bold.Right - bold.Left > plain.Right - plain.Left + 10);
        Assert.Equal(800, bold.Left + bold.Right, 4.0);
    }

    [Fact]
    public void A_bundle_keeps_the_spans_of_a_rich_text()
    {
        var timeline = Record("s.text('A **bold** word and `code`', { x: 400, y: 200, size: 50 })");
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(timeline, file);
        var read = Bundle.Read(file);
        using var first = new FrameRenderer(timeline);
        using var second = new FrameRenderer(read);

        Assert.Equal(timeline.Scenes[0].Nodes[0].Spans, read.Scenes[0].Nodes[0].Spans);
        Assert.Equal(first.Render(0.5).ToArray(), second.Render(0.5).ToArray());
    }
}
