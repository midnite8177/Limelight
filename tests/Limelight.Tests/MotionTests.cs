using Limelight.Core;

namespace Limelight.Tests;

public class MotionTests
{
    private static Timeline Record(string body) => ScriptHost.Record($"presentation({{ width: 400, height: 200, fps: 10 }});\nscene('one', s => {{\n{body}\n}});");

    [Fact]
    public void Each_easing_starts_at_zero_and_ends_at_one()
    {
        Assert.Equal(12, Easing.Names.Count);
        foreach (var name in Easing.Names)
        {
            var ease = Easing.Named(name);
            Assert.True(Math.Abs(ease(0)) < 1e-9, $"{name} starts at {ease(0)}.");
            Assert.True(Math.Abs(ease(1) - 1) < 1e-9, $"{name} ends at {ease(1)}.");
        }
    }

    [Theory]
    [InlineData("spring", true)]
    [InlineData("easeOutBack", true)]
    [InlineData("easeOutElastic", true)]
    [InlineData("easeOutBounce", false)]
    [InlineData("easeOutCubic", false)]
    public void A_spring_goes_past_its_end_value_and_a_bounce_does_not(string name, bool past)
    {
        var ease = Easing.Named(name);
        var largest = Enumerable.Range(0, 101).Max(i => ease(i / 100.0));

        Assert.Equal(past, largest > 1.02);
    }

    [Fact]
    public void A_back_easing_goes_back_before_it_moves()
    {
        Assert.True(Easing.Named("easeInBack")(0.2) < 0);
    }

    [Fact]
    public void An_animation_with_a_spring_shows_a_value_past_its_end_and_stops_at_its_end()
    {
        var box = Record("const b = s.rect({ x: 100, y: 100 }); s.play(b.to({ x: 200 }, 1, 'spring'));").Scenes[0].Nodes[0];

        Assert.True(Enumerable.Range(0, 11).Max(i => box.Value(Node.X, i / 10.0)) > 205);
        Assert.Equal(200, box.Value(Node.X, 1));
    }

    [Fact]
    public void The_message_for_an_easing_that_does_not_exist_names_the_easings()
    {
        var error = Assert.Throws<ScriptException>(() => Record("const b = s.rect(); s.play(b.to({ x: 200 }, 1, 'jump'));"));

        Assert.Contains("The easing \"jump\" does not exist. Use linear, easeInQuad,", error.Message);
        Assert.Contains("spring, easeOutElastic, easeOutBounce.", error.Message);
    }

    [Fact]
    public void A_move_along_one_point_is_a_straight_line_with_the_same_speed()
    {
        var box = Record("const b = s.rect({ x: 100, y: 50 }); s.play(b.along([{ x: 300, y: 150 }], 2, 'linear'));").Scenes[0].Nodes[0];

        Assert.Equal((100.0, 50.0), (box.Value(Node.X, 0), box.Value(Node.Y, 0)));
        Assert.Equal((200.0, 100.0), (Math.Round(box.Value(Node.X, 1), 3), Math.Round(box.Value(Node.Y, 1), 3)));
        Assert.Equal((150.0, 75.0), (Math.Round(box.Value(Node.X, 0.5), 3), Math.Round(box.Value(Node.Y, 0.5), 3)));
        Assert.Equal((300.0, 150.0), (box.Value(Node.X, 2), box.Value(Node.Y, 2)));
    }

    [Fact]
    public void A_move_along_a_curve_goes_through_each_point_and_is_not_a_straight_line()
    {
        var timeline = Record("const b = s.rect({ x: 50, y: 100 }); s.play(b.along([{ x: 200, y: 20 }, { x: 350, y: 100 }], 2, 'linear')); s.play(b.to({ y: 150 }, 1));");
        var box = timeline.Scenes[0].Nodes[0];
        (double X, double Y) At(double time) => (box.Value(Node.X, time), box.Value(Node.Y, time));

        // The curve is the same on its two sides, thus the node is at the middle point at half of the time.
        Assert.InRange(At(1).X, 198, 202);
        Assert.InRange(At(1).Y, 19, 23);
        Assert.True(At(0.5).Y < 60, "The curve goes above the straight line between its points.");
        Assert.Equal((350.0, 100.0), At(2));
        // The node has the same speed on all of the curve.
        var steps = Enumerable.Range(0, 20).Select(i => Math.Sqrt(Math.Pow(At((i + 1) / 10.0).X - At(i / 10.0).X, 2) + Math.Pow(At((i + 1) / 10.0).Y - At(i / 10.0).Y, 2))).ToArray();
        Assert.True(steps.Max() / steps.Min() < 1.1, string.Join(", ", steps.Select(s => s.ToString("0.0"))));
        // The animation after the move starts at the end of the curve.
        Assert.Equal((350.0, 150.0), At(3));
        Assert.Equal(3, timeline.Duration);
    }

    [Fact]
    public void A_move_along_no_points_and_a_point_with_no_position_are_errors()
    {
        Assert.Contains("along() needs a list of points", Assert.Throws<ScriptException>(() => Record("const b = s.rect(); s.play(b.along([], 1));")).Message);
        Assert.Contains("Each point of along() needs an x and a y", Assert.Throws<ScriptException>(() => Record("const b = s.rect(); s.play(b.along([{ x: 1 }], 1));")).Message);
    }
}
