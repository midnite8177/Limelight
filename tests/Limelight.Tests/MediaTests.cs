using System.Diagnostics;
using Limelight.Core;
using SkiaSharp;

namespace Limelight.Tests;

/// <summary>
/// A folder with these files. green.png is a green image of 40 by 20. red-blue.mp4 is a video of 64 by 32 with no
/// audio that is red for one second, then blue for one second. beep.wav is a tone for 0.5 seconds, then silence for
/// 0.5 seconds. red-tone.mp4 is a red video with a tone for two seconds.
/// </summary>
public sealed class MediaFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("limelight-media").FullName;

    public MediaFolder()
    {
        using (var bitmap = new SKBitmap(40, 20))
        {
            bitmap.Erase(new SKColor(0, 255, 0));
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            System.IO.File.WriteAllBytes(File("green.png"), data.ToArray());
        }

        Ffmpeg("-f", "lavfi", "-i", "color=red:d=1:s=64x32:r=10", "-f", "lavfi", "-i", "color=blue:d=1:s=64x32:r=10",
            "-filter_complex", "concat=n=2", "-pix_fmt", "yuv420p", File("red-blue.mp4"));
        Ffmpeg("-f", "lavfi", "-i", "sine=frequency=440:duration=0.5", "-af", "apad=whole_dur=1", File("beep.wav"));
        Ffmpeg("-f", "lavfi", "-i", "color=red:d=2:s=64x32:r=10", "-f", "lavfi", "-i", "sine=frequency=440:duration=2",
            "-pix_fmt", "yuv420p", "-shortest", File("red-tone.mp4"));
    }

    private string File(string name) => System.IO.Path.Combine(Path, name);

    private static void Ffmpeg(params string[] arguments)
    {
        var start = new ProcessStartInfo("ffmpeg") { RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in (string[])["-v", "error", "-y", .. arguments]) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException(errors);
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}

public class MediaTests(MediaFolder media) : IClassFixture<MediaFolder>
{
    private enum Hue { Red, Green, Blue, Black }

    private Timeline Record(string body) => ScriptHost.Record(
        "presentation({ width: 200, height: 100, fps: 10 });\nscene('one', s => {\n" + body + "\n});", media.Path);

    private static Hue Pixel(Timeline timeline, double time, int x = 100, int y = 50)
    {
        using var renderer = new FrameRenderer(timeline);
        return Pixel(renderer, timeline, time, x, y);
    }

    private static Hue Pixel(FrameRenderer renderer, Timeline timeline, double time, int x = 100, int y = 50)
    {
        var pixels = renderer.Render(time);
        var i = (y * timeline.Width + x) * 4;
        var (r, g, b) = (pixels[i], pixels[i + 1], pixels[i + 2]);
        return r > 180 && b < 80 ? Hue.Red : b > 180 && r < 80 ? Hue.Blue : g > 180 ? Hue.Green : Hue.Black;
    }

    [Fact]
    public void An_image_with_no_size_has_the_size_of_its_file()
    {
        var timeline = Record("s.image('green.png', { x: 100, y: 50 }); s.wait(1);");

        Assert.Equal(Hue.Green, Pixel(timeline, 0, 81, 41));
        Assert.Equal(Hue.Green, Pixel(timeline, 0, 118, 58));
        Assert.Equal(Hue.Black, Pixel(timeline, 0, 78, 50));
        Assert.Equal(Hue.Black, Pixel(timeline, 0, 100, 38));
    }

    [Fact]
    public void An_image_with_one_side_keeps_its_shape()
    {
        var timeline = Record("s.image('green.png', { x: 100, y: 50, width: 160 }); s.wait(1);");

        var node = timeline.Scenes[0].Nodes[0];
        Assert.Equal(80, node.Height);
        Assert.Equal(Hue.Green, Pixel(timeline, 0, 25, 15));
    }

    [Fact]
    public void An_image_needs_no_options()
    {
        var timeline = Record("s.image('green.png'); s.wait(1);");

        Assert.Equal(Hue.Green, Pixel(timeline, 0, 5, 5));
    }

    [Fact]
    public void A_video_plays_from_the_time_where_the_script_adds_it()
    {
        var timeline = Record("s.wait(1); s.video('red-blue.mp4', { x: 100, y: 50 }); s.wait(3);");

        Assert.Equal(Hue.Black, Pixel(timeline, 0.5, 5, 5));
        Assert.Equal(Hue.Red, Pixel(timeline, 1.5));
        Assert.Equal(Hue.Blue, Pixel(timeline, 2.5));
    }

    [Fact]
    public void A_video_with_no_loop_keeps_its_last_frame()
    {
        var timeline = Record("s.video('red-blue.mp4', { x: 100, y: 50 }); s.wait(5);");

        Assert.Equal(Hue.Blue, Pixel(timeline, 4.5));
    }

    [Fact]
    public void A_video_with_a_loop_starts_its_part_again()
    {
        var timeline = Record("s.video('red-blue.mp4', { x: 100, y: 50, loop: true }); s.wait(5);");

        Assert.Equal(Hue.Red, Pixel(timeline, 2.5));
        Assert.Equal(Hue.Blue, Pixel(timeline, 3.5));
    }

    [Fact]
    public void A_video_plays_only_the_part_between_its_start_and_its_end()
    {
        var timeline = Record("s.video('red-blue.mp4', { x: 100, y: 50, start: 1.2, end: 1.7, loop: true }); s.wait(5);");

        Assert.Equal(Hue.Blue, Pixel(timeline, 0));
        Assert.Equal(Hue.Blue, Pixel(timeline, 3.3));
    }

    [Fact]
    public void One_renderer_gives_the_same_frames_in_sequence_and_out_of_sequence()
    {
        var timeline = Record("s.video('red-blue.mp4', { x: 100, y: 50, loop: true }); s.wait(5);");
        using var renderer = new FrameRenderer(timeline);

        Hue[] forward = [.. Enumerable.Range(0, 45).Select(i => Pixel(renderer, timeline, i / 10.0))];
        Assert.Equal(Hue.Red, forward[5]);
        Assert.Equal(Hue.Blue, forward[15]);
        Assert.Equal(Hue.Red, forward[25]);
        Assert.Equal(Hue.Blue, forward[35]);

        Assert.Equal(Hue.Blue, Pixel(renderer, timeline, 1.5));
        Assert.Equal(Hue.Red, Pixel(renderer, timeline, 0.2));
        Assert.Equal(Hue.Blue, Pixel(renderer, timeline, 3.8));
    }

    [Fact]
    public void The_fast_video_path_of_the_preview_gives_the_same_frames_in_sequence_and_out_of_sequence()
    {
        var timeline = Record("s.video('red-blue.mp4', { x: 100, y: 50, start: 0.5, end: 1.5, loop: true }); s.wait(5);");
        using var exact = new FrameRenderer(timeline);
        using var fast = new FrameRenderer(timeline) { FastVideo = true };
        fast.Prepare();

        // The part is red for 0.5 seconds, then blue for 0.5 seconds, again and again.
        foreach (var time in (double[])[0.2, 0.7, 1.2, 1.7, 4.7, 0.2, 3.1, 2.6])
            Assert.Equal(Pixel(exact, timeline, time), Pixel(fast, timeline, time));
        Assert.Equal(Hue.Red, Pixel(fast, timeline, 0.2));
        Assert.Equal(Hue.Blue, Pixel(fast, timeline, 4.7));
    }

    [Fact]
    public void The_fast_video_path_makes_its_copy_of_a_source_part_only_one_time()
    {
        var timeline = Record("s.video('red-blue.mp4', { x: 100, y: 50, width: 120, loop: true }); s.wait(1);");
        var node = timeline.Scenes[0].Nodes[0];

        var first = H264Video.Cached(node, timeline.Fps);
        var written = File.GetLastWriteTimeUtc(first);
        var second = H264Video.Cached(node, timeline.Fps);

        Assert.Equal(first, second);
        Assert.Equal(written, File.GetLastWriteTimeUtc(second));
    }

    [Fact]
    public void The_fast_video_path_makes_a_new_copy_when_the_source_file_changes()
    {
        var copy = Path.Combine(media.Path, "changes.mp4");
        File.Copy(Path.Combine(media.Path, "red-blue.mp4"), copy, overwrite: true);
        var timeline = Record("s.video('changes.mp4', { x: 100, y: 50 }); s.wait(1);");
        var before = H264Video.Cached(timeline.Scenes[0].Nodes[0], timeline.Fps);

        File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddMinutes(5));

        Assert.NotEqual(before, H264Video.Cached(timeline.Scenes[0].Nodes[0], timeline.Fps));
    }

    [Fact]
    public void A_video_fills_the_size_that_the_script_gives()
    {
        var timeline = Record("s.video('red-blue.mp4', { x: 100, y: 50, width: 200 }); s.wait(1);");

        Assert.Equal(100, timeline.Scenes[0].Nodes[0].Height);
        Assert.Equal(Hue.Red, Pixel(timeline, 0.5, 3, 3));
        Assert.Equal(Hue.Red, Pixel(timeline, 0.5, 196, 96));
    }

    [Theory]
    [InlineData("s.image('nothing.png', {});", "nothing.png")]
    [InlineData("s.video('green.png', { start: 2, end: 1 });", "video()")]
    public void An_asset_error_names_its_cause(string body, string expected)
    {
        var error = Assert.Throws<ScriptException>(() => Record(body));
        Assert.Contains(expected, error.Message);
    }
}
