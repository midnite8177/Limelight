using System.Diagnostics;
using System.Text;
using Limelight.Core;

namespace Limelight.Tests;

public class HandoutTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-handout").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Deck = """
        presentation({ width: 400, height: 200, fps: 10 });
        scene("intro", { title: "A title; with = marks" }, s => { s.note("The first note."); s.text("One", { x: 200, y: 100 }); s.wait(1); s.waitForInput(); s.wait(1); });
        scene("second", s => { s.text("Two", { x: 200, y: 100 }); s.wait(70); });
        scene("third", { title: "The end" }, s => { s.text("Three", { x: 200, y: 100 }); s.wait(1); });
        """;

    [Fact]
    public void A_scene_has_a_title_and_a_scene_function_of_the_library_of_parts_gives_its_title()
    {
        var timeline = ScriptHost.Record(Deck);
        var parts = ScriptHost.Record("import { start, titleScene, listScene } from 'limelight/parts'; start(); titleScene('a', 'The talk'); listScene('b', 'Why a script', ['A point.']);");

        Assert.Equal(["A title; with = marks", "second", "The end"], timeline.Scenes.Select(s => s.Label));
        Assert.Equal(["The talk", "Why a script"], parts.Scenes.Select(s => s.Title));
        Assert.Equal(["a", "b"], parts.Scenes.Select(s => s.Name));
    }

    [Fact]
    public void The_chapters_have_the_start_time_and_the_title_of_each_scene()
    {
        Assert.Equal("0:00 A title; with = marks\n0:02 second\n1:12 The end\n", Chapters.ToText(ScriptHost.Record(Deck)));
    }

    [Fact]
    public void A_presentation_of_more_than_one_hour_has_the_hours_in_its_chapters()
    {
        var text = Chapters.ToText(ScriptHost.Record("presentation({ width: 400, height: 200, fps: 2 }); scene('a', s => { s.wait(3700); }); scene('b', s => { s.wait(1); });"));

        Assert.Equal("0:00:00 a\n1:01:40 b\n", text);
    }

    [Fact]
    public void The_chapter_data_for_the_encoder_has_the_times_and_no_character_with_a_function_in_a_title()
    {
        var text = Chapters.ToFfmetadata(ScriptHost.Record(Deck));

        Assert.StartsWith(";FFMETADATA1\n[CHAPTER]\nTIMEBASE=1/1000\nSTART=0\nEND=2000\ntitle=A title\\; with \\= marks\n", text);
        Assert.Contains("START=72000\nEND=73000\ntitle=The end\n", text);
    }

    [Fact]
    public void The_mp4_holds_one_chapter_for_each_scene()
    {
        var video = Path.Combine(_folder, "deck.mp4");
        VideoEncoder.Encode(ScriptHost.Record(Deck.Replace("s.wait(70)", "s.wait(1)")), video);

        var start = new ProcessStartInfo("ffprobe") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in (string[])["-v", "error", "-show_entries", "chapter=start_time:chapter_tags=title", "-of", "csv=p=0", video]) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var lines = process.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        process.WaitForExit();

        Assert.Equal(["0.000000,A title; with = marks", "2.000000,second", "3.000000,The end"], lines);
    }

    [Fact]
    public void A_bundle_holds_the_title_of_a_scene()
    {
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(ScriptHost.Record(Deck.Replace("s.wait(70)", "s.wait(1)")), file);

        Assert.Equal(["A title; with = marks", "", "The end"], Bundle.Read(file).Scenes.Select(s => s.Title));
    }

    [Fact]
    public void The_handout_is_a_pdf_with_two_pictures_on_each_page()
    {
        var file = Path.Combine(_folder, "deck.pdf");

        // The deck has one picture for each of its three scenes and one for the wait in the first scene.
        var pages = Handout.Write(ScriptHost.Record(Deck), file);

        Assert.Equal(2, pages);
        var bytes = File.ReadAllBytes(file);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
        Assert.True(bytes.Length > 5000);
    }

    [Fact]
    public void A_paper_that_does_not_exist_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Handout.Write(ScriptHost.Record(Deck), Path.Combine(_folder, "deck.pdf"), "a5"));

        Assert.Contains("The paper \"a5\" does not exist. Use letter or a4.", error.Message);
    }

    [Fact]
    public void The_handout_command_and_the_chapters_command_write_their_files()
    {
        var script = Path.Combine(_folder, "deck.js");
        File.WriteAllText(script, Deck);
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["handout", script, "--paper", "a4", "--no-notes"], output, new StringWriter()));
        Assert.Equal(0, Cli.Run(["chapters", script], output, new StringWriter()));
        Assert.Equal(0, Cli.Run(["chapters", script, "-o", Path.Combine(_folder, "chapters.txt")], output, new StringWriter()));

        Assert.Contains("deck.pdf: 2 pages.", output.ToString());
        Assert.Contains("1:12 The end", output.ToString());
        Assert.True(File.Exists(Path.Combine(_folder, "deck.pdf")));
        Assert.Equal(3, File.ReadAllLines(Path.Combine(_folder, "chapters.txt")).Length);
    }
}
