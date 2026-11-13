using Limelight.Core;

namespace Limelight.Tests;

public class ShaderTests
{
    private const string Red = "half4 main(float2 p) { return half4(1.0, 0.0, 0.0, 1.0); }";

    /// <summary>The red part is the position from the left, the green part is the time, and the blue part is the value.</summary>
    private const string Parts = "uniform float2 iResolution; uniform float iTime; uniform float iValue; half4 main(float2 p) { return half4(p.x / iResolution.x, iTime / 10.0, iValue, 1.0); }";

    private static Timeline Record(string body) => ScriptHost.Record(
        $"presentation({{ width: 400, height: 200, fps: 10, background: '#000000' }});\nconst red = `{Red}`;\nconst parts = `{Parts}`;\nscene('one', s => {{\n{body}\n}});");

    private static (int R, int G, int B) Pixel(Timeline timeline, double time, int x, int y, double drift = 0)
    {
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(time, drift);
        var i = (y * timeline.Width + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    [Fact]
    public void A_shader_with_no_size_fills_the_frame_with_its_color()
    {
        var timeline = Record("s.shader(red); s.wait(1);");

        var node = Assert.Single(timeline.Scenes[0].Nodes);
        Assert.Equal((NodeKind.Shader, 400.0, 200.0, 200.0, 100.0), (node.Kind, node.Value(Node.WidthTrack, 0), node.Value(Node.HeightTrack, 0), node.Value(Node.X, 0), node.Value(Node.Y, 0)));
        Assert.Equal((255, 0, 0), Pixel(timeline, 0.5, 5, 5));
        Assert.Equal((255, 0, 0), Pixel(timeline, 0.5, 395, 195));
    }

    [Fact]
    public void A_shader_gets_the_position_from_the_left_of_its_rectangle_and_the_size_of_the_rectangle()
    {
        var timeline = Record("s.shader(parts, { x: 300, y: 100, width: 200, height: 100 }); s.wait(1);");

        Assert.Equal((0, 0, 0), Pixel(timeline, 0, 150, 100));
        Assert.InRange(Pixel(timeline, 0, 210, 100).R, 0, 25);
        Assert.InRange(Pixel(timeline, 0, 300, 100).R, 115, 140);
        Assert.InRange(Pixel(timeline, 0, 390, 100).R, 230, 255);
    }

    [Fact]
    public void The_time_of_a_shader_starts_at_its_node_and_continues_while_the_playback_waits()
    {
        var timeline = Record("s.wait(2); s.shader(parts); s.wait(5);");

        Assert.InRange(Pixel(timeline, 2, 200, 100).G, 0, 3);
        Assert.InRange(Pixel(timeline, 6, 200, 100).G, 98, 106);
        // The drift is the time that the playback waited at marks.
        Assert.InRange(Pixel(timeline, 6, 200, 100, drift: 4).G, 200, 208);
    }

    [Fact]
    public void An_animation_changes_the_value_of_a_shader()
    {
        var timeline = Record("const back = s.shader(parts); s.play(back.to({ value: 1 }, 2, 'linear'));");

        Assert.Equal(0, Pixel(timeline, 0, 200, 100).B);
        Assert.InRange(Pixel(timeline, 1, 200, 100).B, 120, 135);
        Assert.Equal(255, Pixel(timeline, 2, 200, 100).B);
    }

    [Fact]
    public void A_shader_has_the_corners_the_opacity_and_the_place_in_a_container_of_a_rectangle()
    {
        var timeline = Record("""
            s.shader(red, { x: 100, y: 100, width: 100, height: 100, radius: 50, opacity: 0.5 });
            s.row({ x: 300, y: 100, gap: 20 }, row => { row.shader(red, { width: 40, height: 40 }); row.shader(red, { width: 40, height: 40 }); });
            s.wait(1);
            """);

        Assert.InRange(Pixel(timeline, 0, 100, 100).R, 120, 135);
        Assert.Equal((0, 0, 0), Pixel(timeline, 0, 53, 53));
        Assert.Equal((255, 0, 0), Pixel(timeline, 0, 270, 100));
        Assert.Equal((0, 0, 0), Pixel(timeline, 0, 300, 100));
        Assert.Equal((255, 0, 0), Pixel(timeline, 0, 330, 100));
    }

    [Fact]
    public void Shader_code_that_is_not_correct_is_an_error_with_the_line_of_the_script()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.wait(1);\ns.shader('half4 main(float2 p) { return wrong; }');"));

        Assert.StartsWith("The shader code is not correct:", error.Message);
        Assert.Contains("uniform float iTime", error.Message);
        Assert.EndsWith("The call is at line 6 of the script.", error.Message);
    }

    [Fact]
    public void A_bundle_holds_a_shader()
    {
        var folder = Directory.CreateTempSubdirectory("limelight-shader").FullName;
        try
        {
            var file = Path.Combine(folder, "deck" + Bundle.Extension);
            Bundle.WriteFile(Record("const back = s.shader(parts); s.play(back.to({ value: 1 }, 2, 'linear'));"), file);

            var read = Bundle.Read(file);

            Assert.Equal(NodeKind.Shader, read.Scenes[0].Nodes[0].Kind);
            Assert.InRange(Pixel(read, 1, 200, 100).B, 120, 135);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_check_has_no_contrast_for_a_text_above_a_shader()
    {
        var timeline = Record("s.shader(red); s.text('A red text on a red shader', { x: 200, y: 100, size: 24, fill: '#ff0000' }); s.wait(2);");

        Assert.DoesNotContain(Checker.Check(timeline), finding => finding.Kind == "contrast");
    }
}
