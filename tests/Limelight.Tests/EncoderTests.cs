using System.Diagnostics;
using Limelight.Core;

namespace Limelight.Tests;

public class EncoderTests(MediaFolder media) : IClassFixture<MediaFolder>, IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-encoder").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string GplBuild = """
        Encoders:
         V..... = Video
         ------
         V....D libx264              libx264 H.264 / AVC / MPEG-4 AVC / MPEG-4 part 10 (codec h264)
         V....D h264_videotoolbox    VideoToolbox H.264 Encoder (codec h264)
         V.S..D mpeg4                MPEG-4 part 2
         A....D aac                  AAC (Advanced Audio Coding)
         A....D libopus              libopus Opus (codec opus)
        """;

    private const string LgplBuild = """
        Encoders:
         V....D libopenh264          OpenH264 H.264 / AVC / MPEG-4 AVC / MPEG-4 part 10 (codec h264)
         V....D h264_mf              H264 via MediaFoundation (codec h264)
         V.S..D mpeg4                MPEG-4 part 2
         A..X.D opus                 Opus
        """;

    public static TheoryData<string> H264OnThisComputer() => [.. Encoders.H264];

    public static TheoryData<string> BundleEncodersOnThisComputer() => [.. Encoders.Bundle];

    [Fact]
    public void The_encoder_list_of_ffmpeg_gives_the_encoder_names()
    {
        var names = Encoders.Parse(GplBuild);

        Assert.Equal(["libx264", "h264_videotoolbox", "mpeg4", "aac", "libopus"], names);
    }

    [Fact]
    public void Libx264_is_the_first_choice_and_a_build_with_no_libx264_uses_a_different_encoder()
    {
        Assert.Equal("libx264", Encoders.SelectH264(Encoders.Parse(GplBuild)));
        Assert.Equal("libopenh264", Encoders.SelectH264(Encoders.Parse(LgplBuild)));
        Assert.Null(Encoders.SelectH264(Encoders.Parse(" V.S..D mpeg4                MPEG-4 part 2")));
        // The encoder of Windows is good for the MP4, but not for a bundle video.
        Assert.Equal("h264_mf", Encoders.SelectH264(new HashSet<string> { "h264_mf", "mpeg4" }));
        Assert.Null(Encoders.SelectForBundle(new HashSet<string> { "h264_mf", "mpeg4" }));
        Assert.Equal("libx264", Encoders.SelectForBundle(new HashSet<string> { "h264_mf", "libx264" }));
    }

    [Fact]
    public void This_computer_has_an_h264_encoder()
    {
        Assert.NotEmpty(Encoders.H264);
    }

    [Theory]
    [MemberData(nameof(BundleEncodersOnThisComputer))]
    public void Each_h264_encoder_of_this_computer_makes_a_bundle_video_that_the_live_player_reads(string encoder)
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 200, height: 100, fps: 10 });
            scene('one', s => { s.video('red-blue.mp4', { x: 100, y: 50, width: 128, loop: true }); s.wait(1); });
            """, media.Path);
        var path = Path.Combine(_folder, encoder + H264Video.Extension);

        H264Video.Encode(timeline.Scenes[0].Nodes[0], timeline.Fps, path, encoder);
        using var video = new H264Video(path);

        // The source is red for one second, then blue for one second.
        Assert.Equal(20, video.Count);
        Assert.True(video.Frame(3).GetPixel(64, 32) is { Red: > 200, Blue: < 60 });
        Assert.True(video.Frame(16).GetPixel(64, 32) is { Blue: > 200, Red: < 60 });
        Assert.True(video.Frame(7).GetPixel(64, 32) is { Red: > 200, Blue: < 60 });
        Assert.True(video.Frame(0).GetPixel(64, 32) is { Red: > 200, Blue: < 60 });
    }

    [Theory]
    [MemberData(nameof(H264OnThisComputer))]
    [InlineData(Encoders.Mpeg4)]
    public void Each_video_encoder_makes_an_mp4_that_ffmpeg_reads(string encoder)
    {
        var arguments = Encoders.ForMp4(128, 64, 10, encoder);
        var path = Path.Combine(_folder, encoder + ".mp4");

        Tools.RunFfmpeg(["-f", "lavfi", "-i", "color=red:d=1:s=128x64:r=10", .. arguments, path]);

        var start = new ProcessStartInfo("ffprobe") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in (string[])["-v", "error", "-count_frames", "-show_entries", "stream=nb_read_frames", "-of", "csv=p=0", path])
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        Assert.Equal("10", process.StandardOutput.ReadToEnd().Trim());
    }
}
