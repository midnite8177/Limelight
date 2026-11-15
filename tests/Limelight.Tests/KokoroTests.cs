using Limelight.Core;

namespace Limelight.Tests;

public class KokoroTests
{
    private static Timeline Record(string settings, string sentence = "Limelight makes a presentation from a script.") => ScriptHost.Record(
        $"presentation({{ width: 400, height: 200, fps: 10, speech: 'kokoro', {settings} }});\nscene('one', s => {{ s.say('{sentence}'); }});");

    /// <summary>The first run of the tests on a computer downloads the model, which is 350 MB.</summary>
    [Fact]
    public void The_kokoro_engine_says_a_sentence_with_the_model_that_it_downloads()
    {
        var timeline = Record("voice: 'bm_fable'");

        Assert.InRange(Assert.Single(timeline.Audio).Duration, 1.5, 6);
        var pcm = AudioMix.Pcm(timeline);
        double sum = 0;
        for (var i = 0; i < pcm.Length; i += 2) sum += Math.Pow(BitConverter.ToInt16(pcm, i), 2);
        Assert.True(Math.Sqrt(sum / (pcm.Length / 2)) > 300);
    }

    [Fact]
    public void The_speech_rate_changes_the_duration_of_the_kokoro_speech()
    {
        var slow = Record("voice: 'af_heart', speechRate: 120").Audio[0].Duration;
        var fast = Record("voice: 'af_heart', speechRate: 300").Audio[0].Duration;

        Assert.True(slow > fast * 1.5, $"The slow speech is {slow} seconds and the fast speech is {fast} seconds.");
    }

    [Fact]
    public void A_voice_has_the_number_that_the_model_gives_it()
    {
        Assert.Equal((0, 3, 25, 53), (Kokoro.Speaker("af_alloy"), Kokoro.Speaker("af_heart"), Kokoro.Speaker("bm_fable"), Kokoro.Speaker("em_santa")));
        Assert.Equal(54, Kokoro.Voices.Distinct().Count());
    }

    [Fact]
    public void A_name_that_is_not_a_voice_is_an_error_that_names_the_voices_command()
    {
        var error = Assert.Throws<ScriptException>(() => Record("voice: 'en_US-lessac-medium'"));

        Assert.Contains("\"en_US-lessac-medium\" is not the name of a Kokoro voice", error.Message);
        Assert.Contains("limelight voices kokoro", error.Message);
    }

    [Fact]
    public void The_first_letter_of_a_voice_selects_how_the_program_says_its_language()
    {
        // The folder and the file have the separator of the system between them.
        string File(string name) => Path.Combine("/m", name);
        Assert.Equal([$"--kokoro-lexicon={File("lexicon-us-en.txt")}"], Kokoro.LanguageArguments("af_heart", "/m"));
        Assert.Equal([$"--kokoro-lexicon={File("lexicon-gb-en.txt")}"], Kokoro.LanguageArguments("bm_fable", "/m"));
        Assert.Equal([$"--kokoro-lexicon={File("lexicon-us-en.txt")},{File("lexicon-zh.txt")}"], Kokoro.LanguageArguments("zf_xiaobei", "/m"));
        Assert.Equal(["--kokoro-lang=es"], Kokoro.LanguageArguments("ef_dora", "/m"));
        Assert.Equal(["--kokoro-lang=pt-br"], Kokoro.LanguageArguments("pm_alex", "/m"));
    }

    [Fact]
    public void The_list_of_voices_gives_the_language_of_each_voice_and_a_filter_keeps_some()
    {
        var all = Kokoro.Format();
        var british = Kokoro.Format("bm_");

        Assert.Contains("54 voices of the Kokoro model", all);
        Assert.Contains("bm_fable        male    English of Great Britain", british);
        Assert.Contains("4 voices", british);
        Assert.DoesNotContain("af_heart ", british.Split('\n')[0]);
        Assert.Equal("No Kokoro voice has that text in its name.", Kokoro.Format("nothing"));
    }

    [Fact]
    public void The_voices_command_prints_the_kokoro_voices()
    {
        var output = new StringWriter();

        var code = Cli.Run(["voices", "kokoro", "bf_"], output, new StringWriter());

        Assert.Equal(0, code);
        Assert.Contains("bf_emma", output.ToString());
        Assert.DoesNotContain("am_adam", output.ToString());
    }
}
