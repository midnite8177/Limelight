using System.Diagnostics;
using Limelight.Core;

namespace Limelight.Tests;

public class ScriptDiffTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-diff").FullName;

    public void Dispose()
    {
        // The files of a git folder are read-only on Windows.
        foreach (var file in Directory.GetFiles(_folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(_folder, recursive: true);
    }

    private static string Deck(string first = "One", double wait = 1, string second = "Two", string more = "") => $$"""
        presentation({ width: 400, height: 200, fps: 10 });
        scene("one", s => { s.text("{{first}}", { x: 200, y: 100 }); s.wait({{wait}}); });
        scene("two", s => {
          s.text("{{second}}", { x: 200, y: 100 });
          s.wait(1);
          s.waitForInput();
        });
        scene("three", s => { s.text("Three", { x: 200, y: 100 }); s.wait(1); });
        {{more}}
        """;

    private static IReadOnlyList<SceneChange> Compare(string old, string current) => ScriptDiff.Compare(ScriptHost.Record(old), ScriptHost.Record(current));

    [Fact]
    public void Two_versions_with_the_same_frames_have_no_change()
    {
        Assert.All(Compare(Deck(), Deck() + "\n// A comment.\n"), change => Assert.Equal(SceneChangeKind.Same, change.Kind));
    }

    [Fact]
    public void A_scene_that_only_moved_in_time_has_no_change()
    {
        var changes = Compare(Deck(), Deck(wait: 3));

        Assert.Equal([SceneChangeKind.Changed, SceneChangeKind.Same, SceneChangeKind.Same], changes.Select(c => c.Kind));
        Assert.Equal((1.0, 3.0, false), (changes[0].OldDuration, changes[0].NewDuration, changes[0].Different));
    }

    [Fact]
    public void A_scene_with_a_different_picture_is_a_change_with_its_line_and_the_times_of_the_difference()
    {
        var change = Assert.Single(Compare(Deck(), Deck(second: "A different text")), c => c.Kind != SceneChangeKind.Same);

        Assert.Equal(("two", SceneChangeKind.Changed, 3, true), (change.Scene, change.Kind, change.Line, change.Different));
        Assert.Equal((0.0, 0.9), (change.From, change.To));
    }

    [Fact]
    public void A_new_scene_and_a_removed_scene_are_changes()
    {
        var changes = Compare(Deck().Replace("scene(\"three\"", "scene(\"old\""), Deck(more: "scene('four', s => { s.wait(1); });"));

        Assert.Equal(
            [("one", SceneChangeKind.Same), ("two", SceneChangeKind.Same), ("three", SceneChangeKind.New), ("four", SceneChangeKind.New), ("old", SceneChangeKind.Removed)],
            changes.Select(c => (c.Scene, c.Kind)));
    }

    [Fact]
    public void The_text_of_a_compare_has_one_line_for_each_scene_and_a_last_line_with_the_count()
    {
        var old = ScriptHost.Record(Deck());
        var current = ScriptHost.Record(Deck(wait: 3, second: "A different text"));

        var lines = ScriptDiff.Format(ScriptDiff.Compare(old, current), old, current).Split('\n');

        Assert.Equal(
        [
            "Scene \"one\" (line 2): changed. The duration changed from 1 to 3 s. The frames that the two versions have are the same.",
            "Scene \"two\" (line 3): changed. The frames are different from 0 to 0.9 s after the start of the scene.",
            "Scene \"three\" (line 8): no change.",
            "2 of 3 scenes changed. The duration changed from 3 to 5 s.",
        ], lines);
    }

    [Fact]
    public void The_diff_command_compares_with_a_script_file_and_writes_the_old_and_the_new_frames()
    {
        string script = Path.Combine(_folder, "deck.js"), earlier = Path.Combine(_folder, "earlier.js"), image = Path.Combine(_folder, "diff.png");
        File.WriteAllText(earlier, Deck());
        File.WriteAllText(script, Deck(second: "A different text"));
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["diff", script, "--base", earlier, "-o", image], output, new StringWriter()));

        Assert.Contains("Scene \"two\" (line 3): changed.", output.ToString());
        Assert.Contains("1 of 3 scenes changed. The duration is 3 s.", output.ToString());
        using var bitmap = SkiaSharp.SKBitmap.Decode(File.ReadAllBytes(image));
        Assert.Equal(1316, bitmap.Width);
    }

    [Fact]
    public void The_diff_command_compares_with_the_last_git_commit()
    {
        var script = Path.Combine(_folder, "deck.js");
        File.WriteAllText(script, Deck());
        Git("init", "-q");
        Git("add", "deck.js");
        Git("-c", "user.name=Test", "-c", "user.email=test@example.com", "commit", "-q", "-m", "The first version");
        File.WriteAllText(script, Deck(first: "A different text"));
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["diff", script], output, new StringWriter()));

        Assert.Contains("Scene \"one\" (line 2): changed.", output.ToString());
        Assert.Contains("1 of 3 scenes changed.", output.ToString());
    }

    [Fact]
    public void A_base_that_git_does_not_have_is_an_error()
    {
        var script = Path.Combine(_folder, "deck.js");
        File.WriteAllText(script, Deck());
        var error = new StringWriter();

        Assert.Equal(1, Cli.Run(["diff", script, "--base", "no-such-commit"], new StringWriter(), error));

        Assert.Contains("Limelight cannot get deck.js at no-such-commit", error.ToString());
    }

    private void Git(params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = _folder, RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, errors);
    }
}
