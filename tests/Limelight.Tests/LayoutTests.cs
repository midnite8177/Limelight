using Limelight.Core;

namespace Limelight.Tests;

public class LayoutTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-layout").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Timeline Record(string body) => ScriptHost.Record(
        "presentation({ width: 400, height: 200, fps: 10 });\nscene('one', s => {\n" + body + "\ns.wait(1);\n});");

    private static byte[] Frame(Timeline timeline)
    {
        using var renderer = new FrameRenderer(timeline);
        return renderer.Render(0).ToArray();
    }

    private static (int Left, int Right, int Top, int Bottom) Extent(Timeline timeline, Func<(int R, int G, int B), bool> match)
    {
        var pixels = Frame(timeline);
        int left = 400, right = -1, top = 200, bottom = -1;
        for (var y = 0; y < 200; y++)
            for (var x = 0; x < 400; x++)
            {
                var i = (y * 400 + x) * 4;
                if (!match((pixels[i], pixels[i + 1], pixels[i + 2]))) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        return (left, right, top, bottom);
    }

    private static bool Red((int R, int G, int B) c) => c is { R: > 200, G: < 80, B: < 80 };
    private static bool Green((int R, int G, int B) c) => c is { G: > 200, R: < 80, B: < 80 };
    private static bool Blue((int R, int G, int B) c) => c is { B: > 200, R: < 80, G: < 80 };

    private const string Three = """
        c.rect({ width: 40, height: 20, fill: '#ff0000' });
        c.rect({ width: 60, height: 40, fill: '#00ff00' });
        c.rect({ width: 20, height: 60, fill: '#0000ff' });
        """;

    [Fact]
    public void A_row_puts_its_nodes_side_by_side_around_its_position()
    {
        var timeline = Record("s.row({ x: 200, y: 100, gap: 10 }, c => {" + Three + "});");

        // The row is 40 + 10 + 60 + 10 + 20 = 140 pixels wide, thus it goes from 130 to 270.
        Assert.Equal((130, 169, 90, 109), Extent(timeline, Red));
        Assert.Equal((180, 239, 80, 119), Extent(timeline, Green));
        Assert.Equal((250, 269, 70, 129), Extent(timeline, Blue));
    }

    [Fact]
    public void A_column_puts_its_nodes_one_below_the_other()
    {
        var timeline = Record("s.column({ x: 200, y: 100, gap: 10 }, c => {" + Three + "});");

        // The column is 20 + 10 + 40 + 10 + 60 = 140 pixels tall, thus it goes from 30 to 170.
        Assert.Equal((180, 219, 30, 49), Extent(timeline, Red));
        Assert.Equal((170, 229, 60, 99), Extent(timeline, Green));
        Assert.Equal((190, 209, 110, 169), Extent(timeline, Blue));
    }

    [Theory]
    [InlineData("start", 70, 70, 70)]
    [InlineData("end", 110, 90, 70)]
    public void The_align_of_a_row_puts_each_node_at_the_top_or_at_the_bottom(string align, int red, int green, int blue)
    {
        var timeline = Record($"s.row({{ x: 200, y: 100, align: '{align}' }}, c => {{{Three}}});");

        Assert.Equal((red, green, blue), (Extent(timeline, Red).Top, Extent(timeline, Green).Top, Extent(timeline, Blue).Top));
    }

    [Fact]
    public void The_anchor_of_a_container_sets_which_point_is_at_its_position()
    {
        var timeline = Record("s.row({ x: 50, y: 40, anchor: 'top-left' }, c => {" + Three + "});");

        Assert.Equal(50, Extent(timeline, Red).Left);
        Assert.Equal(40, Extent(timeline, Blue).Top);
    }

    [Fact]
    public void The_background_of_a_container_has_the_size_of_its_nodes_and_its_padding()
    {
        var timeline = Record("s.row({ x: 200, y: 100, gap: 10, padding: 15, background: { fill: '#808080' } }, c => {" + Three + "});");

        var back = Extent(timeline, c => c is { R: > 100, G: > 100, B: > 100 } and { R: < 160 });
        Assert.Equal((115, 284, 55, 144), back);
        Assert.Equal((130, 169), (Extent(timeline, Red).Left, Extent(timeline, Red).Right));
    }

    [Fact]
    public void A_fixed_width_with_justify_between_puts_the_same_space_between_the_nodes()
    {
        var timeline = Record("s.row({ x: 200, y: 100, width: 300, justify: 'between' }, c => {" + Three + "});");

        // The nodes need 120 pixels of 300, thus each of the two spaces is 90 pixels.
        Assert.Equal((50, 89), (Extent(timeline, Red).Left, Extent(timeline, Red).Right));
        Assert.Equal((180, 239), (Extent(timeline, Green).Left, Extent(timeline, Green).Right));
        Assert.Equal((330, 349), (Extent(timeline, Blue).Left, Extent(timeline, Blue).Right));
    }

    [Theory]
    [InlineData("center", 140)]
    [InlineData("end", 230)]
    public void A_fixed_width_with_a_justify_moves_the_nodes(string justify, int left)
    {
        var timeline = Record($"s.row({{ x: 200, y: 100, width: 300, justify: '{justify}' }}, c => {{{Three}}});");

        Assert.Equal(left, Extent(timeline, Red).Left);
    }

    [Fact]
    public void A_grid_puts_its_nodes_in_rows_of_columns_with_each_node_in_the_center_of_its_cell()
    {
        var timeline = Record("""
            s.grid({ x: 200, y: 100, columns: 2, gap: 10 }, c => {
              c.rect({ width: 40, height: 20, fill: '#ff0000' });
              c.rect({ width: 60, height: 40, fill: '#00ff00' });
              c.rect({ width: 20, height: 60, fill: '#0000ff' });
            });
            """);

        // The columns are 40 and 60 pixels wide, and the rows are 40 and 60 pixels tall.
        Assert.Equal((145, 184, 55, 74), Extent(timeline, Red));
        Assert.Equal((195, 254, 45, 84), Extent(timeline, Green));
        Assert.Equal((155, 174, 95, 154), Extent(timeline, Blue));
    }

    [Fact]
    public void A_text_in_a_container_gets_its_place_from_its_measured_size_for_each_align()
    {
        var timeline = Record("""
            s.column({ x: 200, y: 100, gap: 0, align: 'start' }, c => {
              c.rect({ width: 200, height: 10, fill: '#ff0000' });
              c.text('HHHH', { size: 30, fill: '#00ff00' });
              c.text('HHHH', { size: 30, fill: '#0000ff', align: 'right' });
            });
            """);

        var bar = Extent(timeline, Red);
        Assert.InRange(Extent(timeline, Green).Left, bar.Left, bar.Left + 5);
        Assert.InRange(Extent(timeline, Blue).Left, bar.Left, bar.Left + 5);
    }

    [Fact]
    public void A_container_in_a_container_keeps_its_padding()
    {
        var timeline = Record("""
            s.row({ x: 200, y: 100, gap: 20 }, row => {
              row.rect({ width: 40, height: 40, fill: '#ff0000' });
              row.column({ padding: 10, gap: 10 }, column => {
                column.rect({ width: 40, height: 20, fill: '#00ff00' });
                column.rect({ width: 40, height: 20, fill: '#0000ff' });
              });
            });
            """);

        // The column is 60 by 70 with its padding. The row is 40 + 20 + 60 = 120 wide, from 140 to 260.
        Assert.Equal((140, 179, 80, 119), Extent(timeline, Red));
        Assert.Equal((210, 249, 75, 94), Extent(timeline, Green));
        Assert.Equal((210, 249, 105, 124), Extent(timeline, Blue));
    }

    [Fact]
    public void A_change_of_one_node_moves_the_other_nodes()
    {
        var narrow = Record("s.row({ x: 200, y: 100 }, c => { c.rect({ width: 40, height: 20, fill: '#ff0000' }); c.rect({ width: 40, height: 20, fill: '#0000ff' }); });");
        var wide = Record("s.row({ x: 200, y: 100 }, c => { c.rect({ width: 140, height: 20, fill: '#ff0000' }); c.rect({ width: 40, height: 20, fill: '#0000ff' }); });");

        Assert.Equal(200, Extent(narrow, Blue).Left);
        Assert.Equal(250, Extent(wide, Blue).Left);
    }

    [Fact]
    public void The_box_and_the_scene_box_of_a_node_in_a_container_give_its_place()
    {
        var timeline = Record("""
            let blue;
            const row = s.row({ x: 200, y: 100, gap: 10 }, c => {
              c.rect({ width: 40, height: 20, fill: '#ff0000' });
              blue = c.rect({ width: 60, height: 40, fill: '#0000ff' });
            });
            const inRow = blue.box(), inScene = blue.sceneBox(), whole = row.box();
            s.text(JSON.stringify([inRow, inScene, whole]), { opacity: 0 });
            """);

        Assert.Equal(
            """[{"x":25,"y":0,"width":60,"height":40},{"x":225,"y":100,"width":60,"height":40},{"x":200,"y":100,"width":110,"height":40}]""",
            timeline.Scenes[0].Nodes[^1].Text);
    }

    [Fact]
    public void A_line_connects_two_nodes_of_different_containers_with_their_scene_boxes()
    {
        var timeline = Record("""
            let a, b;
            s.row({ x: 100, y: 60 }, c => { a = c.rect({ width: 40, height: 20, fill: '#ff0000' }); });
            s.row({ x: 300, y: 140 }, c => { b = c.rect({ width: 40, height: 20, fill: '#0000ff' }); });
            const from = a.sceneBox(), to = b.sceneBox();
            s.line({ x1: from.x, y1: from.y, x2: to.x, y2: to.y, thickness: 4, fill: '#00ff00' });
            """);

        // The line goes from the center of the first node to the center of the second node.
        var line = Extent(timeline, Green);
        Assert.InRange(line.Left, 96, 102);
        Assert.InRange(line.Right, 298, 304);
        Assert.InRange(line.Top, 56, 62);
        Assert.InRange(line.Bottom, 138, 144);
    }

    [Fact]
    public void An_animation_moves_a_container_and_changes_the_opacity_of_its_nodes()
    {
        var timeline = Record("""
            let red;
            const row = s.row({ x: 100, y: 100 }, c => { red = c.rect({ width: 40, height: 20, fill: '#ff0000', opacity: 0 }); });
            s.play(row.to({ x: 300 }, 1), red.to({ opacity: 1 }, 1));
            """);
        using var renderer = new FrameRenderer(timeline);

        var i = (100 * 400 + 300) * 4;
        Assert.Equal(255, renderer.Render(1)[i]);
    }

    [Theory]
    [InlineData("s.row({}, c => { const r = c.rect(); s.play(r.to({ x: 10 }, 1)); });", "its x or its y")]
    [InlineData("s.row({ gap: 10 });", "row() needs a body")]
    [InlineData("s.column({ align: 'left' }, c => {});", "left")]
    [InlineData("s.grid({ columns: 0 }, c => {});", "columns")]
    public void A_layout_error_names_its_cause(string body, string expected)
    {
        var error = Assert.Throws<ScriptException>(() => Record(body));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void The_scene_gives_the_size_of_the_frame()
    {
        var timeline = Record("s.row({ x: s.width / 2, y: s.height / 2 }, c => { c.rect({ width: 40, height: 20, fill: '#ff0000' }); });");

        Assert.Equal((180, 219, 90, 109), Extent(timeline, Red));
    }

    [Fact]
    public void A_bundle_gives_the_same_layout_with_no_layout_code()
    {
        var script = Record("s.row({ x: 200, y: 100, gap: 10, padding: 12, background: { fill: '#203040', radius: 10 } }, c => {" + Three + " c.text('Label', { size: 24 }); });");
        Bundle.Write(script, _folder);

        Assert.True(Frame(Bundle.Read(_folder)).AsSpan().SequenceEqual(Frame(script)));
    }
}
