using Limelight.Core;

namespace Limelight.Tests;

public class ShaderTransitionTests
{
    /// <summary>A red scene, then a blue scene with a transition of one second.</summary>
    private static Timeline Record(string transition) => ScriptHost.Record($$"""
        presentation({ width: 400, height: 200, fps: 10, background: "#000000" });
        scene("a", { transition: {{transition}}, transitionTime: 1 }, s => { s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#ff0000" }); s.wait(1); });
        scene("b", s => { s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#0000ff" }); s.wait(2); });
        """);

    private static (byte, byte, byte) Pixel(Timeline timeline, double time, int x, int y)
    {
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(time);
        var i = (y * timeline.Width + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    private static readonly (byte, byte, byte) Red = (255, 0, 0), Blue = (0, 0, 255);

    public static TheoryData<string> Names => [.. ShaderTransitions.Names];

    [Theory]
    [MemberData(nameof(Names))]
    public void Each_shader_transition_starts_with_the_scene_before_and_ends_with_the_scene(string name)
    {
        var timeline = Record($"\"{name}\"");

        Assert.Equal(name, timeline.Scenes[1].Transition);
        Assert.Equal(Red, Pixel(timeline, 0.9, 200, 100));
        Assert.Equal(Red, Pixel(timeline, 1.0, 200, 100));
        Assert.Equal(Blue, Pixel(timeline, 2.0, 200, 100));
        // In the middle of the transition, the frame is not only the scene before.
        var middle = Enumerable.Range(0, 5).SelectMany(x => Enumerable.Range(0, 5).Select(y => Pixel(timeline, 1.5, 40 + x * 80, 20 + y * 40))).ToArray();
        Assert.Contains(middle, color => color != Red);
    }

    [Fact]
    public void A_slide_pushes_the_scene_before_out_in_its_direction()
    {
        // The scene comes from the bottom, from the top, and from the left.
        Assert.Equal((Red, Blue), (Pixel(Record("'slideUp'"), 1.5, 200, 30), Pixel(Record("'slideUp'"), 1.5, 200, 170)));
        Assert.Equal((Blue, Red), (Pixel(Record("'slideDown'"), 1.5, 200, 30), Pixel(Record("'slideDown'"), 1.5, 200, 170)));
        Assert.Equal((Blue, Red), (Pixel(Record("'slideRight'"), 1.5, 60, 100), Pixel(Record("'slideRight'"), 1.5, 340, 100)));
    }

    [Fact]
    public void The_iris_opens_from_the_center_and_the_fade_goes_through_black()
    {
        var iris = Record("'iris'");
        var black = Record("'fadeBlack'");

        Assert.Equal((Blue, Red), (Pixel(iris, 1.3, 200, 100), Pixel(iris, 1.3, 10, 10)));
        var middle = Pixel(black, 1.5, 200, 100);
        Assert.True(middle.Item1 < 40 && middle.Item3 < 40, $"The middle of the fade is {middle}.");
    }

    [Fact]
    public void A_transition_can_be_the_shader_code_of_the_script()
    {
        var timeline = Record("`uniform shader from; uniform shader to; uniform float progress; half4 main(float2 p) { return mix(from.eval(p), to.eval(p), progress); }`");

        var (red, _, blue) = Pixel(timeline, 1.5, 200, 100);
        Assert.InRange(red, 80, 175);
        Assert.InRange(blue, 80, 175);
    }

    [Fact]
    public void Shader_code_that_is_not_correct_is_an_error_when_the_script_runs()
    {
        var wrong = Assert.Throws<ScriptException>(() => Record("`uniform shader from; uniform shader to; half4 main(float2 p) { return nothing; }`"));
        var alone = Assert.Throws<ScriptException>(() => Record("`half4 main(float2 p) { return half4(1.0); }`"));

        Assert.Contains("The shader code of the transition is not correct:", wrong.Message);
        Assert.Contains("The shader code of the transition must read the two scenes", alone.Message);
    }

    [Fact]
    public void A_bundle_keeps_a_shader_transition()
    {
        var timeline = Record("'iris'");
        var folder = Directory.CreateTempSubdirectory("limelight-transition").FullName;
        try
        {
            var file = Path.Combine(folder, "deck" + Bundle.Extension);
            Bundle.WriteFile(timeline, file);
            var read = Bundle.Read(file);

            Assert.Equal((Pixel(timeline, 1.3, 200, 100), Pixel(timeline, 1.3, 10, 10)), (Pixel(read, 1.3, 200, 100), Pixel(read, 1.3, 10, 10)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
