using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class ShapeTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-shape").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Timeline Record(string body) => ScriptHost.Record(
        "presentation({ width: 400, height: 200, fps: 10 });\nscene('one', s => {\n" + body + "\ns.wait(2);\n});");

    private static byte[] Frame(Timeline timeline, double time = 0)
    {
        using var renderer = new FrameRenderer(timeline);
        return renderer.Render(time).ToArray();
    }

    private static (int R, int G, int B) Pixel(byte[] pixels, int x, int y) =>
        (pixels[(y * 400 + x) * 4], pixels[(y * 400 + x) * 4 + 1], pixels[(y * 400 + x) * 4 + 2]);

    private static bool Lit(byte[] pixels, int x, int y) => Pixel(pixels, x, y) is { R: > 128 } or { G: > 128 } or { B: > 128 };

    private static (int Left, int Right) Columns(byte[] pixels)
    {
        var lit = Enumerable.Range(0, 400).Where(x => Enumerable.Range(0, 200).Any(y => Lit(pixels, x, y))).ToArray();
        return lit.Length == 0 ? (-1, -1) : (lit[0], lit[^1]);
    }

    [Fact]
    public void A_radius_makes_the_corners_of_a_rectangle_round()
    {
        var square = Frame(Record("s.rect({ x: 200, y: 100, width: 200, height: 100 });"));
        var round = Frame(Record("s.rect({ x: 200, y: 100, width: 200, height: 100, radius: 30 });"));

        Assert.True(Lit(square, 102, 52));
        Assert.False(Lit(round, 102, 52));
        Assert.True(Lit(round, 200, 52));
        Assert.True(Lit(round, 102, 100));
    }

    [Fact]
    public void A_stroke_gives_an_outline_and_a_fill_of_none_leaves_the_inside_empty()
    {
        var pixels = Frame(Record("s.rect({ x: 200, y: 100, width: 200, height: 100, fill: 'none', stroke: '#00ff00', strokeWidth: 6 });"));

        Assert.Equal((0, 255, 0), Pixel(pixels, 100, 100));
        Assert.Equal((0, 255, 0), Pixel(pixels, 200, 50));
        Assert.Equal((0, 0, 0), Pixel(pixels, 200, 100));
    }

    [Fact]
    public void A_fill_and_a_stroke_show_together()
    {
        var pixels = Frame(Record("s.ellipse({ x: 200, y: 100, width: 160, height: 160, fill: '#ff0000', stroke: '#0000ff', strokeWidth: 8 });"));

        Assert.Equal((255, 0, 0), Pixel(pixels, 200, 100));
        Assert.Equal((0, 0, 255), Pixel(pixels, 200, 21));
    }

    [Fact]
    public void An_animation_changes_the_width_and_the_height()
    {
        var timeline = Record("const bar = s.rect({ x: 200, y: 100, width: 40, height: 20 }); s.play(bar.to({ width: 240, height: 100 }, 1, 'linear'));");

        var start = Columns(Frame(timeline, 0));
        var middle = Columns(Frame(timeline, 0.5));
        var end = Columns(Frame(timeline, 1));

        Assert.InRange(start.Right - start.Left, 38, 40);
        Assert.InRange(middle.Right - middle.Left, 138, 140);
        Assert.InRange(end.Right - end.Left, 238, 240);
        Assert.True(Lit(Frame(timeline, 1), 200, 55));
        Assert.False(Lit(Frame(timeline, 0), 200, 55));
    }

    [Fact]
    public void An_animation_changes_the_fill_color()
    {
        var timeline = Record("const box = s.rect({ x: 200, y: 100, fill: '#ff0000' }); s.play(box.to({ fill: '#0000ff' }, 1, 'linear'));");

        Assert.Equal((255, 0, 0), Pixel(Frame(timeline, 0), 200, 100));
        var (r, _, b) = Pixel(Frame(timeline, 0.5), 200, 100);
        Assert.InRange(r, 125, 130);
        Assert.InRange(b, 125, 130);
        Assert.Equal((0, 0, 255), Pixel(Frame(timeline, 1), 200, 100));
    }

    [Fact]
    public void The_color_of_text_changes_also()
    {
        var timeline = Record("const t = s.text('MMMM', { x: 200, y: 100, size: 80, bold: true }); s.play(t.to({ fill: '#00ff00' }, 1));");

        var pixels = Frame(timeline, 1);
        var colors = Enumerable.Range(60, 280).Select(x => Pixel(pixels, x, 100)).Where(c => c.G > 200).ToArray();
        Assert.NotEmpty(colors);
        Assert.All(colors, c => Assert.True(c.R < 40 && c.B < 40));
    }

    [Fact]
    public void A_line_goes_from_its_start_to_its_end()
    {
        var pixels = Frame(Record("s.line({ x1: 50, y1: 100, x2: 350, y2: 100, thickness: 10, fill: '#ffff00' });"));

        Assert.Equal((255, 255, 0), Pixel(pixels, 60, 100));
        Assert.Equal((255, 255, 0), Pixel(pixels, 340, 100));
        Assert.Equal((255, 255, 0), Pixel(pixels, 200, 103));
        Assert.False(Lit(pixels, 200, 108));
        Assert.False(Lit(pixels, 30, 100));
    }

    [Fact]
    public void The_progress_of_a_line_makes_it_grow_from_its_start()
    {
        var timeline = Record("const l = s.line({ x1: 50, y1: 100, x2: 350, y2: 100, thickness: 10, progress: 0 }); s.play(l.to({ progress: 1 }, 1, 'linear'));");

        Assert.Equal((-1, -1), Columns(Frame(timeline, 0)));
        var half = Columns(Frame(timeline, 0.5));
        Assert.InRange(half.Left, 44, 50);
        Assert.InRange(half.Right, 198, 206);
        Assert.InRange(Columns(Frame(timeline, 1)).Right, 348, 356);
    }

    [Fact]
    public void An_arrow_has_a_head_that_is_wider_than_the_line_and_ends_at_the_end_of_the_line()
    {
        var pixels = Frame(Record("s.line({ x1: 50, y1: 100, x2: 350, y2: 100, thickness: 10, arrow: true });"));

        int Height(int x) => Enumerable.Range(0, 200).Count(y => Lit(pixels, x, y));
        Assert.InRange(Height(200), 9, 11);
        Assert.InRange(Height(315), 30, 41);
        Assert.InRange(Height(346), 1, 8);
        Assert.Equal(0, Height(353));
    }

    [Fact]
    public void A_diagonal_line_and_its_arrow_point_to_the_end()
    {
        var pixels = Frame(Record("s.line({ x1: 100, y1: 40, x2: 300, y2: 160, thickness: 8, arrow: true });"));

        Assert.True(Lit(pixels, 200, 100));
        Assert.True(Lit(pixels, 296, 157));
        Assert.False(Lit(pixels, 310, 166));
        Assert.False(Lit(pixels, 300, 60));
    }

    [Theory]
    [InlineData("s.rect({ fill: 'purple-ish' });", "purple-ish")]
    [InlineData("s.rect({ stroke: 'zz' });", "zz")]
    [InlineData("s.play(s.rect().to({ fill: 'nope' }, 1));", "nope")]
    [InlineData("s.play(s.rect().to({ fillRed: 10 }, 1));", "fillRed")]
    public void A_color_that_is_not_valid_gives_an_error_when_the_script_runs(string body, string expected)
    {
        var error = Assert.Throws<ScriptException>(() => Record(body));
        Assert.Contains(expected, error.Message);
    }

    [Theory]
    [InlineData("s.text('x').to({ width: 100 }, 1)", "width")]
    [InlineData("s.text('x').to({ progress: 1 }, 1)", "progress")]
    [InlineData("s.rect().to({ reveal: 1 }, 1)", "reveal")]
    [InlineData("s.line().to({ width: 100 }, 1)", "width")]
    [InlineData("s.group().to({ fill: '#ff0000' }, 1)", "fill")]
    [InlineData("s.text('x').to({ stroke: '#ff0000' }, 1)", "stroke")]
    public void An_animation_of_a_property_that_the_kind_of_the_node_does_not_have_gives_an_error(string animation, string property)
    {
        var error = Assert.Throws<ScriptException>(() => Record($"s.play({animation});"));

        Assert.Contains($"\"{property}\"", error.Message);
        Assert.Contains("cannot change with time", error.Message);
    }

    [Fact]
    public void A_node_has_only_the_properties_of_its_kind()
    {
        var nodes = Record("s.text('x'); s.rect(); s.line(); s.group();").Scenes[0].Nodes;

        Assert.Contains(Node.Reveal, nodes[0].Tracks.Keys);
        Assert.DoesNotContain(Node.WidthTrack, nodes[0].Tracks.Keys);
        Assert.Contains(Node.WidthTrack, nodes[1].Tracks.Keys);
        Assert.DoesNotContain(Node.Reveal, nodes[1].Tracks.Keys);
        Assert.Contains(Node.Progress, nodes[2].Tracks.Keys);
        Assert.DoesNotContain(Node.FillRed, nodes[3].Tracks.Keys);
        Assert.Equal(10, nodes[3].Tracks.Count);
    }

    [Fact]
    public void The_inspect_output_gives_the_current_size_and_color_and_the_ends_of_a_line()
    {
        var timeline = Record("""
            const box = s.rect({ x: 200, y: 100, width: 40, fill: '#ff0000', radius: 8, stroke: '#ffffff' });
            s.line({ x1: 10, y1: 20, x2: 110, y2: 70, arrow: true });
            s.play(box.to({ width: 240, fill: '#0000ff' }, 1, 'linear'));
            """);

        var nodes = JsonDocument.Parse(Manifest.StateJson(timeline, 0.5)).RootElement.GetProperty("nodes");
        Assert.Equal(140, nodes[0].GetProperty("width").GetDouble(), 3);
        Assert.Equal("#800080", nodes[0].GetProperty("fill").GetString());
        Assert.Equal(8, nodes[0].GetProperty("radius").GetDouble());
        Assert.Equal((10.0, 20.0, 110.0, 70.0), (nodes[1].GetProperty("x").GetDouble(), nodes[1].GetProperty("y").GetDouble(), nodes[1].GetProperty("x2").GetDouble(), nodes[1].GetProperty("y2").GetDouble()));
    }

    [Fact]
    public void A_bundle_keeps_the_shapes_and_their_animations()
    {
        var script = Record("""
            const box = s.rect({ x: 120, y: 100, width: 80, height: 60, radius: 12, fill: 'none', stroke: '#ffb000', strokeWidth: 5 });
            const line = s.line({ x1: 180, y1: 100, x2: 340, y2: 140, thickness: 6, arrow: true, fill: '#3fa7d6', progress: 0 });
            s.play(box.to({ width: 140, fill: '#ff0000' }, 1), line.to({ progress: 1 }, 1));
            """);
        Bundle.Write(script, _folder);
        var bundle = Bundle.Read(_folder);

        foreach (var time in (double[])[0, 0.4, 1])
            Assert.True(Frame(bundle, time).AsSpan().SequenceEqual(Frame(script, time)), $"The frame at {time} is different.");
        Assert.True(Lit(Frame(script, 1), 300, 130));
    }

    [Fact]
    public void A_color_with_a_transparency_value_is_an_error_that_names_the_opacity_option()
    {
        static string Message(string color) => Assert.Throws<ScriptException>(() => ScriptHost.Record($"scene('one', s => {{ s.rect({{ fill: '{color}' }}); }});")).Message;

        Assert.Contains("The color \"#000000b0\" has a transparency value. A color has three or six hex digits, such as #ff8800. For a node that is not opaque, use the opacity option.", Message("#000000b0"));
        Assert.Contains("has a transparency value", Message("#f008"));
        Assert.Contains("The color \"red\" is not valid.", Message("red"));
        Assert.Contains("The color \"ff8800\" is not valid.", Message("ff8800"));
        // A color with three digits and a color with six digits are valid.
        ScriptHost.Record("scene('one', s => { s.rect({ fill: '#f80', stroke: '#FF8800', gradient: ['#000', '#ffffff'] }); });");
    }
}
