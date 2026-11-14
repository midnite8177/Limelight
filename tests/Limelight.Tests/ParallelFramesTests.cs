using System.Security.Cryptography;
using Limelight.Core;

namespace Limelight.Tests;

public class ParallelFramesTests
{
    private static string Examples => Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples");

    /// <summary>The hash of each frame, in the sequence that the write function got them.</summary>
    private static List<string> Hashes(Timeline timeline, int workers, int step = 1)
    {
        var frames = Enumerable.Range(0, timeline.FrameCount).Where(i => i % step == 0).Select(i => ((double)i / timeline.Fps, 0.0)).ToArray();
        var hashes = new List<string>();
        ParallelFrames.Draw(timeline, frames, captions: false, live: false, pixels => hashes.Add(Convert.ToHexString(SHA256.HashData(pixels))), workers);
        return hashes;
    }

    [Theory]
    [InlineData("parts.js")]
    [InlineData("moves.js")]
    [InlineData("layers.js")]
    [InlineData("shader.js")]
    [InlineData("look.js")]
    [InlineData("cube.js")]
    public void Many_renderers_give_the_same_frames_in_the_same_sequence_as_one_renderer(string name)
    {
        var timeline = ScriptHost.Record(File.ReadAllText(Path.Combine(Examples, name)), Examples);

        var one = Hashes(timeline, workers: 1, step: 5);
        var many = Hashes(timeline, workers: 6, step: 5);

        Assert.NotEmpty(one);
        Assert.Equal(one, many);
    }

    [Fact]
    public void A_timeline_with_a_video_has_four_renderers_at_most_and_a_short_timeline_has_few()
    {
        var video = ScriptHost.Record(File.ReadAllText(Path.Combine(Examples, "media.js")), Examples);
        var plain = ScriptHost.Record("presentation({ width: 400, height: 200, fps: 10 }); scene('one', s => { s.rect(); s.wait(60); });");

        Assert.InRange(ParallelFrames.Workers(video, 1000), 1, 4);
        Assert.Equal(1, ParallelFrames.Workers(plain, 10));
        Assert.InRange(ParallelFrames.Workers(plain, 600), 1, 8);
    }

    [Fact]
    public void A_fault_of_the_write_function_stops_the_render_with_that_fault()
    {
        var timeline = ScriptHost.Record("presentation({ width: 400, height: 200, fps: 10 }); scene('one', s => { s.rect(); s.wait(30); });");
        var frames = Enumerable.Range(0, 300).Select(i => (i / 10.0, 0.0)).ToArray();
        var count = 0;

        var error = Assert.Throws<IOException>(() => ParallelFrames.Draw(timeline, frames, false, false, _ =>
        {
            if (++count == 20) throw new IOException("The encoder closed its input.");
        }, workers: 4));

        Assert.Equal("The encoder closed its input.", error.Message);
        Assert.Equal(20, count);
    }
}
