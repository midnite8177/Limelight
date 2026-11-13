using Limelight.Core;

namespace Limelight.Tests;

public class PiperTests
{
    /// <summary>A small voice, thus the first run of the tests downloads only 20 MB.</summary>
    private const string Voice = "en_US-amy-low-int8";

    private static Timeline Record(string settings, string sentence = "Limelight makes a presentation from a script.") => ScriptHost.Record(
        $"presentation({{ width: 400, height: 200, fps: 10, speech: 'piper', {settings} }});\nscene('one', s => {{ s.say('{sentence}'); }});");

    [Fact]
    public void The_piper_engine_says_a_sentence_with_a_voice_that_it_downloads()
    {
        var timeline = Record($"voice: '{Voice}'");

        Assert.InRange(Assert.Single(timeline.Audio).Duration, 1.5, 6);
        var pcm = AudioMix.Pcm(timeline);
        double sum = 0;
        for (var i = 0; i < pcm.Length; i += 2) sum += Math.Pow(BitConverter.ToInt16(pcm, i), 2);
        Assert.True(Math.Sqrt(sum / (pcm.Length / 2)) > 300);
    }

    [Fact]
    public void The_speech_rate_changes_the_duration_of_the_piper_speech()
    {
        var slow = Record($"voice: '{Voice}', speechRate: 120").Audio[0].Duration;
        var fast = Record($"voice: '{Voice}', speechRate: 300").Audio[0].Duration;

        Assert.True(slow > fast * 1.5, $"The slow speech is {slow} seconds and the fast speech is {fast} seconds.");
    }

    [Fact]
    public void The_platform_name_has_the_operating_system_and_the_processor()
    {
        Assert.Matches("^(win|osx|linux)-(x64|arm64)$", Platform.Current);
        Assert.Contains(Platform.Current, H264Library.Platforms.Append("win-arm64"));
    }

    [Fact]
    public void A_voice_name_that_is_a_path_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("voice: '../../other'"));

        Assert.Contains("is not the name of a Piper voice", error.Message);
    }

    [Fact]
    public void The_list_of_voices_shows_the_size_and_the_voices_in_the_cache()
    {
        var text = Piper.Format([new PiperVoice("en_GB-alan-medium", 64, false), new PiperVoice("en_US-amy-low", 63, true)]);

        Assert.Contains("en_GB-alan-medium    64 MB\n", text);
        Assert.Contains("en_US-amy-low        63 MB  in the cache\n", text);
        Assert.Contains("2 voices.", text);
    }
}
