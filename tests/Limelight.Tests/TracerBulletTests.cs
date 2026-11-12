using System.Diagnostics;
using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class ScriptRecordTests
{
    [Fact]
    public void Scenes_follow_each_other_and_play_moves_the_cursor_by_the_longest_animation()
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 320, height: 180, fps: 10 });
            scene("one", s => {
              const a = s.rect({});
              const b = s.rect({});
              s.play(a.to({ x: 10 }, 0.5), b.to({ x: 10 }, 2));
              s.wait(1);
            });
            scene("two", s => { s.wait(0.5); });
            """);

        Assert.Equal(["one", "two"], timeline.Scenes.Select(s => s.Name));
        Assert.Equal(3, timeline.Scenes[0].End);
        Assert.Equal(3, timeline.Scenes[1].Start);
        Assert.Equal(3.5, timeline.Duration);
        Assert.Equal(35, timeline.FrameCount);
    }

    [Theory]
    [InlineData(1.0, 10)]
    [InlineData(1.05, 11)]
    [InlineData(0.3, 3)]
    [InlineData(89.61, 897)]
    public void A_duration_that_is_not_at_a_frame_border_gets_one_more_frame(double seconds, int frames)
    {
        var timeline = ScriptHost.Record($"presentation({{ width: 64, height: 32, fps: 10 }}); scene('one', s => {{ s.wait({seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}); }});");

        Assert.Equal(frames, timeline.FrameCount);
    }

    [Fact]
    public void WaitForInput_records_a_hold_mark_at_the_cursor()
    {
        var timeline = ScriptHost.Record("""
            scene("one", s => { s.wait(2); s.waitForInput(); s.wait(1); });
            """);

        Assert.Equal([new Mark(MarkKind.Hold, 2)], timeline.Marks);
    }

    [Fact]
    public void An_animation_starts_from_the_value_that_the_earlier_animation_set()
    {
        var timeline = ScriptHost.Record("""
            scene("one", s => {
              const a = s.rect({ x: 100 });
              s.play(a.to({ x: 200 }, 1, "linear"));
              s.play(a.to({ x: 0 }, 1, "linear"));
            });
            """);

        var node = timeline.Scenes[0].Nodes[0];
        Assert.Equal(100, node.Value(Node.X, 0));
        Assert.Equal(150, node.Value(Node.X, 0.5));
        Assert.Equal(200, node.Value(Node.X, 1));
        Assert.Equal(100, node.Value(Node.X, 1.5));
        Assert.Equal(0, node.Value(Node.X, 5));
    }

    [Theory]
    [InlineData("scene('one', s => { s.rect({}).to({ colour: 1 }, 1); });", "colour")]
    [InlineData("scene('one', s => { s.rect({}).to({ x: 1 }, 1, 'bouncy'); });", "bouncy")]
    [InlineData("scene('one', s => { s.play(42); });", "play()")]
    [InlineData("scene('one', s => {\n  nothing();\n});", "line 2")]
    public void A_script_error_names_its_cause(string script, string expected)
    {
        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record(script));
        Assert.Contains(expected, error.Message);
    }
}

public class FrameRenderTests
{
    private static (byte R, byte G, byte B) Pixel(Timeline timeline, double time, int x, int y)
    {
        using var renderer = new FrameRenderer(timeline);
        var pixels = renderer.Render(time);
        var i = (y * timeline.Width + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    private const string MovingBox = """
        presentation({ width: 200, height: 100, fps: 10, background: "#000080" });
        scene("one", s => {
          const box = s.rect({ x: 50, y: 50, width: 20, height: 20, fill: "#ff0000" });
          s.play(box.to({ x: 150 }, 1, "linear"));
        });
        scene("two", s => {
          const dot = s.ellipse({ x: 100, y: 50, width: 40, height: 40, fill: "#00ff00", opacity: 0 });
          s.play(dot.to({ opacity: 1 }, 1, "linear"));
        });
        """;

    [Fact]
    public void A_node_moves_with_time()
    {
        var timeline = ScriptHost.Record(MovingBox);

        Assert.Equal((255, 0, 0), Pixel(timeline, 0, 50, 50));
        Assert.Equal((0, 0, 128), Pixel(timeline, 0, 150, 50));
        Assert.Equal((255, 0, 0), Pixel(timeline, 0.5, 100, 50));
        Assert.Equal((0, 0, 128), Pixel(timeline, 0.5, 50, 50));
    }

    [Fact]
    public void A_frame_shows_only_the_nodes_of_the_scene_at_that_time()
    {
        var timeline = ScriptHost.Record(MovingBox);

        Assert.Equal((0, 0, 128), Pixel(timeline, 1, 100, 50));
        Assert.Equal((0, 0, 128), Pixel(timeline, 1.5, 150, 50));
    }

    [Fact]
    public void Opacity_mixes_the_node_with_the_background()
    {
        var timeline = ScriptHost.Record(MovingBox);

        var (r, g, b) = Pixel(timeline, 1.5, 100, 50);
        Assert.Equal(0, r);
        Assert.InRange(g, 120, 136);
        Assert.InRange(b, 56, 72);
    }

    [Fact]
    public void Text_puts_pixels_at_its_position()
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 200, height: 100, fps: 10 });
            scene("one", s => { s.text("MMMM", { x: 100, y: 50, size: 60 }); s.wait(1); });
            """);

        using var renderer = new FrameRenderer(timeline);
        var pixels = renderer.Render(0);
        var lit = 0;
        for (var y = 30; y < 70; y++)
            for (var x = 40; x < 160; x++)
                if (pixels[(y * 200 + x) * 4] > 200) lit++;
        Assert.InRange(lit, 500, 4800);
        Assert.Equal(0, pixels[(5 * 200 + 5) * 4]);
    }
}

public class CommandLineTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-test").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Script(string text)
    {
        var path = Path.Combine(_folder, "deck.js");
        File.WriteAllText(path, text);
        return path;
    }

    private static string Probe(string arguments)
    {
        var start = new ProcessStartInfo("ffprobe", arguments) { RedirectStandardOutput = true, UseShellExecute = false };
        using var process = Process.Start(start)!;
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return text;
    }

    [Fact]
    public void Render_writes_an_mp4_that_holds_the_manifest_and_a_keyframe_at_the_mark()
    {
        var script = Script("""
            presentation({ width: 320, height: 180, fps: 10 });
            scene("one", s => {
              const box = s.rect({ x: 0, y: 90 });
              s.play(box.to({ x: 320 }, 1.5));
              s.waitForInput();
              s.wait(1.5);
            });
            """);
        var video = Path.Combine(_folder, "out.mp4");

        var exit = Cli.Run(["render", script, "-o", video], new StringWriter(), new StringWriter());

        Assert.Equal(0, exit);
        using var format = JsonDocument.Parse(Probe($"-v error -count_frames -show_entries stream=nb_read_frames,width,height:format_tags={Manifest.TagName} -of json \"{video}\""));
        var stream = format.RootElement.GetProperty("streams")[0];
        Assert.Equal("30", stream.GetProperty("nb_read_frames").GetString());
        Assert.Equal(320, stream.GetProperty("width").GetInt32());

        var tag = format.RootElement.GetProperty("format").GetProperty("tags").GetProperty(Manifest.TagName).GetString()!;
        using var manifest = JsonDocument.Parse(tag);
        var mark = manifest.RootElement.GetProperty("marks")[0];
        Assert.Equal("hold", mark.GetProperty("kind").GetString());
        Assert.Equal(1.5, mark.GetProperty("time").GetDouble());
        Assert.Equal("one", manifest.RootElement.GetProperty("scenes")[0].GetProperty("name").GetString());

        var keyframes = Probe($"-v error -skip_frame nokey -select_streams v -show_entries frame=pts_time -of csv=p=0 \"{video}\"");
        Assert.Contains("1.500000", keyframes);
    }

    [Fact]
    public void Frame_writes_a_png()
    {
        var script = Script("scene('one', s => { s.rect({}); s.wait(1); });");
        var image = Path.Combine(_folder, "out.png");

        var exit = Cli.Run(["frame", script, "--at", "0.5", "-o", image], new StringWriter(), new StringWriter());

        Assert.Equal(0, exit);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], File.ReadAllBytes(image).Take(4));
    }

    [Fact]
    public void A_script_error_goes_to_the_error_output_with_exit_code_1()
    {
        var script = Script("scene('one', s => { s.wait(-1); });");
        var error = new StringWriter();

        var exit = Cli.Run(["inspect", script], new StringWriter(), error);

        Assert.Equal(1, exit);
        Assert.Contains("wait()", error.ToString());
    }

    private const string Deck = """
        presentation({ width: 320, height: 180, fps: 10 });
        scene("one", s => {
          const box = s.rect({ x: 0, y: 90 });
          s.play(box.to({ x: 100 }, 1, "linear"));
          s.waitForInput();
          s.wait(1);
        });
        """;

    [Fact]
    public void Frame_with_more_than_one_time_writes_one_png_for_each_time()
    {
        var image = Path.Combine(_folder, "out.png");

        var exit = Cli.Run(["frame", Script(Deck), "--at", "0.5,1.25", "-o", image], new StringWriter(), new StringWriter());

        Assert.Equal(0, exit);
        Assert.True(File.Exists(Path.Combine(_folder, "out-0.50.png")));
        Assert.True(File.Exists(Path.Combine(_folder, "out-1.25.png")));
    }

    [Fact]
    public void Sheet_writes_one_png_with_a_cell_for_each_part_and_for_each_mark()
    {
        var image = Path.Combine(_folder, "sheet.png");
        var output = new StringWriter();

        var exit = Cli.Run(["sheet", Script(Deck), "--count", "4", "-o", image], output, new StringWriter());

        Assert.Equal(0, exit);
        Assert.Contains("5 frames", output.ToString());
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], File.ReadAllBytes(image).Take(4));
    }

    [Fact]
    public void Inspect_with_a_time_prints_the_property_values_of_each_node()
    {
        var output = new StringWriter();

        var exit = Cli.Run(["inspect", Script(Deck), "--at", "0.5"], output, new StringWriter());

        Assert.Equal(0, exit);
        using var state = JsonDocument.Parse(output.ToString());
        Assert.Equal("one", state.RootElement.GetProperty("scene").GetString());
        var node = state.RootElement.GetProperty("nodes")[0];
        Assert.Equal("rect", node.GetProperty("kind").GetString());
        Assert.Equal(50, node.GetProperty("x").GetDouble(), 6);
    }

    [Fact]
    public void A_time_that_is_not_a_number_gives_an_error()
    {
        var error = new StringWriter();

        var exit = Cli.Run(["frame", Script(Deck), "--at", "soon"], new StringWriter(), error);

        Assert.Equal(1, exit);
        Assert.Contains("soon", error.ToString());
    }
}
