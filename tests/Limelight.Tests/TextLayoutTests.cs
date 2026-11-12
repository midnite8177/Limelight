using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class TextLayoutTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-text").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Timeline Record(string body) => ScriptHost.Record(
        "presentation({ width: 600, height: 300, fps: 10 });\nscene('one', s => {\n" + body + "\ns.wait(1);\n});");

    private static byte[] Frame(Timeline timeline, bool captions = false)
    {
        using var renderer = new FrameRenderer(timeline) { ShowCaptions = captions };
        return renderer.Render(0).ToArray();
    }

    /// <summary>The first and the last column, and the first and the last row, that hold a bright pixel.</summary>
    private static (int Left, int Right, int Top, int Bottom) Extent(byte[] pixels)
    {
        int left = 600, right = -1, top = 300, bottom = -1;
        for (var y = 0; y < 300; y++)
            for (var x = 0; x < 600; x++)
                if (pixels[(y * 600 + x) * 4] > 128)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
        return (left, right, top, bottom);
    }

    /// <summary>The number of groups of rows that hold a bright pixel, with dark rows between the groups.</summary>
    private static int Rows(byte[] pixels)
    {
        var count = 0;
        var inside = false;
        for (var y = 0; y < 300; y++)
        {
            var bright = Enumerable.Range(0, 600).Any(x => pixels[(y * 600 + x) * 4] > 128);
            if (bright && !inside) count++;
            inside = bright;
        }
        return count;
    }

    private static JsonElement Node(Timeline timeline) =>
        JsonDocument.Parse(Manifest.StateJson(timeline, 0)).RootElement.GetProperty("nodes")[0];

    [Fact]
    public void A_line_break_in_a_text_starts_a_new_line()
    {
        var one = Frame(Record("s.text('HHHH', { x: 300, y: 150, size: 40 });"));
        var two = Frame(Record("s.text('HHHH\\nHHHH', { x: 300, y: 150, size: 40 });"));

        Assert.Equal(1, Rows(one));
        Assert.Equal(2, Rows(two));

        // The two lines are centered on y as a block, and the line distance is 1.25 times the size.
        var (_, _, top, bottom) = Extent(two);
        Assert.InRange((top + bottom) / 2.0, 147, 153);
        Assert.InRange(bottom - top, 50 + 24, 50 + 34);
    }

    [Fact]
    public void The_line_height_sets_the_distance_between_the_lines()
    {
        var near = Extent(Frame(Record("s.text('HHHH\\nHHHH', { x: 300, y: 150, size: 40, lineHeight: 1 });")));
        var far = Extent(Frame(Record("s.text('HHHH\\nHHHH', { x: 300, y: 150, size: 40, lineHeight: 2 });")));

        Assert.InRange((far.Bottom - far.Top) - (near.Bottom - near.Top), 38, 42);
    }

    [Fact]
    public void The_align_sets_which_side_of_the_text_is_at_x()
    {
        var left = Extent(Frame(Record("s.text('HHHH', { x: 300, y: 150, size: 40, align: 'left' });")));
        var center = Extent(Frame(Record("s.text('HHHH', { x: 300, y: 150, size: 40 });")));
        var right = Extent(Frame(Record("s.text('HHHH', { x: 300, y: 150, size: 40, align: 'right' });")));

        Assert.InRange(left.Left, 300, 306);
        Assert.InRange(right.Right, 294, 300);
        Assert.InRange((center.Left + center.Right) / 2.0, 298, 302);
    }

    [Fact]
    public void Lines_with_a_left_align_start_at_the_same_column()
    {
        var timeline = Record("s.text('HHHHHHHH\\nHH', { x: 100, y: 150, size: 40, align: 'left' });");
        var pixels = Frame(timeline);

        int First(int fromRow, int toRow) => Enumerable.Range(0, 600)
            .First(x => Enumerable.Range(fromRow, toRow - fromRow).Any(y => pixels[(y * 600 + x) * 4] > 128));
        Assert.Equal(First(100, 148), First(152, 200));
    }

    [Fact]
    public void A_text_with_a_width_goes_on_to_a_new_line_at_a_space()
    {
        var wide = Record("s.text('one two three four five six seven', { x: 300, y: 150, size: 30 });");
        var narrow = Record("s.text('one two three four five six seven', { x: 300, y: 150, size: 30, width: 200 });");

        Assert.Equal(1, Rows(Frame(wide)));
        Assert.InRange(Rows(Frame(narrow)), 2, 4);
        var extent = Extent(Frame(narrow));
        Assert.InRange(extent.Right - extent.Left, 100, 200);
    }

    [Fact]
    public void A_wrap_keeps_the_spaces_at_the_start_of_a_line()
    {
        using var font = Fonts.For(new Node { Kind = NodeKind.Text, Size = 30, Mono = true });

        var block = TextLayout.Of("    if (ready) start();", font, 250, 40);

        Assert.True(block.Lines.Count >= 2);
        Assert.StartsWith("    if", block.Lines[0]);
        Assert.False(block.Lines[1].StartsWith(' '));
    }

    [Fact]
    public void The_monospace_typeface_gives_each_character_the_same_width()
    {
        var thin = Extent(Frame(Record("s.text('iiiiiiii', { x: 100, y: 150, size: 40, mono: true, align: 'left' });")));
        var wide = Extent(Frame(Record("s.text('MMMMMMMM', { x: 100, y: 150, size: 40, mono: true, align: 'left' });")));
        var inter = Extent(Frame(Record("s.text('iiiiiiii', { x: 100, y: 150, size: 40, align: 'left' });")));

        // Eight characters of 0.6 times the size each. The ink of "i" is narrower than its cell.
        Assert.InRange(wide.Right - wide.Left, 180, 194);
        Assert.InRange(thin.Right - thin.Left, 165, 190);
        Assert.True(inter.Right - inter.Left < 110);
        Assert.Equal("JetBrains Mono", Fonts.Mono().FamilyName);
    }

    [Fact]
    public void The_inspect_output_gives_the_measured_size_of_a_text_node()
    {
        var node = Node(Record("s.text('one two three four five six seven', { x: 300, y: 150, size: 30, width: 200, align: 'left' });"));

        Assert.InRange(node.GetProperty("width").GetDouble(), 100, 200);
        var lines = node.GetProperty("lines").GetInt32();
        Assert.InRange(lines, 2, 4);
        Assert.Equal(lines * 30 * 1.25, node.GetProperty("height").GetDouble(), 1);
        Assert.Equal("left", node.GetProperty("align").GetString());
    }

    [Fact]
    public void A_long_caption_stays_in_the_frame()
    {
        var timeline = Record("s.caption('" + string.Join(" ", Enumerable.Repeat("words", 40)) + "');");

        var extent = Extent(Frame(timeline, captions: true));

        Assert.InRange(extent.Left, 40, 300);
        Assert.InRange(extent.Right, 300, 560);
        Assert.True(Rows(Frame(timeline, captions: true)) >= 2);
    }

    [Fact]
    public void An_align_that_does_not_exist_gives_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.text('x', { align: 'middle' });"));

        Assert.Contains("middle", error.Message);
    }

    [Fact]
    public void A_bundle_keeps_the_text_layout()
    {
        var script = Record("s.text('    const a = 1;\\nreturn a + 2;', { x: 60, y: 150, size: 28, mono: true, bold: true, align: 'left', width: 300, lineHeight: 1.6 });");
        Bundle.Write(script, _folder);

        Assert.True(Frame(Bundle.Read(_folder)).AsSpan().SequenceEqual(Frame(script)));
        Assert.Equal(2, Rows(Frame(script)));
    }
}
