using Limelight.Core;

namespace Limelight.Tests;

public class ScriptLineTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-lines").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Deck = """
        presentation({ width: 400, height: 200, fps: 10 });

        scene("one", s => {
          s.rect({ x: 200, y: 100, width: 300, height: 100, fill: "#224466" });
          s.text("Hello", { x: 200, y: 100, size: 30 });
          s.column({ x: 60, y: 30 }, c => {
            c.text("In a column", { size: 24 });
          });
          s.wait(1);
        });
        scene("two", s => {
          s.text("This text is much too wide for a frame of 400 pixels", { x: 200, y: 100, size: 40 });
          s.wait(1);
        });
        """;

    [Fact]
    public void A_node_and_a_scene_have_the_line_of_the_script_that_made_them()
    {
        var timeline = ScriptHost.Record(Deck);

        Assert.Equal([3, 11], timeline.Scenes.Select(s => s.Line));
        Assert.Equal([(NodeKind.Rect, 4), (NodeKind.Text, 5), (NodeKind.Group, 6), (NodeKind.Text, 7)], timeline.Scenes[0].Nodes.Select(n => (n.Kind, n.Line)));
        Assert.All(timeline.Scenes[0].Nodes, n => Assert.Equal("", n.Origin));
    }

    [Fact]
    public void A_node_from_the_library_of_parts_has_the_line_of_the_call_in_the_script()
    {
        var timeline = ScriptHost.Record("import { start, listScene } from 'limelight/parts';\nstart();\n\nlistScene('list', 'A list', ['A point.']);\n");

        Assert.All(timeline.Scenes[0].Nodes, n => Assert.Equal((4, ""), (n.Line, n.Origin)));
        Assert.Equal(4, timeline.Scenes[0].Line);
    }

    [Fact]
    public void A_node_from_an_imported_file_has_the_line_of_the_script_and_the_place_in_that_file()
    {
        File.WriteAllText(Path.Combine(_folder, "slides.js"), "export function title(s, text) {\n  // A comment.\n  return s.text(text, { x: 200, y: 100 });\n}\n");

        var timeline = ScriptHost.Record("import { title } from './slides.js';\npresentation({ width: 400, height: 200, fps: 10 });\nscene('one', s => {\n  title(s, 'Hello');\n  s.wait(1);\n});\n", _folder);

        var node = Assert.Single(timeline.Scenes[0].Nodes);
        Assert.Equal((4, "slides.js:3"), (node.Line, node.Origin));
    }

    [Fact]
    public void A_finding_of_the_check_has_the_line_of_its_node()
    {
        var findings = Checker.Check(ScriptHost.Record(Deck));

        var finding = Assert.Single(findings, f => f.Kind == "outside" && f.Scene == "two");
        Assert.Equal(("two", 12), (finding.Scene, finding.Line));
        Assert.Contains("node 0, line 12:", Checker.Format(findings));
    }

    [Fact]
    public void An_error_from_a_function_of_the_script_api_has_the_line_of_the_call()
    {
        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record(
            "presentation({ width: 400, height: 200, fps: 10 });\nscene('one', s => {\n  const t = s.text('Hello');\n  s.play(t.to({ opacity: 0 }, 1, 'bounce'));\n});\n"));

        Assert.StartsWith("The easing \"bounce\" does not exist.", error.Message);
        Assert.EndsWith("The call is at line 4 of the script.", error.Message);
    }

    [Fact]
    public void The_state_at_a_time_shows_the_line_of_each_node()
    {
        var json = Manifest.StateJson(ScriptHost.Record(Deck), 0.5);

        Assert.Contains("\"sceneLine\": 3", json);
        Assert.Contains("\"line\": 5", json);
    }

    [Fact]
    public void A_point_of_a_frame_gives_the_node_that_the_script_made_last_at_that_point()
    {
        var timeline = ScriptHost.Record(Deck);

        Assert.Equal(1, NodePicker.At(timeline, 0.5, 200, 100)?.Index);
        Assert.Equal(0, NodePicker.At(timeline, 0.5, 60, 100)?.Index);
        Assert.Equal(3, NodePicker.At(timeline, 0.5, 60, 30)?.Index);
        Assert.Null(NodePicker.At(timeline, 0.5, 395, 195));
        Assert.Equal("Node 1 at (200, 100) at 0.50 s: text \"Hello\", line 5.", NodePicker.Describe(timeline, 0.5, 200, 100));
        Assert.Equal("No node is at (395, 195) at 0.50 s.", NodePicker.Describe(timeline, 0.5, 395, 195));
    }
}
