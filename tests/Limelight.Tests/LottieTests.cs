using Limelight.Core;

namespace Limelight.Tests;

public class LottieTests : IDisposable
{
    private static readonly string Examples = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples");
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-lottie").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Timeline Record(string options = "", string wait = "s.wait(4);") => ScriptHost.Record(
        $"presentation({{ width: 400, height: 400, fps: 10, background: '#000000' }});\nscene('a', s => {{ s.lottie('assets/spin.json', {{ x: 200, y: 200{options} }}); {wait} }});", Examples);

    private static byte[] Frame(Timeline timeline, double time, double drift = 0)
    {
        using var frames = new FrameRenderer(timeline);
        return frames.Render(time, drift).ToArray();
    }

    /// <summary>The color of a pixel of a frame.</summary>
    private static (byte, byte, byte) Pixel(byte[] frame, int x, int y) => (frame[(y * 400 + x) * 4], frame[(y * 400 + x) * 4 + 1], frame[(y * 400 + x) * 4 + 2]);

    [Fact]
    public void A_lottie_node_has_the_size_and_the_duration_of_its_file()
    {
        var node = Record().Scenes[0].Nodes[0];

        Assert.Equal((NodeKind.Lottie, 400.0, 400.0, 2.0), (node.Kind, node.Width, node.Height, node.SourceEnd));
    }

    [Fact]
    public void The_animation_plays_from_the_cursor_and_its_last_frame_stays()
    {
        var timeline = Record();

        // The white dot is at the top at the start, at the bottom after one second, and at the top again at the end.
        Assert.Equal((255, 255, 255), Pixel(Frame(timeline, 0), 200, 90));
        Assert.Equal((255, 255, 255), Pixel(Frame(timeline, 1), 200, 310));
        Assert.NotEqual((255, 255, 255), Pixel(Frame(timeline, 1), 200, 90));
        Assert.Equal(Frame(timeline, 2.5), Frame(timeline, 3.5));
    }

    [Fact]
    public void A_loop_starts_the_animation_again_and_a_part_plays_only_that_part()
    {
        var loop = Record(", loop: true");
        var part = Record(", start: 1, end: 1.5");

        Assert.Equal(Frame(loop, 1), Frame(loop, 3));
        // The part starts with the dot at the bottom, which is the picture of the file at one second.
        Assert.Equal((255, 255, 255), Pixel(Frame(part, 0), 200, 310));
        Assert.Equal(Frame(part, 2), Frame(part, 3));
    }

    [Fact]
    public void A_width_makes_the_animation_smaller_with_the_same_shape()
    {
        var timeline = Record(", width: 100");
        var node = timeline.Scenes[0].Nodes[0];
        var frame = Frame(timeline, 0);

        Assert.Equal((100.0, 100.0), (node.Width, node.Height));
        // The green box is in the 100 pixels around the center, and the frame around it is black.
        Assert.Equal((0, 0, 0), Pixel(frame, 100, 200));
        Assert.True(Pixel(frame, 200, 215).Item2 > 200);
    }

    [Fact]
    public void An_ambient_animation_continues_while_the_playback_waits()
    {
        var timeline = Record(", loop: true, ambient: true");

        Assert.Equal(Frame(timeline, 1), Frame(timeline, 0, drift: 1));
        Assert.NotEqual(Frame(timeline, 0), Frame(timeline, 0, drift: 1));
    }

    [Fact]
    public void A_file_that_is_not_a_lottie_animation_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record(
            "presentation({ width: 400, height: 400 });\nscene('a', s => { s.lottie('promo.js'); });", Examples));

        Assert.Contains("is not a Lottie animation that Limelight can play", error.Message);
    }

    [Fact]
    public void A_bundle_keeps_the_animation()
    {
        var timeline = Record(", loop: true");
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(timeline, file);

        var read = Bundle.Read(file);

        Assert.Equal(NodeKind.Lottie, read.Scenes[0].Nodes[0].Kind);
        Assert.Equal(Frame(timeline, 0.7), Frame(read, 0.7));
    }

    [Fact]
    public void A_group_has_the_lottie_function_and_many_renderers_give_the_frames_of_one()
    {
        var timeline = ScriptHost.Record(
            "presentation({ width: 400, height: 400, fps: 10, background: '#000000' });\nscene('a', s => { const g = s.group({ x: 200, y: 200, rotation: 20 }); g.lottie('assets/spin.json', { width: 300, loop: true }); s.wait(4); });", Examples);
        List<string> Hashes(int workers)
        {
            var hashes = new List<string>();
            ParallelFrames.Draw(timeline, Enumerable.Range(0, timeline.FrameCount).Select(frame => ((double)frame / timeline.Fps, 0.0)).ToArray(), captions: false, live: false,
                pixels => hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels))), workers);
            return hashes;
        }

        Assert.Same(timeline.Scenes[0].Nodes[0], timeline.Scenes[0].Nodes[1].Parent);
        Assert.Equal(Hashes(1), Hashes(4));
    }
}
