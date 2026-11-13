using Limelight.Core;

namespace Limelight.Tests;

public class TerminalTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-terminal").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private Timeline Record(string body) => ScriptHost.Record($"presentation({{ width: 1280, height: 720, fps: 10 }});\nscene('one', s => {{\n{body}\n}});", _folder);

    private static Node[] Lines(Timeline timeline) => [.. timeline.Scenes[0].Nodes.Where(n => n.Kind == NodeKind.Text && n.Mono)];

    /// <summary>The part of a line that shows at a time: its characters up to the reveal, or nothing if the line does not show.</summary>
    private static string Shown(Node line, double time) =>
        line.Value(Node.Opacity, time) < 0.5 ? "" : line.Text[..(int)Math.Round(line.Value(Node.Reveal, time) * line.Text.Length)];

    [Fact]
    public void A_typed_command_shows_one_character_after_the_other_and_the_output_shows_one_line_after_the_other()
    {
        var timeline = Record("s.wait(1); s.terminal(['$ ls -la', 'total 12\\nreadme.md'], { typeSpeed: 10 }); s.rect();");

        var lines = Lines(timeline);
        Assert.Equal(["$ ls -la", "total 12", "readme.md"], lines.Select(l => l.Text));
        Assert.Equal("", Shown(lines[0], 0.9));
        Assert.Equal("$ ", Shown(lines[0], 1.05));
        Assert.Equal("$ ls", Shown(lines[0], 1.25));
        Assert.Equal("$ ls -la", Shown(lines[0], 1.65));
        // The output comes after the time of the Enter key.
        Assert.Equal("", Shown(lines[1], 1.9));
        Assert.Equal("total 12", Shown(lines[1], 2.0));
        Assert.Equal("readme.md", Shown(lines[2], 2.1));
        // The call moves the cursor to the end of the session.
        Assert.InRange(timeline.Scenes[0].Nodes[^1].Start, 2.2, 2.6);
    }

    [Fact]
    public void A_full_terminal_moves_its_lines_up_and_its_first_line_goes_out()
    {
        var timeline = Record("s.terminal(['one', { wait: 1 }, 'two', { wait: 1 }, 'three', { wait: 1 }, 'four'], { rows: 3, size: 20 }); s.wait(1);");

        var lines = Lines(timeline);
        var end = timeline.Duration - 0.5;
        Assert.Equal(["", "two", "three", "four"], lines.Select(l => Shown(l, end)));
        Assert.Equal("one", Shown(lines[0], 2.5));
        // The lines have the height of one line between them, before the move and after it.
        double step = lines[1].Value(Node.Y, 1.5) - lines[0].Value(Node.Y, 1.5);
        Assert.Equal(20 * 1.45, step, 3);
        Assert.Equal(lines[1].Value(Node.Y, 1.5) - step, lines[1].Value(Node.Y, end), 3);
        Assert.Equal(lines[2].Value(Node.Y, end) + step, lines[3].Value(Node.Y, end), 3);
    }

    [Fact]
    public void A_clear_step_makes_the_terminal_empty_and_a_wait_step_adds_time()
    {
        var timeline = Record("s.terminal(['one', { wait: 2 }, { clear: true }, 'two']); s.wait(1);");

        var lines = Lines(timeline);
        Assert.Equal("one", Shown(lines[0], 1));
        Assert.Equal(["", "two"], lines.Select(l => Shown(l, timeline.Duration - 0.5)));
        Assert.Equal(lines[0].Value(Node.Y, 0), lines[1].Value(Node.Y, timeline.Duration - 0.5));
        Assert.True(timeline.Duration > 3);
    }

    [Fact]
    public void A_line_has_the_color_of_its_step_and_a_long_line_continues_on_the_next_line()
    {
        var timeline = Record("s.terminal([{ print: 'done', color: '#3fb950' }, 'abcdefghijklmnopqrstuvwxyz'], { columns: 20 }); s.wait(1);");

        var lines = Lines(timeline);
        Assert.Equal(["done", "abcdefghijklmnopqrst", "uvwxyz"], lines.Select(l => l.Text));
        Assert.Equal([new TextSpan(0, 4, "#3fb950")], lines[0].Spans);
        Assert.Empty(lines[1].Spans);
    }

    [Fact]
    public void A_terminal_is_a_group_with_a_panel_at_the_center_of_the_frame_and_the_script_can_change_it()
    {
        var timeline = Record("const t = s.terminal(['one'], { columns: 40, rows: 4, size: 20, title: 'demo', opacity: 0 }); s.play(t.to({ opacity: 1 }, 1));");

        var group = timeline.Scenes[0].Nodes[0];
        var panel = timeline.Scenes[0].Nodes[1];
        Assert.Equal((NodeKind.Group, 640.0, 360.0), (group.Kind, group.Value(Node.X, 0), group.Value(Node.Y, 0)));
        Assert.Equal((NodeKind.Rect, 40 * 12 + 36.0), (panel.Kind, panel.Value(Node.WidthTrack, 0)));
        Assert.Contains(timeline.Scenes[0].Nodes, n => n.Text == "demo" && n.Parent == group);
        Assert.Equal(1, group.Value(Node.Opacity, timeline.Duration));
        Assert.Empty(Checker.Check(timeline));
    }

    [Fact]
    public void A_file_from_asciinema_plays_with_its_times_its_colors_and_a_limit_for_a_long_wait()
    {
        File.WriteAllLines(Path.Combine(_folder, "demo.cast"),
        [
            "{\"version\": 2, \"width\": 80, \"height\": 24}",
            "[0.5, \"o\", \"$ \"]",
            "[1.0, \"o\", \"l\"]",
            "[1.2, \"o\", \"s\"]",
            "[1.5, \"o\", \"\\r\\n\"]",
            "[1.6, \"o\", \"\\u001b[32mgreen\\u001b[0m plain\\r\\n\\u001b]0;a title\\u0007\"]",
            "[30.0, \"o\", \"10%\\r50%\\r100%\\r\\n\"]",
            "[30.5, \"i\", \"x\"]",
            "[31.0, \"o\", \"\\u001b[2J\\u001b[Hnew\\r\\n\"]",
        ]);

        var timeline = Record("s.terminal('demo.cast', { speed: 2 }); s.wait(1);");

        var lines = Lines(timeline);
        Assert.Equal(["$ ls", "green plain", "100%", "new"], lines.Select(l => l.Text));
        Assert.Equal("$ ", Shown(lines[0], 0.3));
        Assert.Equal("$ l", Shown(lines[0], 0.55));
        Assert.Equal("$ ls", Shown(lines[0], 0.65));
        Assert.Equal([new TextSpan(0, 5, "#3fb950")], lines[1].Spans);
        // The wait of 28 seconds in the record is 2 seconds, and the session plays two times faster.
        Assert.Equal("100%", Shown(lines[2], 2.0));
        Assert.Equal("", Shown(lines[2], 1.7));
        Assert.Equal(["", "", "", "new"], lines.Select(l => Shown(l, timeline.Duration - 0.5)));
    }

    [Fact]
    public void A_step_or_a_file_that_is_not_correct_is_an_error()
    {
        File.WriteAllText(Path.Combine(_folder, "bad.cast"), "This file is not a session.");

        Assert.Contains("A step of terminal() has type, print, wait or clear", Assert.Throws<ScriptException>(() => Record("s.terminal([{ run: 'ls' }]);")).Message);
        Assert.Contains("needs a list of steps", Assert.Throws<ScriptException>(() => Record("s.terminal(5);")).Message);
        Assert.Contains("Limelight cannot read the terminal session", Assert.Throws<ScriptException>(() => Record("s.terminal('bad.cast');")).Message);
        Assert.Contains("10 columns or more", Assert.Throws<ScriptException>(() => Record("s.terminal(['one'], { columns: 2 });")).Message);
    }

    [Fact]
    public void A_bundle_plays_a_terminal_with_no_new_data()
    {
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(Record("s.terminal(['$ ls', 'readme.md'], { typeSpeed: 10 }); s.wait(1);"), file);

        var lines = Lines(Bundle.Read(file));

        Assert.Equal("$ l", Shown(lines[0], 0.15));
        Assert.Equal("readme.md", Shown(lines[1], 2));
    }
}
