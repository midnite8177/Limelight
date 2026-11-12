using System.Diagnostics;
using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class AudioTests(MediaFolder media) : IClassFixture<MediaFolder>
{
    private const double Loud = 1500, Silent = 30;

    private Timeline Record(string body) => ScriptHost.Record(
        "presentation({ width: 64, height: 32, fps: 10 });\nscene('one', s => {\n" + body + "\n});", media.Path);

    /// <summary>The loudness of the mix between two times, as the root mean square of the samples.</summary>
    private static double Level(byte[] pcm, double from, double to)
    {
        int first = (int)(from * AudioMix.SampleRate) * AudioMix.Channels, last = (int)(to * AudioMix.SampleRate) * AudioMix.Channels;
        double sum = 0;
        for (var i = first; i < last; i++)
        {
            var sample = BitConverter.ToInt16(pcm, i * 2);
            sum += (double)sample * sample;
        }
        return Math.Sqrt(sum / (last - first));
    }

    [Fact]
    public void A_timeline_with_no_clips_has_no_samples()
    {
        Assert.Empty(AudioMix.Pcm(Record("s.video('red-tone.mp4'); s.wait(2);")));
    }

    [Fact]
    public void The_mix_has_the_duration_of_the_timeline()
    {
        var pcm = AudioMix.Pcm(Record("s.audio('beep.wav'); s.wait(3);"));

        Assert.Equal(3 * AudioMix.SampleRate * AudioMix.Channels * 2, pcm.Length);
    }

    [Fact]
    public void A_clip_starts_at_the_cursor_and_does_not_move_the_cursor()
    {
        var timeline = Record("s.wait(1); s.audio('beep.wav'); s.wait(2);");
        var pcm = AudioMix.Pcm(timeline);

        Assert.Equal(3, timeline.Duration);
        Assert.InRange(Level(pcm, 0.1, 0.9), 0, Silent);
        Assert.InRange(Level(pcm, 1.1, 1.4), Loud, short.MaxValue);
        Assert.InRange(Level(pcm, 1.6, 2.9), 0, Silent);
    }

    [Fact]
    public void A_clip_with_a_loop_starts_its_source_part_again_until_the_timeline_ends()
    {
        var pcm = AudioMix.Pcm(Record("s.audio('beep.wav', { loop: true }); s.wait(3);"));

        Assert.InRange(Level(pcm, 1.1, 1.4), Loud, short.MaxValue);
        Assert.InRange(Level(pcm, 1.6, 1.9), 0, Silent);
        Assert.InRange(Level(pcm, 2.1, 2.4), Loud, short.MaxValue);
    }

    [Fact]
    public void A_clip_with_a_duration_stops_after_that_duration()
    {
        var pcm = AudioMix.Pcm(Record("s.audio('beep.wav', { loop: true, duration: 1.5 }); s.wait(3);"));

        Assert.InRange(Level(pcm, 1.1, 1.4), Loud, short.MaxValue);
        Assert.InRange(Level(pcm, 2.1, 2.4), 0, Silent);
    }

    [Fact]
    public void A_clip_plays_only_the_part_between_its_start_and_its_end()
    {
        var pcm = AudioMix.Pcm(Record("s.audio('beep.wav', { start: 0.25, end: 0.75 }); s.wait(2);"));

        Assert.InRange(Level(pcm, 0.05, 0.2), Loud, short.MaxValue);
        Assert.InRange(Level(pcm, 0.3, 1.9), 0, Silent);
    }

    [Fact]
    public void The_volume_changes_the_loudness()
    {
        var full = Level(AudioMix.Pcm(Record("s.audio('beep.wav'); s.wait(1);")), 0.1, 0.4);
        var half = Level(AudioMix.Pcm(Record("s.audio('beep.wav', { volume: 0.5 }); s.wait(1);")), 0.1, 0.4);

        Assert.Equal(0.5, half / full, 2);
    }

    [Fact]
    public void A_fade_in_starts_the_clip_at_a_low_level()
    {
        var pcm = AudioMix.Pcm(Record("s.audio('red-tone.mp4', { fadeIn: 1, fadeOut: 0.5 }); s.wait(2);"));

        Assert.True(Level(pcm, 0, 0.2) < Level(pcm, 1.1, 1.4) / 3);
        Assert.True(Level(pcm, 1.8, 2) < Level(pcm, 1.1, 1.4) / 3);
    }

    [Fact]
    public void Two_clips_at_the_same_time_are_louder_than_one()
    {
        var one = Level(AudioMix.Pcm(Record("s.audio('beep.wav'); s.wait(1);")), 0.1, 0.4);
        var two = Level(AudioMix.Pcm(Record("s.audio('beep.wav'); s.audio('beep.wav'); s.wait(1);")), 0.1, 0.4);

        Assert.Equal(2, two / one, 1);
    }

    [Fact]
    public void An_audio_clip_can_use_the_audio_of_a_video_file()
    {
        var pcm = AudioMix.Pcm(Record("s.audio('red-tone.mp4'); s.wait(1);"));

        Assert.InRange(Level(pcm, 0.1, 0.9), Loud, short.MaxValue);
    }

    [Fact]
    public void A_video_node_with_its_audio_on_sounds_until_its_scene_ends()
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 64, height: 32, fps: 10 });
            scene('one', s => { s.wait(1); s.video('red-tone.mp4', { audio: true, loop: true }); s.wait(3); });
            scene('two', s => { s.wait(1); });
            """, media.Path);
        var pcm = AudioMix.Pcm(timeline);

        Assert.InRange(Level(pcm, 0.1, 0.9), 0, Silent);
        Assert.InRange(Level(pcm, 1.1, 3.9), Loud, short.MaxValue);
        Assert.InRange(Level(pcm, 4.1, 4.9), 0, Silent);
    }

    [Theory]
    [InlineData("s.audio('red-blue.mp4');", "no audio stream")]
    [InlineData("s.audio('beep.wav', { volume: -1 });", "volume")]
    [InlineData("s.audio('beep.wav', { start: 1, end: 0.5 });", "audio()")]
    public void An_audio_error_names_its_cause(string body, string expected)
    {
        var error = Assert.Throws<ScriptException>(() => Record(body));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void Render_writes_an_audio_stream_with_the_duration_of_the_video()
    {
        var folder = Directory.CreateTempSubdirectory("limelight-test").FullName;
        try
        {
            var script = Path.Combine(folder, "deck.js");
            File.WriteAllText(script, $$"""
                presentation({ width: 64, height: 32, fps: 10 });
                scene('one', s => { s.audio({{JsonSerializer.Serialize(Path.Combine(media.Path, "beep.wav"))}}, { loop: true }); s.rect(); s.wait(2); });
                """);
            var video = Path.Combine(folder, "out.mp4");

            Assert.Equal(0, Cli.Run(["render", script, "-o", video], new StringWriter(), new StringWriter()));

            var start = new ProcessStartInfo("ffprobe", $"-v error -show_entries stream=codec_type,duration -of json \"{video}\"") { RedirectStandardOutput = true, UseShellExecute = false };
            using var process = Process.Start(start)!;
            using var json = JsonDocument.Parse(process.StandardOutput.ReadToEnd());
            var streams = json.RootElement.GetProperty("streams").EnumerateArray().ToArray();
            var audio = streams.Single(s => s.GetProperty("codec_type").GetString() == "audio");
            Assert.Equal(2, double.Parse(audio.GetProperty("duration").GetString()!, System.Globalization.CultureInfo.InvariantCulture), 1);
            Assert.Contains(streams, s => s.GetProperty("codec_type").GetString() == "video");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
