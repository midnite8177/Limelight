using Limelight.Core;

namespace Limelight.Tests;

public class FrameSizeTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-size").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Examples => Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples");

    private const string Deck = "presentation({ width: 400, height: 200, fps: 10 });\nscene('one', s => { s.text('Center', { x: s.width / 2, y: s.height / 2, size: 30 }); s.wait(1); });";

    [Fact]
    public void A_frame_size_replaces_the_size_of_the_script_and_the_script_reads_it()
    {
        var timeline = ScriptHost.Record(Deck, size: (300, 600));

        Assert.Equal((300, 600), (timeline.Width, timeline.Height));
        var text = timeline.Scenes[0].Nodes[0];
        Assert.Equal((150.0, 300.0), (text.Value(Node.X, 0), text.Value(Node.Y, 0)));
    }

    [Fact]
    public void A_frame_size_applies_to_a_script_that_does_not_set_a_size()
    {
        var timeline = ScriptHost.Record("scene('one', s => { s.wait(1); });", size: (1080, 1920));

        Assert.Equal((1080, 1920), (timeline.Width, timeline.Height));
    }

    [Theory]
    [InlineData("parts.js", 1080, 1920)]
    [InlineData("parts.js", 1080, 1080)]
    [InlineData("outline.js", 1080, 1920)]
    [InlineData("outline.js", 1080, 1080)]
    public void The_scenes_of_the_library_of_parts_have_no_fault_in_a_tall_frame_and_a_square_frame(string name, int width, int height)
    {
        var timeline = ScriptHost.Record(File.ReadAllText(Path.Combine(Examples, name)), Examples, size: (width, height));

        Assert.Equal((width, height), (timeline.Width, timeline.Height));
        Assert.Empty(Checker.Check(timeline));
    }

    [Fact]
    public void A_note_is_beside_the_code_in_a_wide_frame_and_below_the_code_in_a_tall_frame()
    {
        const string script = "import { start, codeScene } from 'limelight/parts'; start(); codeScene('code', 'Code', 'const a = 1;', { note: 'A note for the code.' });";
        (double X, double Y) Note(Timeline timeline)
        {
            var bounds = Geometry.Bounds(timeline, timeline.Scenes[0].Nodes.Single(n => n.Text == "A note for the code."), 5)!.Value;
            return (bounds.MidX, bounds.MidY);
        }
        (double X, double Y) Code(Timeline timeline)
        {
            var bounds = Geometry.Bounds(timeline, timeline.Scenes[0].Nodes.Single(n => n.Text == "const a = 1;"), 5)!.Value;
            return (bounds.MidX, bounds.MidY);
        }

        var wide = ScriptHost.Record(script);
        var tall = ScriptHost.Record(script, size: (1080, 1920));

        Assert.True(Note(wide).X > Code(wide).X + 200 && Math.Abs(Note(wide).Y - Code(wide).Y) < 60);
        Assert.True(Note(tall).Y > Code(tall).Y + 60 && Math.Abs(Note(tall).X - Code(tall).X) < 200);
    }

    [Fact]
    public void The_limit_for_small_text_follows_the_shorter_side_of_the_frame()
    {
        const string script = "scene('one', s => { s.text('A text of 30 pixels', { x: s.width / 2, y: s.height / 2, size: 30 }); s.wait(2); });";

        Assert.DoesNotContain(Checker.Check(ScriptHost.Record(script, size: (1080, 1920))), f => f.Kind == "small");
        Assert.DoesNotContain(Checker.Check(ScriptHost.Record(script, size: (1920, 1080))), f => f.Kind == "small");
        Assert.Contains(Checker.Check(ScriptHost.Record(script, size: (2160, 3840))), f => f.Kind == "small");
    }

    [Fact]
    public void A_frame_size_that_is_not_valid_is_an_error()
    {
        Assert.Contains("must be even numbers", Assert.Throws<ScriptException>(() => ScriptHost.Record(Deck, size: (301, 600))).Message);
    }

    [Fact]
    public void The_commands_accept_a_size_and_the_render_gives_the_mp4_a_name_with_the_size()
    {
        var script = Path.Combine(_folder, "deck.js");
        File.WriteAllText(script, Deck);
        var output = new StringWriter();
        var error = new StringWriter();

        Assert.Equal(0, Cli.Run(["inspect", script, "--size", "tall"], output, error));
        Assert.Equal(0, Cli.Run(["inspect", script, "--size", "600x300"], output, error));
        Assert.Equal(0, Cli.Run(["render", script, "--size", "square"], output, error));
        Assert.Equal(1, Cli.Run(["inspect", script, "--size", "large"], output, error));

        Assert.Contains("\"width\":1080,\"height\":1920", output.ToString());
        Assert.Contains("\"width\":600,\"height\":300", output.ToString());
        Assert.True(File.Exists(Path.Combine(_folder, "deck-1080x1080.mp4")));
        Assert.Contains("\"large\" is not a frame size", error.ToString());
    }

    [Fact]
    public void A_bundle_has_a_fixed_size()
    {
        var bundle = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(ScriptHost.Record(Deck), bundle);
        var error = new StringWriter();

        Assert.Equal(1, Cli.Run(["inspect", bundle, "--size", "tall"], new StringWriter(), error));

        Assert.Contains("A bundle has a fixed frame size", error.ToString());
    }
}
