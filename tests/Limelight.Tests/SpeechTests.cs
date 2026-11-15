using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class SpeechTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-speech").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Log => Path.Combine(_folder, "calls.txt");

    /// <summary>A speech engine for tests: a command that writes a tone of 1.5 seconds and one line into a log.</summary>
    // The engine writes one line to a log for each call, then makes a tone. The command program of Windows has
    // a different form for two commands in one line and for a path in quotes.
    private string Engine => JsonSerializer.Serialize(OperatingSystem.IsWindows()
        ? $"echo call >> \"{Log}\" & ffmpeg -v error -y -f lavfi -i sine=frequency=300:duration=1.5 \"{{out}}\""
        : $"echo call >> '{Log}'; ffmpeg -v error -y -f lavfi -i sine=frequency=300:duration=1.5 {{out}}");

    private Timeline Record(string body, string? engine = null) => ScriptHost.Record(
        $"presentation({{ width: 400, height: 200, fps: 10, speech: {engine ?? Engine} }});\nscene('one', s => {{\n{body}\n}});");

    private static double Level(byte[] pcm, double from, double to)
    {
        double sum = 0;
        int first = (int)(from * AudioMix.SampleRate) * 4, last = (int)(to * AudioMix.SampleRate) * 4;
        for (var i = first; i < last; i += 2) sum += Math.Pow(BitConverter.ToInt16(pcm, i), 2);
        return Math.Sqrt(sum / ((last - first) / 2));
    }

    [Fact]
    public void Say_adds_the_speech_and_a_caption_and_moves_the_cursor_by_the_speech_and_a_pause()
    {
        var timeline = Record("s.wait(1); s.say('The script runs one time.'); s.wait(1);");

        var clip = Assert.Single(timeline.Audio);
        Assert.Equal((1.0, 1.5), (clip.Time, clip.Duration));
        Assert.Equal([new Caption("The script runs one time.", 1, 2.5)], timeline.Captions);
        Assert.Equal(1 + 1.5 + 0.3 + 1, timeline.Duration, 6);

        var pcm = AudioMix.Pcm(timeline);
        Assert.True(Level(pcm, 0.1, 0.9) < 30);
        Assert.True(Level(pcm, 1.1, 2.4) > 1500);
        Assert.True(Level(pcm, 2.6, 3.7) < 30);
    }

    [Fact]
    public void The_body_of_a_say_call_runs_at_the_start_of_the_sentence()
    {
        var timeline = Record("""
            const title = s.text('Title', { opacity: 0 });
            s.say('The title comes in.', () => { s.play(title.to({ opacity: 1 }, 1, 'linear')); });
            """);

        Assert.Equal(0.5, timeline.Scenes[0].Nodes[0].Value(Node.Opacity, 0.5), 6);
        Assert.Equal(1.8, timeline.Duration, 6);
    }

    [Fact]
    public void A_body_that_is_longer_than_the_sentence_sets_the_cursor()
    {
        var timeline = Record("s.say('A short sentence.', () => { s.wait(4); }); s.say('The next sentence.');");

        Assert.Equal(4, timeline.Audio[1].Time);
        Assert.Equal(new Caption("A short sentence.", 0, 1.5), timeline.Captions[0]);
    }

    [Fact]
    public void Say_accepts_a_pause_and_a_volume()
    {
        var timeline = Record("s.say('One.', { pause: 1, volume: 0.5 }); s.say('Two.', { pause: 0 }, () => {});");

        Assert.Equal(0.5, timeline.Audio[0].Volume);
        Assert.Equal(2.5, timeline.Audio[1].Time);
        Assert.Equal(4, timeline.Duration, 6);
    }

    [Fact]
    public void A_sentence_that_did_not_change_makes_no_speech_again()
    {
        Record("s.say('The first sentence.'); s.say('The second sentence.');");
        Record("s.say('The first sentence.'); s.say('The second sentence.'); s.say('The third sentence.');");

        Assert.Equal(3, File.ReadAllLines(Log).Length);
    }

    [Fact]
    public void With_no_speech_say_keeps_the_caption_and_takes_its_duration_from_the_number_of_words()
    {
        var timeline = Record("s.say('This sentence has ten words and it has no speech.');", "'none'");

        Assert.Empty(timeline.Audio);
        Assert.Equal([new Caption("This sentence has ten words and it has no speech.", 0, 4)], timeline.Captions);
        Assert.Equal(4.3, timeline.Duration, 6);
    }

    [Fact]
    public void A_speech_engine_that_fails_gives_an_error_that_names_the_sentence()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.say('This sentence fails.');", "'echo broken >&2; exit 3; {out}'"));

        Assert.Contains("say()", error.Message);
        Assert.Contains("This sentence fails.", error.Message);
        Assert.Contains("broken", error.Message);
    }

    [Fact]
    public void A_speech_engine_gets_the_sentence_and_the_voice()
    {
        var copy = Path.Combine(_folder, "text.txt");
        // The engine writes the sentence and the voice to a file. Windows has no printf, thus PowerShell does it there.
        var engine = JsonSerializer.Serialize(OperatingSystem.IsWindows()
            ? $"powershell -NoProfile -Command \"[IO.File]::WriteAllText('{copy}', $env:LIMELIGHT_TEXT + '|' + $env:LIMELIGHT_VOICE); ffmpeg -v error -y -f lavfi -i sine=duration=1 '{{out}}'\""
            : $"printf '%s|%s' \"$LIMELIGHT_TEXT\" \"$LIMELIGHT_VOICE\" > '{copy}'; ffmpeg -v error -y -f lavfi -i sine=duration=1 {{out}}");

        ScriptHost.Record($"presentation({{ speech: {engine}, voice: 'Ava' }}); scene('one', s => {{ s.say(\"It's a sentence with a quote.\"); }});");

        Assert.Equal("It's a sentence with a quote.|Ava", File.ReadAllText(copy));
    }

    [Fact]
    public void An_empty_sentence_and_an_engine_that_is_not_valid_give_errors()
    {
        Assert.Contains("sentence", Assert.Throws<ScriptException>(() => Record("s.say('  ');")).Message);
        Assert.Contains("speech engine", Assert.Throws<ScriptException>(() => Record("s.say('Hello.');", "'robot'")).Message);
    }

    [Fact]
    public void The_speech_program_of_this_computer_makes_speech_if_the_computer_has_one()
    {
        // The speech program is a part of macOS. A computer with a different system needs no speech program for the tests.
        if (!OperatingSystem.IsMacOS()) return;

        var timeline = Record("s.say('Limelight makes a presentation from a script.');", "'auto'");

        var clip = Assert.Single(timeline.Audio);
        Assert.InRange(clip.Duration, 1.5, 5);
        Assert.True(Level(AudioMix.Pcm(timeline), 0.3, 1.5) > 300);
    }

    [Fact]
    public void The_speech_program_of_this_computer_says_a_sentence_that_starts_with_a_hyphen()
    {
        if (!OperatingSystem.IsMacOS()) return;

        var timeline = Record("s.say('-r is the first word of this sentence.');", "'auto'");

        Assert.InRange(Assert.Single(timeline.Audio).Duration, 1, 5);
    }

    [Fact]
    public void The_speech_rate_changes_the_duration_of_the_speech_of_this_computer()
    {
        if (!OperatingSystem.IsMacOS()) return;
        const string script = "presentation({ speechRate: RATE }); scene('one', s => { s.say('Limelight makes a presentation from a script.'); });";

        var slow = ScriptHost.Record(script.Replace("RATE", "120")).Audio[0].Duration;
        var fast = ScriptHost.Record(script.Replace("RATE", "300")).Audio[0].Duration;

        Assert.True(slow > fast * 1.5, $"The slow speech is {slow} seconds and the fast speech is {fast} seconds.");
    }

    [Fact]
    public void The_time_of_the_speech_engine_does_not_count_for_the_time_limit_of_the_script()
    {
        var slow = JsonSerializer.Serialize(OperatingSystem.IsWindows()
            ? "powershell -NoProfile -Command \"Start-Sleep -Milliseconds 2700; ffmpeg -v error -y -f lavfi -i sine=frequency=300:duration=0.5 '{out}'\""
            : "sleep 2.7; ffmpeg -v error -y -f lavfi -i sine=frequency=300:duration=0.5 {out}");
        var unique = Guid.NewGuid().ToString("N");

        var timeline = Record(string.Join("\n", Enumerable.Range(1, 4).Select(i => $"s.say('Sentence {i} of {unique}.');")), slow);

        Assert.Equal(4, timeline.Audio.Count);
    }

    [Fact]
    public void A_script_with_a_loop_that_has_no_end_stops_with_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record("while (true) {}"));

        Assert.Contains("more than 10 seconds", error.Message);
    }

    [Theory]
    [InlineData("osx-arm64", "say", "say")]
    [InlineData("osx-arm64", "", null)]
    [InlineData("win-x64", "", "powershell")]
    [InlineData("linux-x64", "", "piper")]
    [InlineData("linux-arm64", "espeak-ng", "piper")]
    [InlineData("linux-riscv64", "espeak-ng", "espeak-ng")]
    [InlineData("linux-riscv64", "espeak", "espeak")]
    [InlineData("linux-riscv64", "", null)]
    public void The_auto_engine_is_the_voice_of_the_computer_and_piper_on_linux(string platform, string program, string? engine)
    {
        Assert.Equal(engine, Speech.EngineFor(platform, name => name == program));
    }

    [Fact]
    public void A_bundle_holds_the_speech()
    {
        var script = Record("s.say('The script runs one time.');");
        var bundleFolder = Path.Combine(_folder, "bundle");
        Bundle.Write(script, bundleFolder);
        var bundle = Bundle.Read(bundleFolder);

        Assert.Equal(Path.GetFullPath(bundleFolder), Path.GetDirectoryName(Assert.Single(bundle.Audio).Source));
        Assert.True(Level(AudioMix.Pcm(bundle), 0.2, 1.3) > 1500);
        Assert.Equal(script.Captions, bundle.Captions);
    }
}
