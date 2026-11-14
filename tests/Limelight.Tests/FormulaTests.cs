using Limelight.Core;
using Limelight.Svg;

namespace Limelight.Tests;

// One test sets the SVG reader to nothing for a moment. The classes that use the reader are in one collection, thus they do not run at the same time.
[Collection("SVG reader")]
public class FormulaTests
{
    public FormulaTests() => SvgImages.Register();

    private static Timeline Record(string body) => ScriptHost.Record($"presentation({{ width: 800, height: 400, fps: 10, background: '#000000' }});\nscene('one', s => {{\n{body}\n}});");

    /// <summary>The number of pixels of a frame with much of one color part and little of the two others.</summary>
    private static int Count(Timeline timeline, Func<byte, byte, byte, bool> test)
    {
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(0);
        var count = 0;
        for (var i = 0; i < pixels.Length; i += 4)
            if (test(pixels[i], pixels[i + 1], pixels[i + 2])) count++;
        return count;
    }

    [Fact]
    public void A_formula_is_an_image_node_with_the_color_of_its_fill()
    {
        var timeline = Record("s.formula(String.raw`E = mc^2`, { x: 400, y: 200, size: 100, fill: '#ff0000' }); s.wait(1);");

        var node = Assert.Single(timeline.Scenes[0].Nodes);
        Assert.Equal(NodeKind.Image, node.Kind);
        Assert.EndsWith(".png", node.Source);
        // The formula has five symbols of about the text size, and a height of about one line.
        Assert.InRange(node.Value(Node.WidthTrack, 0), 300, 500);
        Assert.InRange(node.Value(Node.HeightTrack, 0), 70, 130);
        Assert.True(Count(timeline, (r, g, b) => r > 200 && g < 40 && b < 40) > 2000);
        Assert.Equal(0, Count(timeline, (r, g, b) => g > 60 || b > 60));
    }

    [Fact]
    public void The_size_of_a_formula_follows_its_size_option_and_a_fraction_is_higher_than_one_line()
    {
        var timeline = Record("""
            s.formula(String.raw`a + b`, { x: 200, y: 100, size: 40 });
            s.formula(String.raw`a + b`, { x: 200, y: 300, size: 80 });
            s.formula(String.raw`\frac{a}{b}`, { x: 600, y: 200, size: 80 });
            s.wait(1);
            """);

        var nodes = timeline.Scenes[0].Nodes;
        Assert.Equal(2, nodes[1].Value(Node.WidthTrack, 0) / nodes[0].Value(Node.WidthTrack, 0), 1);
        Assert.True(nodes[2].Value(Node.HeightTrack, 0) > nodes[1].Value(Node.HeightTrack, 0) * 1.5);
    }

    [Fact]
    public void A_formula_goes_into_a_container_and_an_animation_changes_it()
    {
        var timeline = Record("""
            let f;
            s.row({ x: 400, y: 200, gap: 40 }, row => { row.text("Area:", { size: 50 }); f = row.formula(String.raw`\pi r^2`, { size: 50, opacity: 0 }); });
            s.play(f.to({ opacity: 1 }, 1));
            """);

        var (text, formula) = (timeline.Scenes[0].Nodes[1], timeline.Scenes[0].Nodes[2]);
        Assert.True(formula.Value(Node.X, 0) > text.Value(Node.X, 0));
        Assert.Equal((0.0, 1.0), (formula.Value(Node.Opacity, 0), formula.Value(Node.Opacity, 1)));
        Assert.Empty(Checker.Check(timeline));
    }

    [Fact]
    public void A_formula_that_is_not_correct_is_an_error_with_the_line_of_the_script()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.wait(1);\ns.formula(String.raw`\\frac{a}{b`);"));

        Assert.Contains("The formula \"\\frac{a}{b\" is not correct: Missing close brace", error.Message);
        Assert.EndsWith("The call is at line 4 of the script.", error.Message);
    }

    [Fact]
    public void The_svg_file_of_a_formula_has_a_size_in_pixels_and_its_color()
    {
        var svg = File.ReadAllText(Formula.ToSvgFile("x^2", 50, "#00ff00"));

        Assert.Matches("^<svg width=\"[\\d.]+\" height=\"[\\d.]+\" xmlns", svg);
        Assert.Contains("fill=\"#00ff00\"", svg);
        Assert.DoesNotContain("currentColor", svg);
        Assert.DoesNotContain("ex\"", svg);
    }
}
