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
    public void A_voice_that_is_a_path_is_a_folder_with_a_voice_relative_to_the_script()
    {
        var folder = Directory.CreateTempSubdirectory("limelight-voice").FullName;
        try
        {
            // A copy of a voice from the cache is the same as a voice that the author made.
            var source = Piper.FindVoice(Voice);
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(folder, "my-voice", Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            const string script = "presentation({ width: 400, height: 200, fps: 10, speech: 'piper', voice: 'VOICE' });\nscene('one', s => { s.say('A voice from a folder says this sentence.'); });";

            var timeline = ScriptHost.Record(script.Replace("VOICE", "./my-voice"), folder);
            var missing = Assert.Throws<ScriptException>(() => ScriptHost.Record(script.Replace("VOICE", "./no-voice"), folder));

            Assert.InRange(Assert.Single(timeline.Audio).Duration, 1.5, 6);
            Assert.Contains("The voice folder", missing.Message);
            Assert.Contains("no-voice\" does not exist", missing.Message);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_platform_name_has_the_operating_system_and_the_processor()
    {
        Assert.Matches("^(win|osx|linux)-(x64|arm64)$", Platform.Current);
        Assert.Contains(Platform.Current, H264Library.Platforms);
    }

    [Fact]
    public void A_voice_name_with_a_character_that_a_name_does_not_have_is_an_error_with_no_download()
    {
        var error = Assert.Throws<ScriptException>(() => Record("voice: 'en US lessac?'"));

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

    [Fact]
    public void The_default_voice_has_no_caution_and_a_voice_with_no_commercial_use_has_one()
    {
        Assert.Null(Piper.Caution(Piper.DefaultVoice));
        Assert.Null(Piper.Caution("en_GB-alba-medium"));
        Assert.Contains("does not permit a commercial use", Piper.Caution("en_US-lessac-medium"));
        Assert.Contains("limelight voices license en_US-ryan-high", Piper.Caution("en_US-ryan-high"));
        Assert.NotNull(Piper.Caution("en_US-hfc_female-medium"));
    }

    [Fact]
    public void The_description_of_a_voice_is_at_an_address_from_its_name()
    {
        Assert.Equal("https://huggingface.co/rhasspy/piper-voices/raw/main/en/en_US/kristin/medium/MODEL_CARD", Piper.CardAddress("en_US-kristin-medium"));
        Assert.Equal("https://huggingface.co/rhasspy/piper-voices/raw/main/de/de_DE/thorsten/medium/MODEL_CARD", Piper.CardAddress("de_DE-thorsten-medium"));
        Assert.Null(Piper.CardAddress("kristin"));
    }
}
