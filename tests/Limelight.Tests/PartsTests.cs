using Limelight.Core;

namespace Limelight.Tests;

public class PartsTests
{
    private const string Import = "import { start, useTheme, theme, titleScene, listScene, codeScene, diagramScene, chartScene, list, card, codeBlock, diagram, barChart, lineChart, heading } from 'limelight/parts';\n";

    private static Timeline Record(string body) => ScriptHost.Record(Import + body);

    private static Node[] Nodes(Timeline timeline, NodeKind kind, int scene = 0) => [.. timeline.Scenes[scene].Nodes.Where(n => n.Kind == kind)];

    [Fact]
    public void A_script_imports_the_library_of_parts_by_its_name_from_each_folder()
    {
        var folder = Directory.CreateTempSubdirectory("limelight-parts").FullName;
        try
        {
            var timeline = ScriptHost.Record(Import + "start(); titleScene('title', 'Parts', 'A line of text.');", folder);

            Assert.Equal((1920, 1080), (timeline.Width, timeline.Height));
            Assert.Equal("title", Assert.Single(timeline.Scenes).Name);
            Assert.Equal(["Parts", "A line of text."], Nodes(timeline, NodeKind.Text).Select(n => n.Text));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_table_puts_each_text_at_the_left_of_its_column_and_gives_one_animation_for_each_row()
    {
        var timeline = Record("""
            start();
            scene("one", s => {
              const { animations } = table(s, [["Output", "Command"], ["Linear MP4", "limelight render"], ["Live", "limelight present"]], { x: 960, y: 540 });
              if (animations.length !== 3 || animations[0].length !== 2) throw new Error("The table has " + animations.length + " rows.");
              s.stagger(0.2, ...animations);
              s.wait(1);
            });
            """.Replace("start();", "import { table } from 'limelight/parts';\nstart();"));

        var texts = Nodes(timeline, NodeKind.Text);
        Assert.Equal(["Output", "Command", "Linear MP4", "limelight render", "Live", "limelight present"], texts.Select(n => n.Text));
        Assert.All(texts, text => Assert.Equal(TextAlign.Left, text.Align));
        // The texts of one column have the same left edge.
        double Left(Node node) => Geometry.Bounds(timeline, node, 2)!.Value.Left;
        Assert.Equal(Left(texts[0]), Left(texts[2]), 1);
        Assert.Equal(Left(texts[1]), Left(texts[5]), 1);
        Assert.True(Left(texts[1]) > Left(texts[0]) + 100);
        Assert.Empty(Checker.Check(timeline));
    }

    [Fact]
    public void A_scene_function_gives_the_audience_the_time_to_read_its_texts()
    {
        var timeline = Record("""
            start();
            listScene("short", "A list", ["One point."]);
            listScene("long", "A list", ["This point has ten words, and each word needs time.", "This second point has the same number of words in it.", "The third point is not shorter than the two before it."]);
            """);

        Assert.True(timeline.Scenes[1].End - timeline.Scenes[1].Start > timeline.Scenes[0].End - timeline.Scenes[0].Start + 6);
        Assert.DoesNotContain("shows", Review.Text(timeline, []).Split("Pace:")[1].Split("Check:")[0]);
    }

    [Fact]
    public void Each_scene_function_accepts_a_note_for_the_presenter()
    {
        var timeline = Record("""
            start();
            titleScene("title", "Parts", "A line.", { presenterNote: "Note 1." });
            listScene("list", "A list", ["A point."], { presenterNote: "Note 2." });
            codeScene("code", "Code", "return 1;", { presenterNote: "Note 3." });
            diagramScene("flow", "A diagram", [{ id: "a", title: "First" }], [], { presenterNote: "Note 4." });
            chartScene("bars", "Bars", [{ label: "One", value: 1 }], { presenterNote: "Note 5." });
            """);

        Assert.Equal(["Note 1.", "Note 2.", "Note 3.", "Note 4.", "Note 5."], timeline.Notes.Select(n => n.Text));
        Assert.Equal(timeline.Scenes.Select(s => (s.Start, s.End)), timeline.Notes.Select(n => (n.Start, n.End)));
    }

    [Fact]
    public void Each_scene_function_makes_a_scene_with_no_layout_fault_and_a_hold_mark()
    {
        var timeline = Record("""
            start();
            titleScene("title", "Parts", "A presentation from a few calls.");
            listScene("list", "A list", ["The first point.", "The second point is longer than the first point.", "The third point."]);
            codeScene("code", "Code", "const total = add(40, 2);\nreturn total;", { note: "A note beside the code." });
            diagramScene("flow", "A diagram", [{ id: "a", title: "First", text: "The start." }, { id: "b", title: "Second", text: "The end." }], [["a", "b"]]);
            chartScene("bars", "Bars", [{ label: "One", value: 1 }, { label: "Two", value: 2 }]);
            chartScene("line", "A line", [{ label: "One", value: 1 }, { label: "Two", value: 4 }, { label: "Three", value: 2 }], { kind: "line" });
            """);

        Assert.Equal(["title", "list", "code", "flow", "bars", "line"], timeline.Scenes.Select(s => s.Name));
        Assert.Equal(6, timeline.Marks.Count(m => m.Kind == MarkKind.Hold));
        Assert.Empty(Checker.Check(timeline));
    }

    [Fact]
    public void The_points_of_a_list_come_in_one_after_the_other_with_the_dot_and_the_text_together()
    {
        var timeline = Record("start(); listScene('list', 'A list', ['One.', 'Two.', 'Three.']);");
        var texts = Nodes(timeline, NodeKind.Text).Where(n => n.Text.EndsWith('.')).ToArray();
        var dots = Nodes(timeline, NodeKind.Ellipse).Select(dot => dot.Parent!).ToArray();

        // The list waits 0.4 seconds, then each point starts 0.5 seconds after the point before it.
        Assert.Equal([0.0, 0.0, 0.0], texts.Select(t => t.Value(Node.Opacity, 0.4)));
        Assert.True(texts[0].Value(Node.Opacity, 0.7) > 0 && texts[1].Value(Node.Opacity, 0.7) == 0);
        Assert.True(texts[1].Value(Node.Opacity, 1.2) > 0 && texts[2].Value(Node.Opacity, 1.2) == 0);
        Assert.True(dots[1].Value(Node.Opacity, 1.2) > 0 && dots[2].Value(Node.Opacity, 1.2) == 0);
        Assert.All(texts, text => Assert.Equal(1, text.Value(Node.Opacity, 3)));
    }

    [Fact]
    public void The_arrow_of_a_diagram_goes_from_the_edge_of_one_box_to_the_edge_of_the_other_box()
    {
        var timeline = Record("""
            start();
            scene("flow", s => {
              const { boxes, lines } = diagram(s, { boxes: [{ id: "a", title: "First" }, { id: "b", title: "Second" }, { id: "c", title: "Third" }, { id: "d", title: "Fourth" }], links: [["a", "b"], ["a", "c"], ["a", "d"]], columns: 2 });
              const a = boxes.a.sceneBox(), b = boxes.b.sceneBox(), c = boxes.c.sceneBox(), d = boxes.d.sceneBox();
              s.text(JSON.stringify([a, b, c, d]), { opacity: 0 });
              s.wait(1);
            });
            """);
        var boxes = System.Text.Json.JsonDocument.Parse(timeline.Scenes[0].Nodes[^1].Text).RootElement.EnumerateArray()
            .Select(b => (X: b.GetProperty("x").GetDouble(), Y: b.GetProperty("y").GetDouble(), W: b.GetProperty("width").GetDouble(), H: b.GetProperty("height").GetDouble())).ToArray();
        var lines = Nodes(timeline, NodeKind.Line);

        // A box in the same row: one straight line from the right edge of the first box to a point before the second box.
        var (start, end) = (lines[0].Value(Node.X, 0), lines[0].Value(Node.X, 0) + lines[0].Points[^1].X);
        Assert.Equal(boxes[0].X + boxes[0].W / 2, start, 1);
        Assert.Equal(boxes[1].X - boxes[1].W / 2 - 12, end, 1);
        Assert.Single(lines[0].Points);

        // A box in the same column: one straight line down.
        Assert.Equal(boxes[0].Y + boxes[0].H / 2, lines[1].Value(Node.Y, 0), 1);
        Assert.Equal(0, lines[1].Points[^1].X, 1);

        // A box in a different row and a different column: a line with two corners that ends above that box.
        Assert.Equal(3, lines[2].Points.Count);
        Assert.Equal(boxes[3].X, lines[2].Value(Node.X, 0) + lines[2].Points[^1].X, 1);
        Assert.Equal(boxes[3].Y - boxes[3].H / 2 - 12, lines[2].Value(Node.Y, 0) + lines[2].Points[^1].Y, 1);
    }

    [Fact]
    public void The_bars_of_a_chart_grow_to_heights_in_the_ratio_of_their_values()
    {
        var timeline = Record("start(); chartScene('bars', 'Bars', [{ label: 'One', value: 1 }, { label: 'Two', value: 2 }, { label: 'Four', value: 4 }]);");
        var bars = Nodes(timeline, NodeKind.Rect).Where(n => n.AnchorY == 1).ToArray();

        Assert.Equal(3, bars.Length);
        Assert.All(bars, bar => Assert.Equal(0, bar.Value(Node.HeightTrack, 0)));
        var heights = bars.Select(bar => bar.Value(Node.HeightTrack, 5)).ToArray();
        Assert.Equal(2, heights[1] / heights[0], 3);
        Assert.Equal(4, heights[2] / heights[0], 3);
        Assert.Equal(520, heights[2], 3);
    }

    [Fact]
    public void The_line_of_a_line_chart_goes_through_one_point_for_each_value()
    {
        var timeline = Record("start(); chartScene('line', 'A line', [{ label: 'A', value: 0 }, { label: 'B', value: 10 }, { label: 'C', value: 5 }], { kind: 'line' });");
        var line = Nodes(timeline, NodeKind.Line).Single(n => n.Points.Count == 2);

        // The points are relative to the first point. The second value is the largest, thus its point is the highest.
        Assert.Equal((600.0, -460.0), (line.Points[0].X, line.Points[0].Y));
        Assert.Equal((1200.0, -230.0), (line.Points[1].X, line.Points[1].Y));
        Assert.Equal(0, line.Value(Node.Progress, 0));
        Assert.Equal(1, line.Value(Node.Progress, 4));
    }

    [Fact]
    public void A_change_of_the_theme_changes_the_parts()
    {
        var timeline = Record("useTheme({ accent: '#ff0000', title: 200 }); start(); titleScene('title', 'Parts');");
        var title = Nodes(timeline, NodeKind.Text)[0];

        Assert.Equal(200, title.Size);
        Assert.Equal("#ff0000", title.Gradient[0]);
    }

    [Fact]
    public void A_part_goes_into_a_container_of_the_script()
    {
        var timeline = Record("""
            start();
            scene("mix", s => {
              heading(s, "Two parts in one row");
              s.row({ x: s.width / 2, y: s.height / 2, gap: 60 }, row => {
                card(row, "A card", "With a line of text.");
                codeBlock(row, "return 1;", { title: "A code block" });
              });
              s.wait(1);
            });
            """);

        Assert.Empty(Checker.Check(timeline));
        Assert.Contains(Nodes(timeline, NodeKind.Text), n => n.Text == "return 1;" && n.Spans.Count == 2);
    }
}
