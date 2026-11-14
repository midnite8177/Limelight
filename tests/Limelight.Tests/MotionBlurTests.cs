using Limelight.Core;

namespace Limelight.Tests;

public class MotionBlurTests
{
    private static Timeline Record(string blur, string body = "s.wait(0.5); s.play(box.to({ x: 700 }, 0.5, 'linear')); s.wait(0.5);") => ScriptHost.Record($$"""
        presentation({ width: 800, height: 200, fps: 10, background: "#000000"{{blur}} });
        scene("a", s => {
          const box = s.rect({ x: 100, y: 100, width: 100, height: 100, fill: "#ffffff" });
          {{body}}
        });
        """);

    /// <summary>The red value of each pixel of the middle line of a frame.</summary>
    private static byte[] Line(Timeline timeline, double time, bool live = false)
    {
        using var frames = new FrameRenderer(timeline) { Live = live };
        var pixels = frames.Render(time).ToArray();
        return [.. Enumerable.Range(0, timeline.Width).Select(x => pixels[(100 * timeline.Width + x) * 4])];
    }

    /// <summary>The number of pixels that are not black and not white.</summary>
    private static int Gray(byte[] line) => line.Count(value => value is > 8 and < 247);

    [Fact]
    public void A_presentation_has_no_motion_blur_until_the_script_asks_for_it()
    {
        Assert.Equal(0, Record("").MotionBlur);
        Assert.Equal(0.5, Record(", motionBlur: true").MotionBlur);
        Assert.Equal(0, Record(", motionBlur: false").MotionBlur);
        Assert.Equal(0.8, Record(", motionBlur: 0.8").MotionBlur);
    }

    [Fact]
    public void A_value_that_is_not_from_0_to_1_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record(", motionBlur: 2"));

        Assert.Contains("The motionBlur of a presentation is true, false, or a number from 0 to 1.", error.Message);
    }

    [Fact]
    public void A_node_that_moves_has_a_blur_along_its_move()
    {
        // The box moves 120 pixels in one frame. With the shutter open for half of that time, the blur is 60 pixels long.
        var sharp = Line(Record(""), 0.7);
        var blurred = Line(Record(", motionBlur: true"), 0.7);

        Assert.InRange(Gray(sharp), 0, 4);
        Assert.InRange(Gray(blurred), 100, 124);
        // The blur starts at the place that the box has at the time of the frame, and goes in the direction of the move.
        Assert.Equal(Array.FindIndex(sharp, value => value > 8), Array.FindIndex(blurred, value => value > 8), 2.0);
        Assert.True(Array.FindLastIndex(blurred, value => value > 8) > Array.FindLastIndex(sharp, value => value > 8) + 50);
    }

    [Fact]
    public void A_longer_time_of_the_shutter_gives_a_longer_blur()
    {
        Assert.True(Gray(Line(Record(", motionBlur: 1"), 0.7)) > Gray(Line(Record(", motionBlur: 0.5"), 0.7)) + 80);
    }

    [Fact]
    public void A_frame_in_which_no_node_moves_is_the_frame_with_no_motion_blur()
    {
        Assert.Equal(Line(Record(""), 0.2), Line(Record(", motionBlur: true"), 0.2));
        Assert.Equal(Line(Record(""), 1.2), Line(Record(", motionBlur: true"), 1.2));
    }

    [Fact]
    public void A_change_of_the_opacity_is_not_a_move()
    {
        const string fade = "s.play(box.to({ opacity: 0 }, 1, 'linear'));";

        Assert.Equal(Line(Record("", fade), 0.5), Line(Record(", motionBlur: true", fade), 0.5));
    }

    [Fact]
    public void The_live_player_shows_no_motion_blur()
    {
        Assert.InRange(Gray(Line(Record(", motionBlur: true"), 0.7, live: true)), 0, 4);
    }

    [Fact]
    public void A_camera_that_moves_gives_a_blur_to_a_node_that_does_not_move()
    {
        const string move = "s.wait(0.5); s.play(s.camera.to({ x: 300 }, 0.5, 'linear')); s.wait(0.5);";

        Assert.InRange(Gray(Line(Record("", move), 0.7)), 0, 4);
        Assert.True(Gray(Line(Record(", motionBlur: true", move), 0.7)) > 14);
    }

    [Fact]
    public void Many_renderers_give_the_frames_of_one_renderer_with_motion_blur()
    {
        var timeline = Record(", motionBlur: true");
        List<string> Hashes(int workers)
        {
            var hashes = new List<string>();
            ParallelFrames.Draw(timeline, Enumerable.Range(0, timeline.FrameCount).Select(frame => ((double)frame / timeline.Fps, 0.0)).ToArray(), captions: false, live: false,
                pixels => hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels))), workers);
            return hashes;
        }

        Assert.Equal(Hashes(1), Hashes(4));
    }

    [Fact]
    public void A_transition_has_no_motion_blur()
    {
        static Timeline Slide(string blur) => ScriptHost.Record($$"""
            presentation({ width: 800, height: 200, fps: 10, background: "#000000"{{blur}} });
            scene("a", { transition: "push", transitionTime: 1 }, s => { s.rect({ x: 400, y: 100, width: 300, height: 100 }); s.wait(1); });
            scene("b", s => { const box = s.rect({ x: 100, y: 100, width: 100, height: 100 }); s.play(box.to({ x: 700 }, 1, "linear")); s.wait(1); });
            """);

        // In the transition, a node of the scene moves. The frame is still the frame with no motion blur.
        Assert.Equal(Line(Slide(""), 1.5), Line(Slide(", motionBlur: true"), 1.5));
    }
}
