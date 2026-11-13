using Limelight.Core;

namespace Limelight.Tests;

public class TimingTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-timing").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Header = "presentation({ width: 200, height: 100, fps: 10, background: '#000000' });\n";

    private static Timeline Record(string body) => ScriptHost.Record(Header + "scene('one', s => {\n" + body + "\n});");

    private static int Red(Timeline timeline, double time, int x = 100, int y = 50)
    {
        using var renderer = new FrameRenderer(timeline);
        return renderer.Render(time)[(y * 200 + x) * 4];
    }

    [Fact]
    public void A_delay_makes_an_animation_start_later_and_is_a_part_of_its_duration()
    {
        var timeline = Record("const a = s.rect({ x: 0 }); s.play(a.to({ x: 100 }, 1, 'linear').delay(0.5)); s.wait(1);");
        var node = timeline.Scenes[0].Nodes[0];

        Assert.Equal(0, node.Value(Node.X, 0.4));
        Assert.Equal(50, node.Value(Node.X, 1), 6);
        Assert.Equal(100, node.Value(Node.X, 1.5), 6);
        Assert.Equal(2.5, timeline.Duration);
    }

    [Fact]
    public void Stagger_starts_each_animation_a_fixed_time_after_the_animation_before_it()
    {
        var timeline = Record("""
            const items = [0, 1, 2].map(() => s.rect({ opacity: 0 }));
            s.stagger(0.2, ...items.map(item => item.to({ opacity: 1 }, 0.5, 'linear')));
            """);
        var nodes = timeline.Scenes[0].Nodes;

        Assert.Equal(0.2, nodes[0].Value(Node.Opacity, 0.1), 6);
        Assert.Equal(0, nodes[1].Value(Node.Opacity, 0.2), 6);
        Assert.Equal(0.2, nodes[1].Value(Node.Opacity, 0.3), 6);
        Assert.Equal(0, nodes[2].Value(Node.Opacity, 0.4), 6);
        Assert.Equal(1, nodes[2].Value(Node.Opacity, 0.9), 6);

        // The cursor moves to the end of the last animation: two steps of 0.2 seconds, then 0.5 seconds.
        Assert.Equal(0.9, timeline.Duration, 6);
    }

    [Theory]
    [InlineData("s.play(s.rect().to({ x: 1 }, 1).delay(-1));", "delay()")]
    [InlineData("s.stagger(-1, s.rect().to({ x: 1 }, 1));", "stagger()")]
    [InlineData("s.stagger(0.1, 42);", "stagger()")]
    public void A_timing_error_names_its_cause(string body, string expected)
    {
        var error = Assert.Throws<ScriptException>(() => Record(body));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void A_scene_fades_in_from_the_background_and_its_nodes_move_in_that_time()
    {
        var timeline = ScriptHost.Record(Header + "scene('one', { fadeIn: 1 }, s => { s.rect({ x: 100, y: 50, fill: '#ff0000' }); s.wait(2); });");

        Assert.Equal(0, Red(timeline, 0));
        Assert.InRange(Red(timeline, 0.5), 125, 130);
        Assert.Equal(255, Red(timeline, 1));
        Assert.Equal(2, timeline.Duration);
    }

    [Fact]
    public void The_fade_out_of_a_scene_comes_after_its_content_and_makes_the_scene_longer()
    {
        var timeline = ScriptHost.Record(Header + """
            scene('one', { fadeOut: 1 }, s => { s.rect({ x: 100, y: 50, fill: '#ff0000' }); s.wait(2); });
            scene('two', s => { s.wait(1); });
            """);

        Assert.Equal(3, timeline.Scenes[0].End);
        Assert.Equal(255, Red(timeline, 1.9));
        Assert.InRange(Red(timeline, 2.5), 110, 116);
        // The last frame of the scene starts at 2.9 seconds, and it shows nothing of the scene.
        Assert.InRange(Red(timeline, 2.8), 20, 35);
        Assert.Equal(0, Red(timeline, 2.9));
        Assert.Equal(0, Red(timeline, 3));
    }

    [Fact]
    public void The_last_frame_of_a_video_with_a_fade_out_shows_only_the_background()
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 200, height: 100, fps: 30, background: '#000000', fadeOut: 0.4 });
            scene('one', s => { s.rect({ x: 100, y: 50, width: 200, height: 100, fill: '#ffffff' }); s.wait(1); });
            """);
        using var renderer = new FrameRenderer(timeline);

        var last = renderer.Render((timeline.FrameCount - 1.0) / timeline.Fps).ToArray();

        Assert.Equal(42, timeline.FrameCount);
        Assert.All(Enumerable.Range(0, last.Length / 4), i => Assert.Equal(0, last[i * 4]));
        Assert.InRange(Red(timeline, (timeline.FrameCount - 2.0) / timeline.Fps), 10, 40);
    }

    [Theory]
    [InlineData("fadeOut: 0.4", 42 + 8)]
    [InlineData("fadeOut: 0", 30)]
    public void An_mp4_ends_with_a_short_time_of_background_only_after_a_scene_that_fades_out(string fade, int frames)
    {
        var timeline = ScriptHost.Record($"presentation({{ width: 200, height: 100, fps: 30, {fade} }});\nscene('one', s => {{ s.rect({{ x: 100, y: 50 }}); s.wait(1); }});");
        var video = Path.Combine(_folder, "tail.mp4");

        VideoEncoder.Encode(timeline, video);

        var start = new System.Diagnostics.ProcessStartInfo("ffprobe") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in (string[])["-v", "error", "-select_streams", "v", "-count_frames", "-show_entries", "stream=nb_read_frames", "-of", "csv=p=0", video]) start.ArgumentList.Add(argument);
        using var process = System.Diagnostics.Process.Start(start)!;
        var count = int.Parse(process.StandardOutput.ReadToEnd().Trim());
        process.WaitForExit();
        Assert.Equal(frames, count);
        Assert.Equal(frames - timeline.FrameCount, VideoEncoder.TailFrames(timeline));
    }

    [Fact]
    public void The_presentation_sets_the_fades_of_each_scene_that_does_not_set_its_own()
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 200, height: 100, fps: 10, fadeIn: 0.5, fadeOut: 0.5 });
            scene('one', s => { s.wait(1); });
            scene('two', { fadeIn: 0, fadeOut: 2 }, s => { s.wait(1); });
            """);

        Assert.Equal((0.5, 0.5, 1.5), (timeline.Scenes[0].FadeIn, timeline.Scenes[0].FadeOut, timeline.Scenes[0].End));
        Assert.Equal((0.0, 2.0, 4.5), (timeline.Scenes[1].FadeIn, timeline.Scenes[1].FadeOut, timeline.Scenes[1].End));
    }

    [Fact]
    public void A_hold_mark_at_the_end_of_the_content_is_before_the_fade_out()
    {
        var session = new PreviewSession(() => Header + "scene('one', { fadeOut: 1 }, s => { s.rect({ x: 100, y: 50, fill: '#ff0000' }); s.wait(1); s.waitForInput(); });");

        session.Continue();
        session.Advance(1.5);

        Assert.True(session.Holding);
        Assert.Equal(255, Red(session.Timeline, session.FrameTime));
    }

    [Fact]
    public void A_jump_at_the_end_of_a_scene_occurs_after_the_fade_out()
    {
        var timeline = ScriptHost.Record(Header + """
            scene('menu', s => { s.wait(1); });
            scene('topic', { fadeOut: 0.5 }, s => { s.wait(1); s.goTo('menu'); });
            """);

        Assert.Equal(new Mark(MarkKind.Jump, 2.5, Target: "menu"), timeline.Marks[0]);
    }

    [Fact]
    public void A_scene_with_no_body_gives_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record("scene('one');"));

        Assert.Contains("scene()", error.Message);
    }

    [Fact]
    public void A_bundle_keeps_the_fades_of_a_scene()
    {
        var script = ScriptHost.Record(Header + "scene('one', { fadeIn: 0.5, fadeOut: 0.5 }, s => { s.rect({ x: 100, y: 50, fill: '#ff0000' }); s.wait(1); });");
        Bundle.Write(script, _folder);
        var bundle = Bundle.Read(_folder);

        Assert.Equal((0.5, 0.5), (bundle.Scenes[0].FadeIn, bundle.Scenes[0].FadeOut));
        Assert.Equal(Red(script, 0.2), Red(bundle, 0.2));
        Assert.InRange(Red(bundle, 1.3), 60, 68);
    }
}
