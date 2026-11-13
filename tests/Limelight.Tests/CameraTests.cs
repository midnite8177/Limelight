using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class CameraTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-camera").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Timeline Record(string body) => ScriptHost.Record(
        "presentation({ width: 400, height: 200, fps: 10 });\nscene('one', s => {\n" + body + "\ns.wait(2);\n});");

    private static byte[] Frame(Timeline timeline, double time = 0)
    {
        using var renderer = new FrameRenderer(timeline);
        return renderer.Render(time).ToArray();
    }

    private static (int Left, int Right, int Top, int Bottom) Extent(byte[] pixels, Func<(int R, int G, int B), bool> match)
    {
        int left = 400, right = -1, top = 200, bottom = -1;
        for (var y = 0; y < 200; y++)
            for (var x = 0; x < 400; x++)
            {
                var i = (y * 400 + x) * 4;
                if (!match((pixels[i], pixels[i + 1], pixels[i + 2]))) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        return (left, right, top, bottom);
    }

    private static bool Red((int R, int G, int B) c) => c is { R: > 200, G: < 80 };
    private static bool Blue((int R, int G, int B) c) => c is { B: > 200, G: < 80 };

    private const string Boxes = """
        s.rect({ x: 100, y: 100, width: 40, height: 40, fill: '#ff0000' });
        s.rect({ x: 300, y: 100, width: 40, height: 40, fill: '#0000ff' });
        """;

    [Fact]
    public void A_camera_with_no_animation_does_not_change_the_picture()
    {
        var red = Extent(Frame(Record(Boxes)), Red);

        Assert.Equal((80, 119, 80, 119), red);
    }

    [Fact]
    public void The_point_that_the_camera_looks_at_goes_to_the_center_of_the_frame()
    {
        var timeline = Record(Boxes + "s.play(s.camera.to({ x: 100, y: 100 }, 1, 'linear'));");

        var middle = Extent(Frame(timeline, 0.5), Red);
        var end = Extent(Frame(timeline, 1), Red);

        Assert.InRange((middle.Left + middle.Right) / 2.0, 149, 151);
        Assert.InRange((end.Left + end.Right) / 2.0, 199, 201);
        Assert.InRange((end.Top + end.Bottom) / 2.0, 99, 101);
    }

    [Fact]
    public void The_zoom_makes_the_scene_larger_around_the_point_that_the_camera_looks_at()
    {
        var pixels = Frame(Record(Boxes + "s.play(s.camera.to({ x: 100, y: 100, zoom: 2 }, 0));"), 0.1);

        var red = Extent(pixels, Red);
        Assert.InRange(red.Right - red.Left, 78, 80);
        Assert.InRange((red.Left + red.Right) / 2.0, 199, 201);
        // The blue box is 200 pixels to the right of the red box in the scene, thus 400 pixels in the frame.
        Assert.Equal(-1, Extent(pixels, Blue).Right);
    }

    [Fact]
    public void A_zoom_below_1_shows_more_of_the_scene()
    {
        var pixels = Frame(Record(Boxes + "s.play(s.camera.to({ zoom: 0.5 }, 0));"), 0.1);

        var red = Extent(pixels, Red);
        var blue = Extent(pixels, Blue);
        Assert.InRange(red.Right - red.Left, 18, 20);
        Assert.InRange((red.Left + red.Right) / 2.0, 149, 151);
        Assert.InRange((blue.Left + blue.Right) / 2.0, 249, 251);
    }

    [Fact]
    public void The_rotation_of_the_camera_turns_the_scene_the_other_way()
    {
        // The red box is 100 pixels to the left of the center. A camera that turns 90 degrees clockwise puts it below the center.
        var pixels = Frame(Record(Boxes.Replace("y: 100", "y: 100") + "s.play(s.camera.to({ rotation: 90 }, 0));"), 0.1);

        var red = Extent(pixels, Red);
        Assert.InRange((red.Left + red.Right) / 2.0, 199, 201);
        Assert.InRange((red.Top + red.Bottom) / 2.0, 0, 200);
        Assert.True(red.Bottom > 150 || red.Top < 50);
    }

    [Fact]
    public void A_fixed_node_keeps_its_place_while_the_camera_moves()
    {
        var timeline = Record("""
            s.rect({ x: 100, y: 100, width: 40, height: 40, fill: '#ff0000' });
            s.rect({ x: 300, y: 100, width: 40, height: 40, fill: '#0000ff', fixed: true });
            s.play(s.camera.to({ x: 100, y: 100, zoom: 2 }, 1));
            """);

        var blue = Extent(Frame(timeline, 1), Blue);
        Assert.Equal((280, 319, 80, 119), blue);
    }

    [Fact]
    public void A_node_in_a_group_follows_the_camera_with_its_group()
    {
        var timeline = Record("""
            const g = s.group({ x: 100, y: 100 });
            g.rect({ x: 20, width: 40, height: 40, fill: '#ff0000' });
            s.play(s.camera.to({ x: 120, y: 100, zoom: 2 }, 0));
            """);

        var red = Extent(Frame(timeline, 0.1), Red);
        Assert.InRange((red.Left + red.Right) / 2.0, 199, 201);
        Assert.InRange(red.Right - red.Left, 78, 80);
    }

    [Fact]
    public void A_property_that_the_camera_does_not_have_gives_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.play(s.camera.to({ opacity: 0 }, 1));"));

        Assert.Contains("camera", error.Message);
        Assert.Contains("zoom", error.Message);
    }

    [Fact]
    public void The_check_command_accepts_a_text_that_a_camera_cuts_but_not_a_fixed_text_outside_the_frame()
    {
        const string script = """
            presentation({ width: 1920, height: 1080, fps: 10 });
            scene('one', s => {
              s.text('A label at the right', { x: 1600, y: 540, size: 60 OPTIONS });
              s.wait(1);
              s.play(s.camera.to({ x: 400, zoom: 2 }, 0.5));
              s.wait(2);
            });
            """;

        Assert.Empty(Checker.Check(ScriptHost.Record(script.Replace("OPTIONS", ""))));

        var finding = Assert.Single(Checker.Check(ScriptHost.Record(script.Replace("x: 1600", "x: 1800").Replace("OPTIONS", ", fixed: true"))));
        Assert.Equal("outside", finding.Kind);
    }

    [Fact]
    public void The_check_command_finds_a_text_that_is_small_because_the_camera_shows_too_much()
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 1920, height: 1080, fps: 10 });
            scene('one', s => {
              s.text('A label', { x: 960, y: 540, size: 40 });
              s.play(s.camera.to({ zoom: 0.5 }, 0));
              s.wait(2);
            });
            """);

        var finding = Assert.Single(Checker.Check(timeline));
        Assert.Equal("small", finding.Kind);
        Assert.Contains("20 pixels", finding.Message);
    }

    [Fact]
    public void The_inspect_output_gives_the_camera_when_it_is_not_at_rest()
    {
        var timeline = Record(Boxes + "s.play(s.camera.to({ x: 100, zoom: 2 }, 1, 'linear'));");

        Assert.False(JsonDocument.Parse(Manifest.StateJson(timeline, 0)).RootElement.TryGetProperty("camera", out _));
        var camera = JsonDocument.Parse(Manifest.StateJson(timeline, 0.5)).RootElement.GetProperty("camera");
        Assert.Equal((150.0, 100.0, 1.5), (camera.GetProperty("x").GetDouble(), camera.GetProperty("y").GetDouble(), camera.GetProperty("zoom").GetDouble()));
    }

    [Fact]
    public void A_bundle_keeps_the_camera_and_the_fixed_nodes()
    {
        var script = Record("""
            s.rect({ x: 100, y: 100, width: 40, height: 40, fill: '#ff0000' });
            s.text('Fixed', { x: 300, y: 40, size: 30, fixed: true });
            s.play(s.camera.to({ x: 100, y: 100, zoom: 3, rotation: 20 }, 1));
            """);
        Bundle.Write(script, _folder);
        var bundle = Bundle.Read(_folder);

        foreach (var time in (double[])[0, 0.5, 1])
            Assert.True(Frame(bundle, time).AsSpan().SequenceEqual(Frame(script, time)), $"The frame at {time} is different.");
        Assert.NotNull(bundle.Scenes[0].Nodes[0].Camera);
        Assert.Null(bundle.Scenes[0].Nodes[1].Camera);
    }
}
