using Limelight.Core;

namespace Limelight.Tests;

public class LayerTests
{
    private const string Red = "s.rect({ x: 200, y: 100, width: 200, height: 100, fill: '#ff0000'RED })";
    private const string Blue = "s.rect({ x: 200, y: 100, width: 200, height: 100, fill: '#0000ff'BLUE })";

    private static Timeline Record(string body, string background = "#000000") =>
        ScriptHost.Record($"presentation({{ width: 400, height: 200, fps: 10, background: '{background}' }});\nscene('a', s => {{ {body} }});");

    /// <summary>A red rectangle, then a blue rectangle at the same place, each with its options.</summary>
    private static Timeline RedThenBlue(string red = "", string blue = "", string then = "s.wait(1);") =>
        Record($"const red = {Red.Replace("RED", red)}; const blue = {Blue.Replace("BLUE", blue)}; {then}");

    /// <summary>The color of the center of a frame.</summary>
    private static string Center(Timeline timeline, double time = 0.5)
    {
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(time);
        var i = (100 * timeline.Width + 200) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]) switch { (255, 0, 0) => "red", (0, 0, 255) => "blue", var other => other.ToString() };
    }

    [Fact]
    public void Nodes_with_no_layer_draw_in_the_sequence_of_the_script()
    {
        Assert.Equal("blue", Center(RedThenBlue()));
    }

    [Fact]
    public void A_node_with_a_larger_layer_draws_above_a_node_that_the_script_made_later()
    {
        Assert.Equal("red", Center(RedThenBlue(red: ", layer: 1")));
        Assert.Equal("red", Center(RedThenBlue(blue: ", layer: -1")));
    }

    [Fact]
    public void Nodes_with_the_same_layer_keep_the_sequence_of_the_script()
    {
        Assert.Equal("blue", Center(RedThenBlue(red: ", layer: 2", blue: ", layer: 2")));
    }

    [Fact]
    public void An_animation_of_the_layer_brings_a_node_to_the_front_and_to_the_back()
    {
        var timeline = RedThenBlue(then: "s.wait(1); s.play(red.to({ layer: 1 }, 0)); s.wait(1); s.play(red.to({ layer: -1 }, 0)); s.wait(1);");

        Assert.Equal(["blue", "red", "blue"], new[] { 0.5, 1.5, 2.5 }.Select(time => Center(timeline, time)));
    }

    [Fact]
    public void A_layer_of_a_node_in_a_group_applies_only_between_the_nodes_of_that_group()
    {
        var group = "const g = s.group({ x: 200, y: 100 }); g.rect({ width: 200, height: 100, fill: '#ff0000', layer: 9 }); g.rect({ width: 200, height: 100, fill: '#00ff00' });";

        // In the group, the red rectangle is above the green rectangle. The blue rectangle of the scene is above the group.
        Assert.Equal("red", Center(Record(group + " s.wait(1);")));
        Assert.Equal("blue", Center(Record(group + $" {Blue.Replace("BLUE", "")}; s.wait(1);")));
    }

    [Fact]
    public void A_group_with_a_layer_brings_its_nodes_above_a_node_that_the_script_made_later()
    {
        var timeline = Record($"const g = s.group({{ x: 200, y: 100, layer: 1 }}); g.rect({{ width: 200, height: 100, fill: '#ff0000' }}); {Blue.Replace("BLUE", "")}; s.wait(1);");

        Assert.Equal("red", Center(timeline));
    }

    [Fact]
    public void A_bundle_keeps_the_layer_and_its_animation()
    {
        var folder = Directory.CreateTempSubdirectory("limelight-layer").FullName;
        try
        {
            var file = Path.Combine(folder, "deck" + Bundle.Extension);
            Bundle.WriteFile(RedThenBlue(then: "s.wait(1); s.play(red.to({ layer: 1 }, 0)); s.wait(1);"), file);
            var read = Bundle.Read(file);

            Assert.Equal(["blue", "red"], new[] { 0.5, 1.5 }.Select(time => Center(read, time)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_node_at_a_point_is_the_node_that_draws_last()
    {
        Assert.Equal(1, NodePicker.At(RedThenBlue(), 0.5, 200, 100)?.Index);
        Assert.Equal(0, NodePicker.At(RedThenBlue(red: ", layer: 1"), 0.5, 200, 100)?.Index);
    }

    [Fact]
    public void The_check_uses_the_fill_that_draws_below_a_text()
    {
        // The white text is on a white background. With no layer, the black rectangle draws above the text, thus
        // the text is against the background.
        const string body = "s.text('Word', { x: 200, y: 100, size: 40, fill: '#ffffff'LAYER }); s.rect({ x: 200, y: 100, width: 300, height: 150, fill: '#000000' }); s.wait(2);";

        Assert.Contains(Checker.Check(Record(body.Replace("LAYER", ""), "#ffffff")), f => f.Kind == "contrast");
        Assert.DoesNotContain(Checker.Check(Record(body.Replace("LAYER", ", layer: 1"), "#ffffff")), f => f.Kind == "contrast");
    }

    [Fact]
    public void The_state_of_a_node_has_its_layer()
    {
        var state = Manifest.StateJson(RedThenBlue(red: ", layer: 3"), 0.5);

        Assert.Contains("\"layer\": 3", state);
    }

    [Fact]
    public void The_box_below_a_text_is_the_nearest_of_two_boxes_with_the_same_size()
    {
        // Two cards with the same size lie one on the other. The text of the top card is in its own card, but its
        // right end is outside the card below.
        const string body = """
            s.rect({ x: 150, y: 100, width: 200, height: 150, fill: '#202020' });
            s.rect({ x: 250, y: 100, width: 200, height: 150, fill: '#404040' });
            s.text('Wide words', { x: 240, y: 100, size: 30, fill: '#ffffff' });
            s.wait(2);
            """;

        Assert.DoesNotContain(Checker.Check(Record(body)), f => f.Kind == "overflow");
    }
}
