using Limelight.Core;

namespace Limelight.Tests;

public class TextPartsTests
{
    private static Timeline Record(string body) =>
        ScriptHost.Record($"presentation({{ width: 800, height: 400, fps: 10, background: '#000000' }});\nscene('a', s => {{ {body} }});");

    private static Node[] Parts(Timeline timeline) => [.. timeline.Scenes[0].Nodes.Where(n => n.Part)];

    private static byte[] Frame(Timeline timeline, double time)
    {
        using var frames = new FrameRenderer(timeline);
        return frames.Render(time).ToArray();
    }

    [Fact]
    public void A_text_of_parts_has_the_picture_of_a_text_node_with_the_same_options()
    {
        const string options = "{ x: 400, y: 200, size: 90, bold: true, fill: '#ffffff', lineHeight: 1.4 }";
        var text = Frame(Record($"s.text('Wavy Type\\nAt Top', {options}); s.wait(1);"), 0.5);

        foreach (var by in (string[])["letter", "word", "line"])
        {
            var parts = Frame(Record($"s.split('Wavy Type\\nAt Top', {{ ...{options}, by: '{by}' }}); s.wait(1);"), 0.5);
            var different = Enumerable.Range(0, text.Length).Count(i => Math.Abs(text[i] - parts[i]) > 40);
            Assert.True(different < text.Length / 500, $"By {by}, {different} of {text.Length} values are different.");
        }
        Assert.Contains(text, value => value > 200);
    }

    [Fact]
    public void The_parts_are_the_letters_the_words_or_the_lines_of_the_text()
    {
        string[] Texts(string by) => [.. Parts(Record($"s.split('Go to it\\nnow', {{ x: 400, y: 200, by: '{by}' }}); s.wait(1);")).Select(p => p.Text)];

        Assert.Equal(["G", "o", "t", "o", "i", "t", "n", "o", "w"], Texts("letter"));
        Assert.Equal(["Go", "to", "it", "now"], Texts("word"));
        Assert.Equal(["Go to it", "now"], Texts("line"));
    }

    [Fact]
    public void A_text_of_parts_that_is_wider_than_its_width_goes_on_to_a_new_line()
    {
        var parts = Parts(Record("s.split('one two three four five six', { x: 400, y: 200, size: 60, width: 330, by: 'line' }); s.wait(1);"));

        Assert.True(parts.Length > 1);
        Assert.Equal("one two three four five six", string.Join(" ", parts.Select(p => p.Text)));
        // The lines are one below the other, around the y of the group.
        Assert.Equal(0, parts.Sum(p => p.Value(Node.Y, 0)), 3);
    }

    [Fact]
    public void The_in_animation_brings_each_part_from_the_given_values_to_its_own_values_one_after_the_other()
    {
        var timeline = Record("""
            const title = s.split("abc", { x: 400, y: 200, size: 80 });
            s.wait(1);
            s.play(title.in({ y: 50, opacity: 0, scale: 0.5 }, { each: 0.5, seconds: 1, easing: "linear" }));
            s.wait(1);
            """);
        var parts = Parts(timeline);

        // Each part has the given values from the start of the scene, thus it is not visible before its animation.
        Assert.All(parts, part => Assert.Equal((0, 50, 0.5), (part.Value(Node.Opacity, 0), part.Value(Node.Y, 0), part.Value(Node.Scale, 0))));
        // The second part starts half a second after the first part.
        Assert.Equal([0.5, 0, 0], parts.Select(part => part.Value(Node.Opacity, 1.5)));
        Assert.Equal([1, 0.5, 0], parts.Select(part => part.Value(Node.Opacity, 2)));
        Assert.All(parts, part => Assert.Equal((1, 0, 1), (part.Value(Node.Opacity, 3), part.Value(Node.Y, 3), part.Value(Node.Scale, 3))));
        // The animation ends when its last part ends.
        Assert.Equal(4, timeline.Duration);
    }

    [Fact]
    public void The_x_of_the_in_animation_is_a_distance_from_the_place_of_each_part()
    {
        var parts = Parts(Record("""
            const title = s.split("ab", { x: 400, y: 200, size: 80 });
            s.play(title.in({ x: -100 }, { seconds: 1 }));
            """));

        Assert.All(parts, part => Assert.Equal(-100, part.Value(Node.X, 0) - part.Value(Node.X, 5), 3));
        Assert.NotEqual(parts[0].Value(Node.X, 5), parts[1].Value(Node.X, 5));
    }

    [Fact]
    public void The_order_of_the_in_animation_selects_the_part_that_starts_first()
    {
        double[] Opacity(string order) => [.. Parts(Record($"const t = s.split('abcde', {{ x: 400, y: 200 }}); s.play(t.in({{ opacity: 0 }}, {{ each: 1, seconds: 1, easing: 'linear', order: '{order}' }}));"))
            .Select(part => part.Value(Node.Opacity, 1))];

        Assert.Equal([1, 0, 0, 0, 0], Opacity("start"));
        Assert.Equal([0, 0, 0, 0, 1], Opacity("end"));
        Assert.Equal([0, 0, 1, 0, 0], Opacity("center"));
        Assert.Equal([1, 0, 0, 0, 1], Opacity("edges"));
    }

    [Fact]
    public void The_out_animation_sends_each_part_to_the_given_values()
    {
        var parts = Parts(Record("""
            const title = s.split("ab", { x: 400, y: 200, size: 80 });
            s.wait(1);
            s.play(title.out({ y: -40, opacity: 0 }, { each: 1, seconds: 1, easing: "linear" }));
            """));

        Assert.Equal([(1, 0), (1, 0)], parts.Select(part => (part.Value(Node.Opacity, 1), part.Value(Node.Y, 1))));
        Assert.Equal([(0, -40), (1, 0)], parts.Select(part => (part.Value(Node.Opacity, 2), part.Value(Node.Y, 2))));
        Assert.Equal([(0, -40), (0, -40)], parts.Select(part => (part.Value(Node.Opacity, 3), part.Value(Node.Y, 3))));
    }

    [Fact]
    public void The_group_of_the_parts_moves_all_the_parts_and_a_group_has_the_split_function()
    {
        var timeline = Record("""
            const card = s.group({ x: 100, y: 50 });
            const title = card.split("ab", { x: 20, y: 30, size: 40, rotation: 10 });
            s.play(title.to({ x: 300 }, 1, "linear"));
            """);
        var nodes = timeline.Scenes[0].Nodes;

        Assert.Equal((NodeKind.Group, "ab", 10.0), (nodes[1].Kind, nodes[1].Text, nodes[1].Value(Node.Rotation, 0)));
        Assert.Same(nodes[0], nodes[1].Parent);
        Assert.All(Parts(timeline), part => Assert.Same(nodes[1], part.Parent));
        Assert.Equal(160, nodes[1].Value(Node.X, 0.5), 3);
    }

    [Fact]
    public void A_from_animation_starts_at_the_given_values_and_ends_at_the_values_of_the_node()
    {
        var timeline = Record("""
            const box = s.rect({ x: 400, y: 200, width: 50, height: 50 });
            s.wait(1);
            s.play(box.from({ y: 600, opacity: 0 }, 1, "linear"));
            s.wait(1);
            """);
        var box = timeline.Scenes[0].Nodes[0];

        Assert.Equal((600, 0), (box.Value(Node.Y, 0), box.Value(Node.Opacity, 0)));
        Assert.Equal((400, 0.5), (box.Value(Node.Y, 1.5), box.Value(Node.Opacity, 1.5)));
        Assert.Equal((200, 1), (box.Value(Node.Y, 2.5), box.Value(Node.Opacity, 2.5)));
    }

    [Fact]
    public void A_from_animation_after_an_earlier_animation_keeps_the_earlier_values_until_it_starts()
    {
        var timeline = Record("""
            const box = s.rect({ x: 100, y: 200, width: 50, height: 50 });
            s.play(box.to({ x: 300 }, 1, "linear"));
            s.play(box.from({ x: 700 }, 1, "linear"));
            """);
        var box = timeline.Scenes[0].Nodes[0];

        Assert.Equal([100, 200, 500, 300], new[] { 0, 0.5, 1.5, 2 }.Select(time => box.Value(Node.X, time)));
    }

    [Fact]
    public void A_wrong_kind_of_part_a_wrong_order_and_a_wrong_property_are_errors()
    {
        Assert.Contains("Use letter, word or line.", Assert.Throws<ScriptException>(() => Record("s.split('a', { by: 'syllable' });")).Message);
        Assert.Contains("Use start, end, center, edges or random.", Assert.Throws<ScriptException>(() => Record("s.split('a').in({}, { order: 'up' });")).Message);
        Assert.Contains("The property \"width\" of in() cannot change for a part.", Assert.Throws<ScriptException>(() => Record("s.split('a').in({ width: 5 });")).Message);
        Assert.Contains("The property \"color\" of this node cannot start from a value.", Assert.Throws<ScriptException>(() => Record("s.rect().from({ color: 5 });")).Message);
    }

    [Fact]
    public void The_check_does_not_find_that_the_letters_of_one_text_cover_each_other()
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 1920, height: 1080, background: "#000000" });
            scene("a", s => { s.split("Wavy Type", { x: 960, y: 540, size: 200, bold: true }); s.wait(2); });
            """);

        Assert.Empty(Checker.Check(timeline));
    }

    [Fact]
    public void The_review_counts_the_words_of_a_text_of_parts_and_not_its_letters()
    {
        var timeline = Record("s.split('Three short words', { x: 400, y: 200 }); s.wait(3);");

        Assert.Contains("1 text with 3 words.", Review.Text(timeline, []));
    }
}
