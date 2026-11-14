using Limelight.Core;

namespace Limelight.Tests;

public class EffectTests
{
    private static Timeline Record(string body, string sceneOptions = "") => ScriptHost.Record(
        $"presentation({{ width: 400, height: 200, fps: 10, background: '#000000' }});\nscene('a', {sceneOptions}s => {{ {body} s.wait(2); }});");

    private static (byte, byte, byte) Pixel(Timeline timeline, int x, int y, double time = 0)
    {
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(time);
        var i = (y * timeline.Width + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    private const string Box = "s.rect({ x: 200, y: 100, width: 100, height: 60, fill: '#ff0000'OPTIONS });";

    private static Timeline Boxed(string options) => Record(Box.Replace("OPTIONS", options));

    public static TheoryData<string> Names => [.. Effects.Names];

    [Theory]
    [MemberData(nameof(Names))]
    public void Each_effect_compiles_and_draws_the_node(string name)
    {
        var timeline = Boxed($", effect: '{name}'");

        Assert.Equal(name, timeline.Scenes[0].Nodes[0].Effect);
        Assert.NotEqual((0, 0, 0), Pixel(timeline, 200, 100));
        // With a strength of zero, the node is the node with no effect.
        Assert.Equal((255, 0, 0), Pixel(Boxed($", effect: '{name}', effectValue: 0"), 200, 100));
    }

    [Fact]
    public void A_node_with_no_effect_has_no_effect_track()
    {
        Assert.Equal("", Boxed("").Scenes[0].Nodes[0].Effect);
        Assert.False(Boxed("").Scenes[0].Nodes[0].Tracks.ContainsKey(Effects.Track));
    }

    [Fact]
    public void The_gray_effect_removes_the_color_and_the_glow_effect_adds_light_around_the_node()
    {
        var gray = Pixel(Boxed(", effect: 'gray'"), 200, 100);
        var glow = Boxed(", effect: 'glow'");

        Assert.Equal((gray.Item1, gray.Item1), (gray.Item2, gray.Item3));
        Assert.InRange(gray.Item1, 60, 95);
        // A point a small distance outside the box is black with no effect, and it has red light with the glow.
        Assert.Equal((0, 0, 0), Pixel(Boxed(""), 200, 68));
        Assert.True(Pixel(glow, 200, 68).Item1 > 10);
        Assert.Equal((0, 0, 0), Pixel(glow, 20, 20));
    }

    [Theory]
    [InlineData("chromatic")]
    [InlineData("glitch")]
    [InlineData("grain")]
    [InlineData("uniform shader content; half4 main(float2 p) { return content.eval(p).bgra; }")]
    public void The_effect_of_a_node_does_not_change_a_node_that_is_far_from_it(string effect)
    {
        const string far = "s.rect({ x: 30, y: 30, width: 40, height: 40, fill: '#00ff00' });";
        var timeline = Record(far + Box.Replace("OPTIONS", $", effect: '{effect}'"));

        Assert.Equal((0, 255, 0), Pixel(timeline, 30, 30));
        Assert.Equal((0, 0, 0), Pixel(timeline, 380, 20));
        Assert.NotEqual((0, 0, 0), Pixel(timeline, 200, 100));
    }

    [Fact]
    public void The_light_of_the_glow_follows_the_strength_and_makes_the_shape_brighter()
    {
        var full = Pixel(Boxed(", effect: 'glow'"), 200, 66).Item1;
        var half = Pixel(Boxed(", effect: 'glow', effectValue: 0.5"), 200, 66).Item1;

        Assert.True(full > 40, $"{full}");
        Assert.InRange(half, full * 0.3, full * 0.75);
        Assert.Equal(0, Pixel(Boxed(", effect: 'glow', effectValue: 0"), 200, 66).Item1);
        // The shape gets some light of its own color, and it keeps that color.
        var shape = Pixel(Boxed(", fill: '#804020', effect: 'glow'"), 200, 100);
        Assert.InRange(shape.Item1, 0x80 + 10, 0x80 + 50);
        Assert.True(shape.Item1 > shape.Item2 && shape.Item2 > shape.Item3);
    }

    [Fact]
    public void An_animation_changes_the_strength_of_an_effect()
    {
        var timeline = Record("const box = s.rect({ x: 200, y: 100, width: 100, height: 60, fill: '#ff0000', effect: 'gray' }); s.play(box.to({ effect: 0 }, 1, 'linear'));");

        var (start, middle, end) = (Pixel(timeline, 200, 100, 0), Pixel(timeline, 200, 100, 0.5), Pixel(timeline, 200, 100, 1.5));
        Assert.Equal(start.Item1, start.Item2);
        Assert.True(middle.Item1 > start.Item1 && middle.Item2 < start.Item2 && middle.Item2 > 0);
        Assert.Equal((255, 0, 0), end);
    }

    [Fact]
    public void An_effect_can_be_the_shader_code_of_the_script()
    {
        // The shader gives the red part of the picture to the blue part.
        var timeline = Boxed(", effect: `uniform shader content; half4 main(float2 p) { return content.eval(p).bgra; }`");

        Assert.Equal((0, 0, 255), Pixel(timeline, 200, 100));
        Assert.Equal((0, 0, 0), Pixel(timeline, 20, 20));
    }

    [Fact]
    public void An_effect_of_a_group_is_for_all_the_nodes_of_the_group_as_one_picture()
    {
        var timeline = Record("const g = s.group({ x: 200, y: 100, effect: 'gray' }); g.rect({ x: -60, width: 80, height: 80, fill: '#ff0000' }); g.rect({ x: 60, width: 80, height: 80, fill: '#0000ff' }); s.rect({ x: 30, y: 30, width: 40, height: 40, fill: '#00ff00' });");

        var (left, right) = (Pixel(timeline, 140, 100), Pixel(timeline, 260, 100));
        Assert.Equal((left.Item1, right.Item1), (left.Item3, right.Item3));
        // A node that is not in the group keeps its color.
        Assert.Equal((0, 255, 0), Pixel(timeline, 30, 30));
    }

    [Fact]
    public void The_effect_of_a_scene_is_for_the_background_and_the_nodes()
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 400, height: 200, fps: 10, background: "#0000ff" });
            scene("a", { effect: "gray" }, s => { s.rect({ x: 200, y: 100, width: 100, height: 60, fill: "#ff0000" }); s.wait(1); });
            scene("b", s => { s.wait(1); });
            """);

        var (back, box) = (Pixel(timeline, 20, 20, 0.5), Pixel(timeline, 200, 100, 0.5));
        Assert.Equal((back.Item1, box.Item1), (back.Item3, box.Item3));
        Assert.NotEqual(back.Item1, box.Item1);
        // The scene after it has no effect.
        Assert.Equal((0, 0, 255), Pixel(timeline, 20, 20, 1.5));
    }

    [Fact]
    public void An_effect_that_does_not_exist_and_shader_code_that_is_not_correct_are_errors()
    {
        Assert.Contains("The effect \"sparkle\" does not exist. Use none, glow, gray, chromatic, glitch, grain, or the code of a shader.",
            Assert.Throws<ScriptException>(() => Boxed(", effect: 'sparkle'")).Message);
        Assert.Contains("The shader code of the effect is not correct:",
            Assert.Throws<ScriptException>(() => Boxed(", effect: `uniform shader content; half4 main(float2 p) { return nothing; }`")).Message);
        Assert.Contains("The shader code of the effect must read the picture",
            Assert.Throws<ScriptException>(() => Boxed(", effect: `half4 main(float2 p) { return half4(1.0); }`")).Message);
    }

    [Fact]
    public void A_bundle_keeps_the_effect_of_a_node_and_of_a_scene()
    {
        var timeline = Record(Box.Replace("OPTIONS", ", effect: 'gray', effectValue: 0.5"), "{ effect: 'chromatic' }, ");
        var folder = Directory.CreateTempSubdirectory("limelight-effect").FullName;
        try
        {
            var file = Path.Combine(folder, "deck" + Bundle.Extension);
            Bundle.WriteFile(timeline, file);
            var read = Bundle.Read(file);

            Assert.Equal(("chromatic", "gray"), (read.Scenes[0].Effect, read.Scenes[0].Nodes[0].Effect));
            Assert.Equal(Pixel(timeline, 200, 100), Pixel(read, 200, 100));
            Assert.Equal(Pixel(timeline, 152, 100), Pixel(read, 152, 100));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_window_of_the_live_player_draws_an_effect_at_half_of_the_size_with_the_same_colors()
    {
        var timeline = Boxed(", effect: 'gray'");
        using var full = new FrameRenderer(timeline);
        using var fast = new FrameRenderer(timeline) { FastVideo = true, Live = true };
        var (first, second) = (full.Render(0).ToArray(), fast.Render(0).ToArray());

        // The center of the box and the background are the same. Only the pixels at an edge are different.
        var center = (100 * 400 + 200) * 4;
        Assert.Equal((first[center], first[center + 1], first[center + 2]), (second[center], second[center + 1], second[center + 2]));
        Assert.Equal((first[0], first[1], first[2]), (second[0], second[1], second[2]));
        Assert.True(Enumerable.Range(0, first.Length).Count(i => Math.Abs(first[i] - second[i]) > 8) < first.Length / 50);
    }
}
