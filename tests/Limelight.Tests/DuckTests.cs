using System.Diagnostics;
using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class DuckTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-duck").FullName;

    public DuckTests()
    {
        var start = new ProcessStartInfo("ffmpeg") { RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in (string[])["-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=440:duration=8", Path.Combine(_folder, "music.wav")]) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        process.StandardError.ReadToEnd();
        process.WaitForExit();
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>A speech engine for tests: a command that writes 1.5 seconds of silence, thus the mix has only the music.</summary>
    private static readonly string Engine = JsonSerializer.Serialize("ffmpeg -v error -y -f lavfi -i anullsrc=r=48000:cl=mono -t 1.5 {out}");

    private Timeline Record(string body, string settings = "") => ScriptHost.Record(
        $"presentation({{ width: 400, height: 200, fps: 10, speech: {Engine}{settings} }});\nscene('one', s => {{\n{body}\n}});", _folder);

    private static double Level(byte[] pcm, double from, double to)
    {
        double sum = 0;
        int first = (int)(from * AudioMix.SampleRate) * 4, last = (int)(to * AudioMix.SampleRate) * 4;
        for (var i = first; i < last; i += 2) sum += Math.Pow(BitConverter.ToInt16(pcm, i), 2);
        return Math.Sqrt(sum / ((last - first) / 2));
    }

    private const string Body = "s.audio('music.wav'DUCK); s.wait(2); s.say('One two three.'); s.wait(3);";

    [Fact]
    public void Music_goes_down_while_a_sentence_sounds_and_comes_back_after_it()
    {
        var pcm = AudioMix.Pcm(Record(Body.Replace("DUCK", "")));

        double before = Level(pcm, 1, 1.9), during = Level(pcm, 2.5, 3.4), after = Level(pcm, 4.6, 5.5);
        Assert.InRange(during / before, 0.33, 0.37);
        Assert.InRange(after / before, 0.98, 1.02);
        // The change is not a step: in the middle of the way down, the level is between the two.
        Assert.InRange(Level(pcm, 2.1, 2.15) / before, 0.45, 0.9);
    }

    [Fact]
    public void A_clip_and_a_presentation_set_how_much_the_music_goes_down()
    {
        var kept = AudioMix.Pcm(Record(Body.Replace("DUCK", ", { duck: 1 }")));
        var low = AudioMix.Pcm(Record(Body.Replace("DUCK", ""), ", duck: 0.1"));

        Assert.InRange(Level(kept, 2.5, 3.4) / Level(kept, 1, 1.9), 0.98, 1.02);
        Assert.InRange(Level(low, 2.5, 3.4) / Level(low, 1, 1.9), 0.08, 0.12);
        Assert.Contains("The duck value must be from 0 to 1", Assert.Throws<ScriptException>(() => Record(Body.Replace("DUCK", ", { duck: 2 }"))).Message);
    }

    [Fact]
    public void A_bundle_keeps_the_speech_clips_and_the_duck_values()
    {
        var timeline = Record(Body.Replace("DUCK", ", { duck: 0.5 }"), ", loudness: -16");
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(timeline, file);

        var read = Bundle.Read(file);

        Assert.Equal([(false, 0.5), (true, 1.0)], read.Audio.Select(c => (c.Speech, c.Duck)));
        Assert.Equal(-16, read.Loudness);
        var pcm = AudioMix.Pcm(read);
        Assert.InRange(Level(pcm, 2.5, 3.4) / Level(pcm, 1, 1.9), 0.45, 0.55);
    }

    [Fact]
    public void The_loudness_setting_changes_the_level_of_the_audio_in_the_mp4()
    {
        double Loudness(string settings, string name)
        {
            var video = Path.Combine(_folder, name);
            VideoEncoder.Encode(Record("s.audio('music.wav', { volume: 0.05 }); s.wait(6);", settings), video);
            var start = new ProcessStartInfo("ffmpeg") { RedirectStandardError = true, UseShellExecute = false };
            foreach (var argument in (string[])["-hide_banner", "-i", video, "-af", "volumedetect", "-f", "null", "-"]) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var text = process.StandardError.ReadToEnd();
            process.WaitForExit();
            return double.Parse(System.Text.RegularExpressions.Regex.Match(text, @"mean_volume: (-?[\d.]+) dB").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        var plain = Loudness("", "plain.mp4");
        var loud = Loudness(", loudness: -16", "loud.mp4");

        Assert.True(plain < -25, $"The level with no setting is {plain} dB.");
        Assert.InRange(loud, -22, -12);
        Assert.Contains("The loudness is in LUFS", Assert.Throws<ScriptException>(() => Record("s.wait(1);", ", loudness: 16")).Message);
    }
}
