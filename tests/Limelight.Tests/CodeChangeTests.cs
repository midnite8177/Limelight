using Limelight.Core;

namespace Limelight.Tests;

public class CodeChangeTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-codechange").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Timeline Record(string body) => ScriptHost.Record(
        "presentation({ width: 600, height: 300, fps: 10 });\nscene('one', s => {\n" + body + "\n});");

    private static byte[] Frame(Timeline timeline, double time)
    {
        using var renderer = new FrameRenderer(timeline);
        return renderer.Render(time).ToArray();
    }

    /// <summary>The rows of the frame, as groups of pixel rows, that hold a bright pixel.</summary>
    private static List<(int Top, int Bottom)> Rows(byte[] pixels)
    {
        var rows = new List<(int, int)>();
        var start = -1;
        for (var y = 0; y <= 300; y++)
        {
            var bright = y < 300 && Enumerable.Range(0, 600).Any(x => pixels[(y * 600 + x) * 4 + 1] > 150);
            if (bright && start < 0) start = y;
            if (!bright && start >= 0)
            {
                rows.Add((start, y - 1));
                start = -1;
            }
        }
        return rows;
    }

    private const string Change = """
        const before = 'let a = 1;\nlet b = 2;\nlet c = 3;';
        const after = 'let a = 1;\nlet x = 9;\nlet y = 8;\nlet c = 3;';
        const code = s.codeChange([before, after], { x: 40, y: 150, size: 30, lineHeight: 1.5, mark: 'none' });
        s.wait(1);
        s.play(code.next(1));
        s.wait(1);
        """;

    private static Node[] Lines(Timeline timeline) => [.. timeline.Scenes[0].Nodes.Where(n => n.Kind == NodeKind.Text)];

    [Fact]
    public void The_first_version_shows_one_line_for_each_line_of_the_code_around_the_position()
    {
        var timeline = Record(Change);

        // Three lines of 45 pixels each, centered on y = 150.
        Assert.Equal(["let a = 1;", "let b = 2;", "let c = 3;"], Lines(timeline).Take(3).Select(n => n.Text));
        Assert.Equal([-45.0, 0.0, 45.0], Lines(timeline).Take(3).Select(n => n.Value(Node.Y, 0)));
        Assert.Equal(3, Rows(Frame(timeline, 0.5)).Count);
    }

    [Fact]
    public void A_line_that_is_in_the_two_versions_moves_to_its_new_place()
    {
        var lines = Lines(Record(Change));

        // The line "let a" stays. The line "let c" goes from the third row to the fourth row.
        Assert.Equal(-45, lines[0].Value(Node.Y, 2));
        Assert.Equal(45, lines[2].Value(Node.Y, 1));
        Assert.InRange(lines[2].Value(Node.Y, 1.5), 60, 75);
        Assert.Equal(90, lines[2].Value(Node.Y, 2));
        Assert.Equal(1, lines[2].Value(Node.Opacity, 2));
    }

    [Fact]
    public void A_line_that_is_not_in_the_next_version_fades_out_and_the_new_lines_fade_in()
    {
        var lines = Lines(Record(Change));

        Assert.Equal("let b = 2;", lines[1].Text);
        Assert.Equal(1, lines[1].Value(Node.Opacity, 1));
        Assert.Equal(0, lines[1].Value(Node.Opacity, 1.5), 6);

        Assert.Equal(["let x = 9;", "let y = 8;"], lines.Skip(3).Select(n => n.Text));
        Assert.Equal([0.0, 45.0], lines.Skip(3).Select(n => n.Value(Node.Y, 0)));
        Assert.All(lines.Skip(3), line => Assert.Equal(0, line.Value(Node.Opacity, 1.5), 6));
        Assert.All(lines.Skip(3), line => Assert.Equal(1, line.Value(Node.Opacity, 2), 6));
    }

    [Fact]
    public void The_frame_shows_the_lines_of_the_next_version_after_the_change()
    {
        var timeline = Record(Change);

        var rows = Rows(Frame(timeline, 2.5));
        Assert.Equal(4, rows.Count);
        Assert.InRange(rows[0].Top, 88, 100);
        Assert.InRange(rows[3].Bottom, 240, 258);
    }

    [Fact]
    public void A_new_line_has_a_mark_behind_it_that_goes_away_at_the_next_change()
    {
        var timeline = Record("""
            const code = s.codeChange(['a();', 'a();\nb();', 'a();\nb();\nc();'], { x: 40, y: 150, size: 30, mark: '#ff0000' });
            s.play(code.next(1));
            s.wait(1);
            s.play(code.next(1));
            s.wait(1);
            """);
        var marks = timeline.Scenes[0].Nodes.Where(n => n.Kind == NodeKind.Rect).ToArray();

        Assert.Equal(2, marks.Length);
        Assert.Equal((0.0, 1.0), (marks[0].Value(Node.Opacity, 0.4), marks[0].Value(Node.Opacity, 1.5)));
        Assert.Equal(0, marks[0].Value(Node.Opacity, 2.6), 6);
        Assert.Equal(1, marks[1].Value(Node.Opacity, 3.5));

        // The mark of the line "b();" is red behind that line, at the second row. The mark is a little wider than
        // the widest line, which has four characters of 18 pixels from x = 40.
        var pixels = Frame(timeline, 1.5);
        var i = (int)(150 - 22.5 + 1.5 * 45) * 600 * 4 + 118 * 4;
        Assert.True(pixels[i] > 200 && pixels[i + 1] < 60);
    }

    [Fact]
    public void Each_line_has_the_syntax_colors_of_its_place_in_the_full_code()
    {
        var timeline = Record("s.codeChange(['/* a comment\\nof two lines */\\nreturn 1;', 'return 2;'], { x: 40, y: 150, size: 30 }); s.wait(1);");
        var lines = Lines(timeline);

        // The second line is inside the comment, thus all of it has the comment color.
        Assert.Equal([new TextSpan(0, 15, Syntax.Theme["comment"])], lines[1].Spans);
        Assert.Equal("return", lines[2].Text[lines[2].Spans[0].Start..lines[2].Spans[0].End]);
    }

    [Theory]
    [InlineData("s.codeChange(['only one']);", "two versions")]
    [InlineData("const c = s.codeChange(['a', 'b']); c.next(); c.next();", "no more versions")]
    [InlineData("s.codeChange(['a', 'b'], { language: 'cobol' });", "cobol")]
    public void A_code_change_error_names_its_cause(string body, string expected)
    {
        var error = Assert.Throws<ScriptException>(() => Record(body));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void A_code_change_is_a_group_that_an_animation_moves()
    {
        var timeline = Record("const code = s.codeChange(['a();', 'b();'], { x: 40, y: 150, size: 30 }); s.play(code.to({ x: 240 }, 1, 'linear'));");

        Assert.Equal(140, timeline.Scenes[0].Nodes[0].Value(Node.X, 0.5), 6);
    }

    [Fact]
    public void A_bundle_gives_the_same_frames_of_a_code_change()
    {
        var script = Record(Change.Replace("mark: 'none'", "mark: '#2c4a2c'"));
        Bundle.Write(script, _folder);
        var bundle = Bundle.Read(_folder);

        foreach (var time in (double[])[0.5, 1.3, 1.7, 2.5])
            Assert.True(Frame(bundle, time).AsSpan().SequenceEqual(Frame(script, time)), $"The frame at {time} is different.");
    }
}
