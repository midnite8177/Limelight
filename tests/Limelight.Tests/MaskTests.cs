using Limelight.Core;

namespace Limelight.Tests;

public class MaskTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-mask").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Timeline Record(string body) =>
        ScriptHost.Record($"presentation({{ width: 400, height: 200, fps: 10, background: '#000000' }});\nscene('a', s => {{ {body} s.wait(2); }});");

    /// <summary>The color of a pixel of a frame.</summary>
    private static (byte, byte, byte) Pixel(Timeline timeline, int x, int y, double time = 0)
    {
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(time);
        var i = (y * timeline.Width + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    private const string White = "g.rect({ width: 400, height: 200, fill: '#ffffff' });";

    [Fact]
    public void A_clip_shows_only_the_parts_of_the_nodes_of_a_group_that_are_in_its_shape()
    {
        var timeline = Record($"const g = s.group({{ x: 200, y: 100, clip: {{ width: 100, height: 60 }} }}); {White}");

        Assert.Equal((255, 255, 255), Pixel(timeline, 200, 100));
        Assert.Equal((255, 255, 255), Pixel(timeline, 245, 125));
        Assert.Equal((0, 0, 0), Pixel(timeline, 255, 100));
        Assert.Equal((0, 0, 0), Pixel(timeline, 200, 135));
    }

    [Fact]
    public void A_clip_has_a_place_a_corner_radius_and_an_ellipse_shape()
    {
        var moved = Record($"const g = s.group({{ x: 200, y: 100, clip: {{ x: 100, y: -40, width: 60, height: 60 }} }}); {White}");
        var round = Record($"const g = s.group({{ x: 200, y: 100, clip: {{ width: 100, height: 100, ellipse: true }} }}); {White}");
        var corner = Record($"const g = s.group({{ x: 200, y: 100, clip: {{ width: 100, height: 100, radius: 40 }} }}); {White}");

        Assert.Equal(((255, 255, 255), (0, 0, 0)), (Pixel(moved, 300, 60), Pixel(moved, 200, 100)));
        // The corner of the square around the ellipse is outside the ellipse, and the center is inside.
        Assert.Equal(((0, 0, 0), (255, 255, 255)), (Pixel(round, 153, 53), Pixel(round, 200, 100)));
        Assert.Equal(((0, 0, 0), (255, 255, 255)), (Pixel(corner, 153, 53), Pixel(corner, 153, 100)));
    }

    [Fact]
    public void An_animation_changes_the_shape_thus_the_content_comes_out_from_behind_an_edge()
    {
        var timeline = Record($"const g = s.group({{ x: 200, y: 100, clip: {{ width: 0, height: 200 }} }}); {White} s.play(g.to({{ clipWidth: 400 }}, 1, 'linear'));");

        Assert.Equal((0, 0, 0), Pixel(timeline, 200, 100, 0));
        Assert.Equal(((255, 255, 255), (0, 0, 0)), (Pixel(timeline, 250, 100, 0.5), Pixel(timeline, 350, 100, 0.5)));
        Assert.Equal((255, 255, 255), Pixel(timeline, 350, 100, 1.5));
    }

    [Fact]
    public void The_shape_turns_with_its_group()
    {
        var timeline = Record($"const g = s.group({{ x: 200, y: 100, rotation: 90, clip: {{ width: 180, height: 40 }} }}); {White}");

        // The shape is wide. After a turn of 90 degrees it is tall.
        Assert.Equal(((255, 255, 255), (0, 0, 0)), (Pixel(timeline, 200, 180), Pixel(timeline, 250, 100)));
    }

    [Fact]
    public void A_node_that_is_not_a_group_has_no_clip()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.rect({ clip: { width: 10, height: 10 } });"));

        Assert.Contains("Only a group has a clip.", error.Message);
    }

    private const string Colors = "s.rect({ x: 150, y: 100, width: 200, height: 100, fill: '#ff0000' }); s.rect({ x: 250, y: 100, width: 200, height: 100, fill: '#0000ff', blend: 'BLEND' });";

    [Fact]
    public void A_blend_mode_mixes_the_colors_of_a_node_with_the_picture_below_it()
    {
        (byte, byte, byte) Mixed(string blend) => Pixel(Record(Colors.Replace("BLEND", blend)), 200, 100);

        Assert.Equal((0, 0, 255), Mixed("normal"));
        Assert.Equal((255, 0, 255), Mixed("add"));
        Assert.Equal((255, 0, 255), Mixed("screen"));
        Assert.Equal((0, 0, 0), Mixed("multiply"));
        Assert.Equal((255, 0, 255), Mixed("lighten"));
        Assert.Equal((0, 0, 0), Mixed("darken"));
        // Where the node is alone on the black background, add gives its own color.
        Assert.Equal((0, 0, 255), Pixel(Record(Colors.Replace("BLEND", "add")), 320, 100));
    }

    [Fact]
    public void A_group_with_a_blend_mode_mixes_all_its_nodes()
    {
        var timeline = Record("s.rect({ x: 200, y: 100, width: 400, height: 200, fill: '#ff0000' }); const g = s.group({ x: 200, y: 100, blend: 'add' }); g.rect({ width: 100, height: 100, fill: '#00ff00' });");

        Assert.Equal((255, 255, 0), Pixel(timeline, 200, 100));
    }

    [Fact]
    public void A_blend_mode_that_does_not_exist_is_an_error_that_gives_the_names()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.rect({ blend: 'glow' });"));

        Assert.Contains("The blend \"glow\" does not exist. Use normal, add, screen, multiply, overlay, lighten, darken.", error.Message);
    }

    [Fact]
    public void A_bundle_keeps_the_clip_with_its_animation_and_the_blend_mode()
    {
        var timeline = Record($"const g = s.group({{ x: 200, y: 100, clip: {{ width: 0, height: 200, radius: 20 }} }}); {White} s.play(g.to({{ clipWidth: 400 }}, 1, 'linear')); s.rect({{ x: 50, y: 50, width: 60, height: 60, fill: '#ff0000', blend: 'multiply' }});");
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(timeline, file);

        var read = Bundle.Read(file);

        Assert.Equal(new ClipShape(20, false), read.Scenes[0].Nodes[0].Clip);
        Assert.Equal("multiply", read.Scenes[0].Nodes[^1].Blend);
        foreach (var time in (double[])[0, 0.5, 1.5])
            Assert.Equal((Pixel(timeline, 250, 100, time), Pixel(timeline, 60, 60, time)), (Pixel(read, 250, 100, time), Pixel(read, 60, 60, time)));
    }
}
