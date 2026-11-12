using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class GapTests(MediaFolder media) : IClassFixture<MediaFolder>, IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-gap").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Header = "presentation({ width: 400, height: 200, fps: 10 });\n";

    private Timeline Record(string body) => ScriptHost.Record(Header + "scene('one', s => {\n" + body + "\n});", media.Path);

    private static byte[] Frame(Timeline timeline, double time = 0)
    {
        using var renderer = new FrameRenderer(timeline);
        return renderer.Render(time).ToArray();
    }

    private static (int R, int G, int B) Pixel(byte[] pixels, int x, int y) =>
        (pixels[(y * 400 + x) * 4], pixels[(y * 400 + x) * 4 + 1], pixels[(y * 400 + x) * 4 + 2]);

    private static bool Lit(byte[] pixels, int x, int y) => Pixel(pixels, x, y) is { R: > 128 } or { G: > 128 } or { B: > 128 };

    private static (int Left, int Right, int Top, int Bottom) Extent(byte[] pixels, Func<(int R, int G, int B), bool> match)
    {
        int left = 400, right = -1, top = 200, bottom = -1;
        for (var y = 0; y < 200; y++)
            for (var x = 0; x < 400; x++)
                if (match(Pixel(pixels, x, y)))
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
        return (left, right, top, bottom);
    }

    // ---- The lines and the reveal of a text node

    [Fact]
    public void The_box_of_a_line_covers_that_line_and_no_other_line()
    {
        var pixels = Frame(Record("""
            const text = s.text('HHHHHH\nHH\nHHHH', { x: 40, y: 100, size: 30, align: 'left', lineHeight: 1.5 });
            s.rect({ ...text.lineBox(1), fill: 'none', stroke: '#ff0000', strokeWidth: 1 });
            s.wait(1);
            """));

        var box = Extent(pixels, c => c is { R: > 200, G: < 80 });
        var ink = Extent(pixels, c => c.G > 200);

        // The second line is the middle one of three lines of 45 pixels each, and it holds two characters.
        Assert.InRange(box.Top, 76, 79);
        Assert.InRange(box.Bottom, 121, 124);
        Assert.InRange(box.Left, 39, 41);
        Assert.InRange(box.Right - box.Left, 38, 50);
        Assert.InRange(ink.Top, 40, 50);
        Assert.InRange(ink.Bottom, 150, 160);
    }

    [Fact]
    public void The_box_of_a_text_and_of_its_lines_follows_the_align()
    {
        var timeline = Record("""
            const left = s.text('HHHH', { x: 200, y: 50, size: 30, align: 'left' });
            const right = s.text('HHHH', { x: 200, y: 150, size: 30, align: 'right' });
            s.rect({ ...left.box(), fill: '#ff0000' });
            s.rect({ ...right.lineBox(0), fill: '#0000ff' });
            s.wait(1);
            """);
        var pixels = Frame(timeline);

        var red = Extent(pixels, c => c is { R: > 200, G: < 80 });
        var blue = Extent(pixels, c => c is { B: > 200, G: < 80 });
        Assert.InRange(red.Left, 199, 201);
        Assert.InRange(blue.Right, 198, 200);
        Assert.InRange(red.Right - red.Left, 75, 100);
    }

    [Fact]
    public void A_line_box_with_an_index_that_does_not_exist_gives_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.text('one\\ntwo').lineBox(2);"));
        Assert.Contains("2 lines", error.Message);

        error = Assert.Throws<ScriptException>(() => Record("s.rect().lineBox(0);"));
        Assert.Contains("text node", error.Message);
    }

    [Fact]
    public void The_reveal_shows_the_characters_of_a_text_from_the_first_one()
    {
        var timeline = Record("""
            const text = s.text('HHHHHHHH\nHHHHHHHH', { x: 40, y: 100, size: 30, mono: true, align: 'left', reveal: 0 });
            s.play(text.to({ reveal: 1 }, 1.6, 'linear'));
            """);

        static bool Any((int L, int R, int T, int B) e) => e.R >= 0;
        var none = Extent(Frame(timeline, 0), c => c.G > 128);
        var quarter = Extent(Frame(timeline, 0.4), c => c.G > 128);
        var most = Extent(Frame(timeline, 1.2), c => c.G > 128);
        var all = Extent(Frame(timeline, 1.6), c => c.G > 128);

        Assert.False(Any(none));
        // Four of sixteen characters show: half of the first line, and nothing of the second line.
        Assert.InRange(quarter.Right - quarter.Left, 60, 74);
        Assert.True(quarter.Bottom < 100);
        // Twelve characters show: the full first line and half of the second line.
        Assert.InRange(most.Right - most.Left, 132, 146);
        Assert.True(most.Bottom > 105);
        Assert.Equal(all.Right, most.Right);
    }

    [Fact]
    public void A_line_that_shows_in_part_keeps_the_position_of_the_full_line()
    {
        var full = Extent(Frame(Record("s.text('HHHHHHHH', { x: 200, y: 100, size: 30, mono: true }); s.wait(1);")), c => c.G > 128);
        var half = Extent(Frame(Record("s.text('HHHHHHHH', { x: 200, y: 100, size: 30, mono: true, reveal: 0.5 }); s.wait(1);")), c => c.G > 128);

        Assert.InRange(half.Left, full.Left - 1, full.Left + 1);
        Assert.InRange(half.Right, 190, 200);
    }

    [Fact]
    public void RevealFor_gives_the_reveal_that_shows_a_number_of_lines()
    {
        var timeline = Record("""
            const text = s.text('HHHH\nHHHHHHHH\nHHHH', { x: 40, y: 100, size: 30, align: 'left', reveal: 0 });
            s.play(text.to({ reveal: text.revealFor(2) }, 1));
            """);

        Assert.Equal(0.75, timeline.Scenes[0].Nodes[0].Value(Node.Reveal, 1), 6);
        Assert.True(Extent(Frame(timeline, 1), c => c.G > 128).Bottom < 125);
    }

    // ---- Animations that start together or one after the other

    [Fact]
    public void All_runs_its_animations_together_and_has_the_duration_of_the_longest_one()
    {
        var timeline = Record("const a = s.rect(), b = s.rect(); s.play(s.all(a.to({ x: 10 }, 1, 'linear'), b.to({ x: 10 }, 2, 'linear')));");

        Assert.Equal(5, timeline.Scenes[0].Nodes[0].Value(Node.X, 0.5), 6);
        Assert.Equal(2.5, timeline.Scenes[0].Nodes[1].Value(Node.X, 0.5), 6);
        Assert.Equal(2, timeline.Duration);
    }

    [Fact]
    public void Sequence_runs_its_animations_one_after_the_other()
    {
        var timeline = Record("const a = s.rect(), b = s.rect(); s.play(s.sequence(a.to({ x: 10 }, 1, 'linear'), b.to({ x: 10 }, 2, 'linear')));");

        Assert.Equal(10, timeline.Scenes[0].Nodes[0].Value(Node.X, 1), 6);
        Assert.Equal(0, timeline.Scenes[0].Nodes[1].Value(Node.X, 1), 6);
        Assert.Equal(5, timeline.Scenes[0].Nodes[1].Value(Node.X, 2), 6);
        Assert.Equal(3, timeline.Duration);
    }

    [Fact]
    public void A_list_in_a_stagger_is_one_step_whose_animations_start_together()
    {
        var timeline = Record("""
            const rows = [0, 1, 2].map(() => [s.ellipse({ opacity: 0 }), s.text('point', { opacity: 0 })]);
            s.stagger(0.3, ...rows.map(([dot, text]) => [dot.to({ opacity: 1 }, 0.2, 'linear'), text.to({ opacity: 1 }, 0.4, 'linear')]));
            """);
        var nodes = timeline.Scenes[0].Nodes;

        // The dot and the text of the second row start at 0.3 seconds, and those of the third row at 0.6 seconds.
        Assert.Equal((0.0, 0.0), (nodes[2].Value(Node.Opacity, 0.3), nodes[3].Value(Node.Opacity, 0.3)));
        Assert.Equal(0.5, nodes[2].Value(Node.Opacity, 0.4), 6);
        Assert.Equal(0.25, nodes[3].Value(Node.Opacity, 0.4), 6);
        Assert.Equal(0, nodes[4].Value(Node.Opacity, 0.6), 6);
        Assert.Equal(1.0, timeline.Duration, 6);
    }

    [Fact]
    public void All_and_sequence_join_with_a_delay_and_a_stagger()
    {
        var timeline = Record("""
            const a = s.rect(), b = s.rect(), c = s.rect();
            s.stagger(1, s.sequence(a.to({ x: 10 }, 1), b.to({ x: 10 }, 1)).delay(0.5), s.all(c.to({ x: 10 }, 1)));
            """);

        Assert.Equal(0, timeline.Scenes[0].Nodes[1].Value(Node.X, 1.5), 6);
        Assert.Equal(10, timeline.Scenes[0].Nodes[1].Value(Node.X, 2.5), 6);
        Assert.Equal(10, timeline.Scenes[0].Nodes[2].Value(Node.X, 2), 6);
        Assert.Equal(2.5, timeline.Duration, 6);
    }

    [Theory]
    [InlineData("s.play(s.all(1));", "all()")]
    [InlineData("s.play(s.sequence('x'));", "sequence()")]
    [InlineData("s.stagger(0.1, [1]);", "stagger()")]
    public void A_wrong_value_in_a_joined_animation_gives_an_error(string body, string expected)
    {
        var error = Assert.Throws<ScriptException>(() => Record(body));
        Assert.Contains(expected, error.Message);
    }

    // ---- Corners and an outline for an image, and an outline that changes its color

    [Fact]
    public void An_image_gets_round_corners_and_an_outline()
    {
        var pixels = Frame(Record("s.image('green.png', { x: 200, y: 100, width: 200, height: 100, radius: 30, stroke: '#ff0000', strokeWidth: 6 }); s.wait(1);"));

        Assert.Equal((0, 255, 0), Pixel(pixels, 200, 100));
        Assert.Equal((0, 0, 0), Pixel(pixels, 102, 52));
        Assert.True(Pixel(pixels, 100, 100) is { R: > 200, G: < 80 });
        Assert.True(Pixel(pixels, 200, 51) is { R: > 200, G: < 80 });
    }

    [Fact]
    public void A_video_gets_round_corners()
    {
        var pixels = Frame(Record("s.video('red-blue.mp4', { x: 200, y: 100, width: 200, height: 100, radius: 30 }); s.wait(1);"), 0.5);

        Assert.True(Pixel(pixels, 200, 100) is { R: > 200, B: < 80 });
        Assert.Equal((0, 0, 0), Pixel(pixels, 102, 52));
    }

    [Fact]
    public void An_animation_changes_the_color_of_an_outline()
    {
        var timeline = Record("const box = s.rect({ x: 200, y: 100, width: 200, height: 100, fill: 'none', stroke: '#ff0000', strokeWidth: 8 }); s.play(box.to({ stroke: '#0000ff' }, 1, 'linear'));");

        Assert.Equal((255, 0, 0), Pixel(Frame(timeline, 0), 100, 100));
        var (r, _, b) = Pixel(Frame(timeline, 0.5), 100, 100);
        Assert.InRange(r, 125, 130);
        Assert.InRange(b, 125, 130);
        Assert.Equal((0, 0, 255), Pixel(Frame(timeline, 1), 100, 100));
    }

    // ---- The anchor

    [Fact]
    public void A_bar_with_its_anchor_at_the_left_grows_to_the_right()
    {
        var timeline = Record("const bar = s.rect({ x: 50, y: 100, width: 20, height: 20, anchor: 'left' }); s.play(bar.to({ width: 300 }, 1, 'linear'));");

        var start = Extent(Frame(timeline, 0), c => c.G > 128);
        var end = Extent(Frame(timeline, 1), c => c.G > 128);

        Assert.Equal((50, 69), (start.Left, start.Right));
        Assert.Equal((50, 349), (end.Left, end.Right));
        Assert.Equal((90, 109), (end.Top, end.Bottom));
    }

    [Theory]
    [InlineData("top-left", 200, 249, 100, 139)]
    [InlineData("bottom-right", 150, 199, 60, 99)]
    [InlineData("top", 175, 224, 100, 139)]
    [InlineData("right", 150, 199, 80, 119)]
    [InlineData("center", 175, 224, 80, 119)]
    public void The_anchor_is_the_point_of_the_node_at_its_position(string anchor, int left, int right, int top, int bottom)
    {
        var pixels = Frame(Record($"s.rect({{ x: 200, y: 100, width: 50, height: 40, anchor: '{anchor}' }}); s.wait(1);"));

        Assert.Equal((left, right, top, bottom), Extent(pixels, c => c.G > 128));
    }

    [Fact]
    public void The_scale_of_a_node_uses_its_anchor()
    {
        var pixels = Frame(Record("s.rect({ x: 50, y: 50, width: 50, height: 40, anchor: 'top-left', scale: 2 }); s.wait(1);"));

        Assert.Equal((50, 149, 50, 129), Extent(pixels, c => c.G > 128));
    }

    [Fact]
    public void An_anchor_that_does_not_exist_gives_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.rect({ anchor: 'middle' });"));
        Assert.Contains("middle", error.Message);
    }

    // ---- A line with more than two points

    [Fact]
    public void A_line_goes_through_each_of_its_points()
    {
        var pixels = Frame(Record("s.line({ points: [[50, 50], [200, 50], [200, 150], [350, 150]], thickness: 8 }); s.wait(1);"));

        Assert.True(Lit(pixels, 120, 50));
        Assert.True(Lit(pixels, 200, 100));
        Assert.True(Lit(pixels, 280, 150));
        Assert.False(Lit(pixels, 120, 100));
        Assert.False(Lit(pixels, 280, 100));
    }

    [Fact]
    public void The_progress_of_a_line_with_corners_follows_its_full_length()
    {
        // The three parts have lengths of 150, 100 and 150 pixels.
        var timeline = Record("const l = s.line({ points: [[50, 50], [200, 50], [200, 150], [350, 150]], thickness: 8, progress: 0 }); s.play(l.to({ progress: 1 }, 4, 'linear'));");

        var early = Frame(timeline, 1);
        Assert.True(Lit(early, 120, 50));
        Assert.False(Lit(early, 200, 80));

        var middle = Frame(timeline, 2);
        Assert.True(Lit(middle, 200, 80));
        Assert.False(Lit(middle, 200, 120));
        Assert.False(Lit(middle, 250, 150));

        var late = Frame(timeline, 3.5);
        Assert.True(Lit(late, 280, 150));
        Assert.False(Lit(late, 330, 150));
    }

    [Fact]
    public void The_arrow_head_of_a_line_with_corners_points_along_its_last_part()
    {
        var pixels = Frame(Record("s.line({ points: [[50, 50], [200, 50], [200, 170]], thickness: 8, arrow: true }); s.wait(1);"));

        int Width(int y) => Enumerable.Range(0, 400).Count(x => Lit(pixels, x, y));
        Assert.InRange(Width(100), 7, 9);
        Assert.InRange(Width(142), 24, 33);
        Assert.InRange(Width(167), 1, 8);
        Assert.Equal(0, Width(173));
    }

    [Theory]
    [InlineData("s.line({ points: [[0, 0]] });", "two points")]
    [InlineData("s.line({ points: [[0, 0], [1]] });", "two numbers")]
    public void A_wrong_list_of_points_gives_an_error(string body, string expected)
    {
        var error = Assert.Throws<ScriptException>(() => Record(body));
        Assert.Contains(expected, error.Message);
    }

    // ---- The bundle and the inspect output

    [Fact]
    public void A_bundle_keeps_the_new_options()
    {
        var script = Record("""
            const text = s.text('one\ntwo', { x: 40, y: 60, size: 30, align: 'left', reveal: 0 });
            const bar = s.rect({ x: 40, y: 120, width: 10, height: 16, anchor: 'left', fill: 'none', stroke: '#ff0000' });
            const path = s.line({ points: [[220, 40], [300, 40], [300, 160]], thickness: 6, arrow: true, progress: 0 });
            s.image('green.png', { x: 350, y: 150, width: 60, radius: 12, stroke: '#ffffff', strokeWidth: 2, anchor: 'bottom-right' });
            s.play(s.all(text.to({ reveal: 1 }, 1), bar.to({ width: 150, stroke: '#00ff00' }, 1), path.to({ progress: 1 }, 1)));
            """);
        Bundle.Write(script, _folder);
        var bundle = Bundle.Read(_folder);

        foreach (var time in (double[])[0, 0.3, 0.7, 1])
            Assert.True(Frame(bundle, time).AsSpan().SequenceEqual(Frame(script, time)), $"The frame at {time} is different.");
        Assert.True(Lit(Frame(script, 1), 300, 120));
    }

    [Fact]
    public void The_inspect_output_gives_the_new_values()
    {
        var timeline = Record("""
            const text = s.text('one\ntwo', { reveal: 0 });
            const box = s.rect({ anchor: 'left', stroke: '#ff0000' });
            s.line({ points: [[0, 0], [10, 0], [10, 20]] });
            s.play(text.to({ reveal: 1 }, 1, 'linear'), box.to({ stroke: '#0000ff' }, 1, 'linear'));
            """);

        var nodes = JsonDocument.Parse(Manifest.StateJson(timeline, 0.5)).RootElement.GetProperty("nodes");
        Assert.Equal(0.5, nodes[0].GetProperty("reveal").GetDouble(), 6);
        Assert.Equal("-1,0", nodes[1].GetProperty("anchor").GetString());
        Assert.Equal("#800080", nodes[1].GetProperty("stroke").GetString());
        Assert.Equal(3, nodes[2].GetProperty("points").GetInt32());
        Assert.Equal((10.0, 20.0), (nodes[2].GetProperty("x2").GetDouble(), nodes[2].GetProperty("y2").GetDouble()));
    }
}
