using Limelight.Core;

namespace Limelight.Tests;

public class MoveTests
{
    private static Timeline Record(string body, string settings = "") => ScriptHost.Record($"presentation({{ width: 400, height: 200, fps: 10, background: '#000000'{settings} }});\n{body}");

    /// <summary>The red, green and blue values of a pixel of a frame.</summary>
    private static (byte R, byte G, byte B) Pixel(Timeline timeline, double time, int x, int y)
    {
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(time);
        var i = (y * timeline.Width + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    private const string TwoScenes = """
        scene("a", { transition: "NAME", fadeOut: 0.5 }, s => { s.rect({ x: 100, y: 100, width: 100, height: 100, fill: "#ff0000" }); s.wait(1); });
        scene("b", { fadeIn: 0.5 }, s => { s.rect({ x: 300, y: 100, width: 100, height: 100, fill: "#0000ff" }); s.wait(2); });
        """;

    [Fact]
    public void A_transition_belongs_to_the_scene_that_follows_and_removes_the_fades_between_the_two_scenes()
    {
        var timeline = Record(TwoScenes.Replace("NAME", "push"));

        Assert.Equal([("", 0.0), ("push", 0.6)], timeline.Scenes.Select(s => (s.Transition, s.TransitionTime)));
        Assert.Equal((0.0, 0.0), (timeline.Scenes[0].FadeOut, timeline.Scenes[1].FadeIn));
        Assert.Equal(3, timeline.Duration);
    }

    [Fact]
    public void A_dissolve_shows_the_two_scenes_with_a_part_of_their_colors()
    {
        var timeline = Record(TwoScenes.Replace("NAME", "dissolve"));

        Assert.Equal((255, 0, 0), Pixel(timeline, 0.9, 100, 100));
        var old = Pixel(timeline, 1.3, 100, 100);
        var next = Pixel(timeline, 1.3, 300, 100);
        Assert.InRange(old.R, 60, 200);
        Assert.InRange(next.B, 60, 200);
        Assert.Equal(((byte)0, (byte)0, (byte)0), Pixel(timeline, 1.7, 100, 100));
        Assert.Equal(((byte)0, (byte)0, (byte)255), Pixel(timeline, 1.7, 300, 100));
    }

    [Fact]
    public void A_push_moves_the_old_scene_out_to_the_left_and_the_new_scene_in_from_the_right()
    {
        var timeline = Record("""
            scene("a", { transition: "push" }, s => { s.rect({ x: 350, y: 100, width: 60, height: 60, fill: "#ff0000" }); s.wait(1); });
            scene("b", s => { s.rect({ x: 50, y: 100, width: 60, height: 60, fill: "#0000ff" }); s.wait(2); });
            """);

        // In the middle of the transition, the old scene is half a frame to the left, and the new scene is half a frame to the right.
        Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(timeline, 1.3, 150, 100));
        Assert.Equal(((byte)0, (byte)0, (byte)255), Pixel(timeline, 1.3, 250, 100));
        Assert.Equal(((byte)0, (byte)0, (byte)0), Pixel(timeline, 1.3, 350, 100));
        Assert.Equal(((byte)0, (byte)0, (byte)255), Pixel(timeline, 2, 50, 100));
    }

    [Fact]
    public void A_push_moves_a_node_in_a_group_and_a_node_that_follows_a_camera()
    {
        var timeline = Record("""
            scene("a", { transition: "push" }, s => {
              s.row({ x: 350, y: 50 }, row => { row.rect({ width: 60, height: 60, fill: "#ff0000" }); });
              s.rect({ x: 350, y: 150, width: 60, height: 60, fill: "#00ff00" });
              s.play(s.camera.to({ x: 200.5 }, 0.5));
              s.wait(0.5);
            });
            scene("b", s => {
              s.column({ x: 50, y: 100 }, column => { column.rect({ width: 60, height: 60, fill: "#0000ff" }); });
              s.wait(2);
            });
            """);

        Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(timeline, 1.3, 150, 50));
        Assert.Equal(((byte)0, (byte)255, (byte)0), Pixel(timeline, 1.3, 150, 150));
        Assert.Equal(((byte)0, (byte)0, (byte)255), Pixel(timeline, 1.3, 250, 100));
        Assert.Equal(((byte)0, (byte)0, (byte)0), Pixel(timeline, 1.3, 350, 50));
        Assert.Equal(((byte)0, (byte)0, (byte)255), Pixel(timeline, 2, 50, 100));
    }

    [Fact]
    public void A_wipe_shows_the_new_scene_on_the_left_of_an_edge_and_the_old_scene_on_the_right()
    {
        var timeline = Record("""
            scene("a", { transition: "wipe" }, s => { s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#ff0000" }); s.wait(1); });
            scene("b", s => { s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#0000ff" }); s.wait(2); });
            """);

        Assert.Equal(((byte)0, (byte)0, (byte)255), Pixel(timeline, 1.3, 20, 100));
        Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(timeline, 1.3, 380, 100));
    }

    [Fact]
    public void The_presentation_sets_the_transition_of_each_scene_and_a_scene_can_have_none()
    {
        var timeline = Record("""
            scene("a", s => { s.wait(1); });
            scene("b", { transition: "none" }, s => { s.wait(1); });
            scene("c", { transitionTime: 0.2 }, s => { s.wait(1); });
            scene("d", s => { s.wait(1); });
            """, ", transition: 'zoom', transitionTime: 1");

        Assert.Equal([("", 0.0), ("zoom", 1.0), ("", 0.0), ("zoom", 0.2)], timeline.Scenes.Select(s => (s.Transition, s.TransitionTime)));
    }

    [Fact]
    public void A_transition_that_does_not_exist_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("scene('a', { transition: 'spin' }, s => { s.wait(1); });"));

        Assert.Contains("The transition \"spin\" does not exist. Use none, dissolve, push, wipe, zoom, slideUp, slideDown, slideRight, iris, blur, pixelate, glitch, fadeBlack, or the code of a shader.", error.Message);
    }

    [Fact]
    public void A_bundle_holds_the_transition()
    {
        var folder = Directory.CreateTempSubdirectory("limelight-move").FullName;
        try
        {
            var file = Path.Combine(folder, "deck" + Bundle.Extension);
            Bundle.WriteFile(Record(TwoScenes.Replace("NAME", "wipe")), file);

            Assert.Equal(("wipe", 0.6), (Bundle.Read(file).Scenes[1].Transition, Bundle.Read(file).Scenes[1].TransitionTime));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_node_with_an_id_moves_from_the_place_the_size_and_the_color_of_the_node_before()
    {
        var timeline = Record("""
            scene("a", s => {
              const box = s.rect({ id: "box", x: 100, y: 50, width: 40, height: 40, fill: "#ff0000" });
              s.play(box.to({ x: 150 }, 1));
            });
            scene("b", s => { s.rect({ id: "box", x: 300, y: 150, width: 80, height: 80, fill: "#0000ff" }); s.wait(2); });
            """);

        var box = timeline.Scenes[1].Nodes[0];
        // At the start, the node is where the other node was at the end of its scene, with its size and its color.
        Assert.Equal((150.0, 50.0, 0.5), (Math.Round(box.Value(Node.X, 1), 1), box.Value(Node.Y, 1), box.Value(Node.Scale, 1)));
        Assert.Equal((255.0, 0.0), (box.Value(Node.FillRed, 1), box.Value(Node.FillBlue, 1)));
        Assert.InRange(box.Value(Node.X, 1.3), 160, 290);
        Assert.Equal((300.0, 150.0, 1.0, 0.0, 255.0), (box.Value(Node.X, 1.6), box.Value(Node.Y, 1.6), box.Value(Node.Scale, 1.6), box.Value(Node.FillRed, 1.6), box.Value(Node.FillBlue, 1.6)));
        Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(timeline, 1, 150, 50));
    }

    [Fact]
    public void A_node_in_a_container_moves_from_the_place_of_the_node_before_in_the_scene()
    {
        var timeline = Record("""
            scene("a", s => { s.rect({ id: "box", x: 50, y: 50, width: 40, height: 40 }); s.wait(1); });
            scene("b", { moveTime: 1 }, s => {
              s.row({ x: 200, y: 100, gap: 20 }, row => {
                row.rect({ width: 40, height: 40 });
                row.rect({ id: "box", width: 40, height: 40 });
              });
              s.wait(2);
            });
            """);

        var (group, box) = (timeline.Scenes[1].Nodes[0], timeline.Scenes[1].Nodes[2]);
        Assert.Equal((50.0, 50.0), (group.Value(Node.X, 1) + box.Value(Node.X, 1), group.Value(Node.Y, 1) + box.Value(Node.Y, 1)));
        Assert.Equal((230.0, 100.0), (group.Value(Node.X, 2) + box.Value(Node.X, 2), group.Value(Node.Y, 2) + box.Value(Node.Y, 2)));
    }

    [Fact]
    public void A_node_with_no_node_before_and_a_node_that_the_script_made_later_do_not_move()
    {
        var timeline = Record("""
            scene("a", s => { s.rect({ id: "box", x: 50, y: 50 }); s.wait(1); });
            scene("b", s => { s.rect({ id: "other", x: 300, y: 150 }); s.wait(1); s.rect({ id: "box", x: 300, y: 50 }); s.wait(1); });
            """);

        Assert.All(timeline.Scenes[1].Nodes, node => Assert.Empty(node.Tracks[Node.X].Segments));
    }
}
