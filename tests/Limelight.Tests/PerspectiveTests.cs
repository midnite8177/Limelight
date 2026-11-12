using Limelight.Core;

namespace Limelight.Tests;

public class PerspectiveTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-3d").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Timeline Record(string body, string options = "") => ScriptHost.Record(
        "presentation({ width: 400, height: 400, fps: 10" + options + " });\nscene('one', s => {\n" + body + "\ns.wait(2);\n});");

    private static byte[] Frame(Timeline timeline, double time = 0)
    {
        using var renderer = new FrameRenderer(timeline);
        return renderer.Render(time).ToArray();
    }

    private static (byte R, byte G, byte B) Pixel(byte[] pixels, int x, int y) =>
        (pixels[(y * 400 + x) * 4], pixels[(y * 400 + x) * 4 + 1], pixels[(y * 400 + x) * 4 + 2]);

    /// <summary>The first column and the last column, and the first row and the last row, that hold a red pixel.</summary>
    private static (int Left, int Right, int Top, int Bottom) RedExtent(byte[] pixels)
    {
        int left = 400, right = -1, top = 400, bottom = -1;
        for (var y = 0; y < 400; y++)
            for (var x = 0; x < 400; x++)
                if (Pixel(pixels, x, y) is { R: > 200, G: < 60 })
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
        return (left, right, top, bottom);
    }

    private const string Red = "x: 200, y: 200, width: 100, height: 100, fill: '#ff0000'";

    [Fact]
    public void A_node_that_is_nearer_to_the_viewer_is_larger()
    {
        // The perspective is 800. At z = 400 the node is at half the distance, thus it has two times the size.
        var flat = RedExtent(Frame(Record($"s.rect({{ {Red} }});")));
        var near = RedExtent(Frame(Record($"s.rect({{ {Red}, z: 400 }});")));
        var far = RedExtent(Frame(Record($"s.rect({{ {Red}, z: -800 }});")));

        Assert.InRange(flat.Right - flat.Left, 98, 100);
        Assert.InRange(near.Right - near.Left, 197, 201);
        Assert.InRange(far.Right - far.Left, 48, 51);
    }

    [Fact]
    public void A_node_away_from_the_center_moves_from_the_center_when_it_comes_nearer()
    {
        var flat = RedExtent(Frame(Record("s.rect({ x: 300, y: 200, width: 40, height: 40, fill: '#ff0000' });")));
        var near = RedExtent(Frame(Record("s.rect({ x: 300, y: 200, width: 40, height: 40, fill: '#ff0000', z: 400 });")));

        Assert.InRange((flat.Left + flat.Right) / 2.0, 299, 301);
        Assert.InRange((near.Left + near.Right) / 2.0, 399 - 42, 401);
        Assert.True(near.Left > 355);
    }

    [Fact]
    public void A_rotation_around_the_vertical_axis_makes_a_node_narrow_and_its_near_edge_tall()
    {
        var turned = RedExtent(Frame(Record($"s.rect({{ {Red}, rotationY: 60 }});")));

        // The width is about 100 * cos(60 degrees). The height stays about 100, and the near edge is taller.
        Assert.InRange(turned.Right - turned.Left, 44, 56);
        Assert.InRange(turned.Bottom - turned.Top, 100, 112);

        var pixels = Frame(Record($"s.rect({{ {Red}, rotationY: 60 }});"));
        int Height(int x) => Enumerable.Range(0, 400).Count(y => Pixel(pixels, x, y) is { R: > 200, G: < 60 });
        Assert.NotEqual(Height(turned.Left + 3), Height(turned.Right - 3));
    }

    [Fact]
    public void A_rotation_around_the_horizontal_axis_makes_a_node_short()
    {
        var turned = RedExtent(Frame(Record($"s.rect({{ {Red}, rotationX: 60 }});")));

        Assert.InRange(turned.Bottom - turned.Top, 44, 56);
        Assert.InRange(turned.Right - turned.Left, 100, 112);
    }

    [Fact]
    public void A_smaller_perspective_distance_gives_a_stronger_effect()
    {
        var weak = RedExtent(Frame(Record($"s.rect({{ {Red}, z: 200 }});", ", perspective: 2000")));
        var strong = RedExtent(Frame(Record($"s.rect({{ {Red}, z: 200 }});", ", perspective: 400")));

        Assert.InRange(weak.Right - weak.Left, 109, 113);
        Assert.InRange(strong.Right - strong.Left, 197, 201);
    }

    [Fact]
    public void The_nodes_of_a_group_move_and_turn_with_the_group()
    {
        var timeline = Record("""
            const g = s.group({ x: 200, y: 200 });
            g.rect({ x: 100, y: 0, width: 40, height: 40, fill: '#ff0000' });
            s.play(g.to({ rotation: 90 }, 1, 'linear'));
            """);

        var start = RedExtent(Frame(timeline, 0));
        Assert.InRange((start.Left + start.Right) / 2.0, 299, 301);
        Assert.InRange((start.Top + start.Bottom) / 2.0, 199, 201);

        // A rotation of 90 degrees in the plane moves the node from the right of the group to below the group.
        var end = RedExtent(Frame(timeline, 1));
        Assert.InRange((end.Left + end.Right) / 2.0, 199, 201);
        Assert.InRange((end.Top + end.Bottom) / 2.0, 299, 301);
    }

    [Fact]
    public void The_opacity_of_a_group_applies_to_its_nodes()
    {
        var pixels = Frame(Record($"const g = s.group({{ opacity: 0.5 }}); g.rect({{ {Red} }});"));

        var (r, g, b) = Pixel(pixels, 200, 200);
        Assert.InRange(r, 120, 135);
        Assert.Equal((0, 0), (g, b));
    }

    [Fact]
    public void A_group_that_is_not_opaque_does_not_show_its_lower_node_through_its_upper_node()
    {
        var pixels = Frame(Record("""
            const g = s.group({ x: 200, y: 200, opacity: 0.5 });
            g.rect({ width: 100, height: 100, fill: '#0000ff' });
            g.rect({ width: 60, height: 60, fill: '#ff0000' });
            """));

        // The red node covers the blue node fully before the group gets its opacity.
        var (r, g, b) = Pixel(pixels, 200, 200);
        Assert.InRange(r, 120, 135);
        Assert.Equal((0, 0), (g, b));
        Assert.InRange(Pixel(pixels, 160, 200).B, 120, 135);
    }

    [Fact]
    public void A_group_in_a_group_multiplies_the_two_opacities()
    {
        var pixels = Frame(Record("""
            const outer = s.group({ x: 200, y: 200, opacity: 0.5 });
            const inner = outer.group({ opacity: 0.5 });
            inner.rect({ width: 100, height: 100, fill: '#ff0000' });
            """));

        Assert.InRange(Pixel(pixels, 200, 200).R, 58, 70);
    }

    [Fact]
    public void A_group_draws_its_near_node_above_its_far_node_in_any_sequence_of_the_script()
    {
        const string far = "g.rect({ width: 100, height: 100, fill: '#0000ff', z: -100 });";
        const string near = "g.rect({ width: 100, height: 100, fill: '#ff0000', z: 100 });";

        var farFirst = Frame(Record("const g = s.group({ x: 200, y: 200 });" + far + near));
        var nearFirst = Frame(Record("const g = s.group({ x: 200, y: 200 });" + near + far));

        Assert.Equal((255, 0, 0), Pixel(farFirst, 200, 200));
        Assert.Equal((255, 0, 0), Pixel(nearFirst, 200, 200));
    }

    [Fact]
    public void A_group_of_flat_nodes_keeps_the_sequence_of_the_script()
    {
        // The red node is nearer to the center of the frame than the blue node, and the script adds it first.
        var pixels = Frame(Record("""
            const g = s.group({ x: 300, y: 300 });
            g.rect({ x: -60, y: -60, width: 120, height: 120, fill: '#ff0000' });
            g.rect({ x: -30, y: -30, width: 120, height: 120, fill: '#0000ff' });
            """));

        Assert.Equal((0, 0, 255), Pixel(pixels, 250, 250));
        Assert.Equal((255, 0, 0), Pixel(pixels, 190, 190));
    }

    [Fact]
    public void A_group_that_turns_half_way_shows_its_other_side()
    {
        var timeline = Record("""
            const g = s.group({ x: 200, y: 200 });
            g.rect({ width: 100, height: 100, fill: '#0000ff', z: -100 });
            g.rect({ width: 100, height: 100, fill: '#ff0000', z: 100 });
            s.play(g.to({ rotationY: 180 }, 1, 'linear'));
            """);

        Assert.Equal((255, 0, 0), Pixel(Frame(timeline, 0), 200, 200));
        Assert.Equal((0, 0, 255), Pixel(Frame(timeline, 1), 200, 200));
    }

    [Fact]
    public void Nodes_of_the_scene_keep_the_sequence_of_the_script()
    {
        var pixels = Frame(Record("s.rect({ x: 200, y: 200, fill: '#ff0000', z: 100 }); s.rect({ x: 200, y: 200, fill: '#0000ff', z: -100 });"));

        Assert.Equal((0, 0, 255), Pixel(pixels, 200, 200));
    }

    [Fact]
    public void A_bundle_keeps_the_groups_the_depth_and_the_perspective()
    {
        var script = Record("""
            const g = s.group({ x: 200, y: 200, rotationX: 20 });
            const inner = g.group({ z: 50 });
            inner.rect({ width: 100, height: 100, fill: '#ff0000', rotationY: 30 });
            s.play(g.to({ rotationY: 120 }, 1));
            """, ", perspective: 600");
        Bundle.Write(script, _folder);
        var bundle = Bundle.Read(_folder);

        Assert.Equal(600, bundle.Perspective);
        Assert.Same(bundle.Scenes[0].Nodes[1], bundle.Scenes[0].Nodes[2].Parent);
        Assert.Same(bundle.Scenes[0].Nodes[0], bundle.Scenes[0].Nodes[1].Parent);
        Assert.True(Frame(bundle, 0.5).AsSpan().SequenceEqual(Frame(script, 0.5)));
        Assert.True(RedExtent(Frame(bundle, 0.5)).Right > 0);
    }
}
