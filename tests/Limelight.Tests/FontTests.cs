using Limelight.Core;

namespace Limelight.Tests;

public class FontTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-font").FullName;
    private static readonly string Media = Path.Combine(AppContext.BaseDirectory, "Media");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static Timeline Record(string options) => ScriptHost.Record(
        "presentation({ width: 400, height: 100, fps: 10 });\n" +
        "scene('one', s => { s.text('Limelight', { x: 200, y: 50, size: 60" + options + " }); s.wait(1); });", Media);

    private static byte[] Frame(Timeline timeline)
    {
        using var renderer = new FrameRenderer(timeline);
        return renderer.Render(0).ToArray();
    }

    /// <summary>The sum of the red channel, which grows with the area that the text covers.</summary>
    private static long Ink(byte[] pixels)
    {
        long sum = 0;
        for (var i = 0; i < pixels.Length; i += 4) sum += pixels[i];
        return sum;
    }

    /// <summary>The first column and the last column that hold a part of the text.</summary>
    private static (int Left, int Right) Extent(byte[] pixels)
    {
        int left = int.MaxValue, right = -1;
        for (var y = 0; y < 100; y++)
            for (var x = 0; x < 400; x++)
                if (pixels[(y * 400 + x) * 4] > 128)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                }
        return (left, right);
    }

    [Fact]
    public void Text_with_no_font_uses_the_typeface_that_is_inside_limelight()
    {
        Assert.Equal("Inter", Fonts.Default().FamilyName);
        Assert.Equal("Inter", Fonts.Default(bold: true).FamilyName);

        // The width of this text comes from the Inter font file, thus it is the same on each platform.
        var (left, right) = Extent(Frame(Record("")));
        Assert.InRange(right - left, 247, 253);
        Assert.InRange((left + right) / 2.0, 197, 203);
    }

    [Fact]
    public void Bold_text_covers_more_area_than_regular_text()
    {
        var regular = Ink(Frame(Record("")));
        var bold = Ink(Frame(Record(", bold: true")));

        Assert.True(bold > regular * 1.15, $"Bold is {bold} and regular is {regular}.");
    }

    [Fact]
    public void Text_can_use_a_font_file()
    {
        var custom = Frame(Record(", font: 'custom.ttf'"));

        Assert.False(custom.AsSpan().SequenceEqual(Frame(Record(""))));
        // The test font file is the bold weight of Inter.
        Assert.True(custom.AsSpan().SequenceEqual(Frame(Record(", bold: true"))));
    }

    [Fact]
    public void A_font_file_that_does_not_exist_gives_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record(", font: 'nothing.ttf'"));

        Assert.Contains("nothing.ttf", error.Message);
    }

    [Fact]
    public void A_bundle_holds_the_font_file_of_a_text_node()
    {
        var script = Record(", font: 'custom.ttf'");
        Bundle.Write(script, _folder);
        var bundle = Bundle.Read(_folder);

        var font = bundle.Scenes[0].Nodes[0].Font;
        Assert.Equal(Path.GetFullPath(_folder), Path.GetDirectoryName(font));
        Assert.True(Frame(bundle).AsSpan().SequenceEqual(Frame(script)));
    }
}
