using Limelight.Core;

namespace Limelight.Tests;

public class ReviewTests
{
    private const string Deck = """
        presentation({ width: 400, height: 200, fps: 10 });
        scene("title", s => {
          s.note("Say hello.");
          s.text("A title", { x: 200, y: 100, size: 30 });
          s.wait(2);
          s.waitForInput();
          s.caption("One caption with five words", 2);
          s.wait(2);
        });
        scene("dense", s => {
          s.text("These twelve words are too many words for a scene of two seconds", { x: 200, y: 100, size: 24, width: 380 });
          s.wait(2);
        });
        scene("short", s => { s.rect({ x: 200, y: 100 }); s.wait(1); });
        """;

    private static string Text(string script = Deck)
    {
        var timeline = ScriptHost.Record(script);
        return Review.Text(timeline, Checker.Check(timeline));
    }

    [Fact]
    public void The_review_gives_the_size_and_each_scene_with_its_line_its_duration_and_its_marks()
    {
        var lines = Text().Split('\n').Select(l => l.TrimEnd('\r')).ToArray();

        Assert.Equal("Frame 400 x 200, 10 frames for each second. Duration 7 s.", lines[0]);
        Assert.Equal("3 scenes, 1 mark, 1 caption, 1 note, 0 audio clips.", lines[1]);
        Assert.Contains("1. \"title\" (line 2): 0 to 4 s, 4 s.", lines);
        Assert.Contains("   1 node, 1 text with 2 words. Marks: hold at 2 s.", lines);
        Assert.Contains("   1 caption with 5 words.", lines);
        Assert.Contains("   Note: Say hello.", lines);
        Assert.Contains("3. \"short\" (line 14): 6 to 7 s, 1 s.", lines);
        Assert.Contains("   1 node, 0 texts with 0 words. No mark.", lines);
    }

    [Fact]
    public void The_review_finds_a_scene_with_too_many_words_for_its_time_and_a_very_short_scene()
    {
        var text = Text();

        Assert.Contains("Scene \"dense\" shows 13 words for 2 s in the MP4. An audience needs about 4.3 s to read them.", text);
        Assert.Contains("Scene \"short\" is 1 s long in the MP4, which is very short.", text);
        Assert.DoesNotContain("Scene \"title\" shows", text);
    }

    [Fact]
    public void The_review_has_the_result_of_the_check()
    {
        Assert.EndsWith("The check found no fault.", Text());
        Assert.Contains("[outside] scene \"one\"", Text("presentation({ width: 400, height: 200, fps: 10 }); scene('one', s => { s.text('A text at the edge', { x: 390, y: 100 }); s.wait(3); });"));
    }

    [Fact]
    public void The_sheet_of_the_review_has_one_frame_for_each_scene_and_each_wait()
    {
        var timeline = ScriptHost.Record(Deck);

        // The picture of the first scene is its frame at the wait, thus the sheet has that frame one time.
        Assert.Equal([2, 5.9, 6.9], Review.SheetTimes(timeline));
    }

    [Fact]
    public void The_review_command_prints_the_report_and_writes_the_sheet()
    {
        var folder = Directory.CreateTempSubdirectory("limelight-review").FullName;
        try
        {
            var script = Path.Combine(folder, "deck.js");
            File.WriteAllText(script, Deck);
            var output = new StringWriter();

            Assert.Equal(0, Cli.Run(["review", script], output, new StringWriter()));

            Assert.Contains("Scenes:", output.ToString());
            Assert.Contains("Pace:", output.ToString());
            Assert.Contains("3 frames, one for each scene and each wait.", output.ToString());
            Assert.True(File.Exists(Path.Combine(folder, "deck.review.png")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
