using System.Diagnostics;
using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class LanguageTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-language").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Log => Path.Combine(_folder, "voices.txt");

    /// <summary>A speech engine for tests: a tone whose length is the number of characters of the sentence, and the voice in a log.</summary>
    private string Engine => JsonSerializer.Serialize(OperatingSystem.IsWindows()
        // Windows has no wc and no awk, thus PowerShell counts the bytes of the sentence there.
        ? $"powershell -NoProfile -Command \"Add-Content -LiteralPath '{Log}' -Value $env:LIMELIGHT_VOICE; $seconds = [Text.Encoding]::UTF8.GetByteCount($env:LIMELIGHT_TEXT) / 10; ffmpeg -v error -y -f lavfi -i ('sine=frequency=300:duration=' + $seconds.ToString([Globalization.CultureInfo]::InvariantCulture)) '{{out}}'\""
        : $"echo \"$LIMELIGHT_VOICE\" >> '{Log}'; ffmpeg -v error -y -f lavfi -i sine=frequency=300:duration=$(printf '%s' \"$LIMELIGHT_TEXT\" | wc -c | awk '{{print $1/10}}') {{out}}");

    private string Deck(string settings = "") => $$"""
        presentation({ width: 400, height: 200, fps: 10, languages: ["en", "de"], speech: {{Engine}}{{settings}} });
        scene("one", s => {
          s.text(tr({ en: "Hello", de: "Hallo" }), { x: 200, y: 60, size: 30 });
          s.text(tr({ en: "Only in English" }), { x: 200, y: 140, size: 24 });
          s.text(language, { x: 380, y: 20, size: 24 });
          s.say(tr({ en: "A short one.", de: "Ein viel längerer deutscher Satz." }));
        });
        """;

    [Fact]
    public void The_tr_function_gives_the_text_of_the_language_and_the_first_language_is_the_default()
    {
        var english = ScriptHost.Record(Deck(), _folder);
        var german = ScriptHost.Record(Deck(), _folder, language: "de");

        Assert.Equal(("en", "Hello", "en", "A short one."), (english.Language, english.Scenes[0].Nodes[0].Text, english.Scenes[0].Nodes[2].Text, english.Captions[0].Text));
        Assert.Equal(("de", "Hallo", "de", "Ein viel längerer deutscher Satz."), (german.Language, german.Scenes[0].Nodes[0].Text, german.Scenes[0].Nodes[2].Text, german.Captions[0].Text));
        Assert.Equal(["en", "de"], german.Languages);
    }

    [Fact]
    public void The_speech_of_each_language_sets_its_own_timing()
    {
        var english = ScriptHost.Record(Deck(), _folder);
        var german = ScriptHost.Record(Deck(), _folder, language: "de");

        Assert.Equal(1.2, english.Audio[0].Duration, 1);
        Assert.Equal(3.4, german.Audio[0].Duration, 1);
        Assert.True(german.Duration > english.Duration + 1.5);
    }

    [Fact]
    public void A_text_with_no_text_in_the_language_has_the_text_of_the_first_language_and_the_review_tells_about_it()
    {
        var german = ScriptHost.Record(Deck(), _folder, language: "de");

        Assert.Equal("Only in English", german.Scenes[0].Nodes[1].Text);
        Assert.Equal([(4, "Only in English")], german.Untranslated);
        var review = Review.Text(german, []);
        Assert.Contains("Language de, of en, de.", review);
        Assert.Contains("Texts with no text in the language de:\nLine 4: Only in English", review.ReplaceLineEndings("\n"));
        Assert.Empty(ScriptHost.Record(Deck(), _folder).Untranslated);
    }

    [Fact]
    public void Each_language_has_its_own_voice()
    {
        ScriptHost.Record(Deck(", voice: 'Samantha', voices: { de: 'Anna' }"), _folder);
        ScriptHost.Record(Deck(", voice: 'Samantha', voices: { de: 'Anna' }"), _folder, language: "de");

        Assert.Equal(["Samantha", "Anna"], File.ReadAllLines(Log));
    }

    [Fact]
    public void A_language_that_the_presentation_does_not_have_is_an_error_and_a_text_that_is_not_an_object_stays()
    {
        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record(Deck(), _folder, language: "fr"));
        var plain = ScriptHost.Record("scene('one', s => { s.text(tr('Plain') + language, { x: 100, y: 100 }); s.wait(1); });");

        Assert.Contains("The presentation has no language \"fr\". Its languages are en, de.", error.Message);
        Assert.Equal("Plain", plain.Scenes[0].Nodes[0].Text);
    }

    [Fact]
    public void The_render_of_all_languages_writes_one_mp4_for_each_language_with_its_subtitle_language()
    {
        var script = Path.Combine(_folder, "talk.js");
        File.WriteAllText(script, Deck());
        var output = new StringWriter();
        var error = new StringWriter();

        Assert.Equal(0, Cli.Run(["render", script, "--language", "all"], output, error));
        Assert.Equal(0, Cli.Run(["inspect", script, "--language", "de"], output, error));
        Assert.Equal(1, Cli.Run(["check", script, "--language", "all"], output, error));

        Assert.Contains("talk-en.mp4", output.ToString());
        Assert.Contains("the language de.", output.ToString());
        Assert.Contains("deutscher Satz.", output.ToString());
        Assert.Contains("Only the render command accepts --language all", error.ToString());
        Assert.Equal(["eng", "deu"], new[] { "en", "de" }.Select(code => Probe(Path.Combine(_folder, $"talk-{code}.mp4"))));
    }

    private static string Probe(string video)
    {
        var start = new ProcessStartInfo("ffprobe") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in (string[])["-v", "error", "-select_streams", "s", "-show_entries", "stream_tags=language", "-of", "csv=p=0", video]) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var text = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        return text;
    }
}
