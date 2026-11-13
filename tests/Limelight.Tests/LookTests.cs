using Limelight.Core;

namespace Limelight.Tests;

public class LookTests(MediaFolder media) : IClassFixture<MediaFolder>, IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-look").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private Timeline Record(string body, string options = "") => ScriptHost.Record(
        "presentation({ width: 400, height: 200, fps: 10" + options + " });\nscene('one', s => {\n" + body + "\ns.wait(2);\n});", media.Path);

    private static byte[] Frame(Timeline timeline, double time = 0, bool captions = false)
    {
        using var renderer = new FrameRenderer(timeline) { ShowCaptions = captions };
        return renderer.Render(time).ToArray();
    }

    private static (int R, int G, int B) Pixel(byte[] pixels, int x, int y) =>
        (pixels[(y * 400 + x) * 4], pixels[(y * 400 + x) * 4 + 1], pixels[(y * 400 + x) * 4 + 2]);

    [Fact]
    public void A_gradient_goes_from_its_first_color_to_its_last_color_in_the_direction_of_its_angle()
    {
        var pixels = Frame(Record("s.rect({ x: 200, y: 100, width: 300, height: 100, gradient: ['#ff0000', '#0000ff'], gradientAngle: 0 });"));

        Assert.True(Pixel(pixels, 55, 100) is { R: > 240, B: < 15 });
        Assert.True(Pixel(pixels, 345, 100) is { B: > 240, R: < 15 });
        var (r, _, b) = Pixel(pixels, 200, 100);
        Assert.InRange(r, 118, 138);
        Assert.InRange(b, 118, 138);
        Assert.Equal(Pixel(pixels, 200, 60), Pixel(pixels, 200, 140));
    }

    [Fact]
    public void The_default_gradient_goes_from_the_top_to_the_bottom()
    {
        var pixels = Frame(Record("s.rect({ x: 200, y: 100, width: 300, height: 160, gradient: ['#ff0000', '#0000ff'] });"));

        Assert.True(Pixel(pixels, 200, 25).R > 230);
        Assert.True(Pixel(pixels, 200, 175).B > 230);
        Assert.Equal(Pixel(pixels, 100, 100), Pixel(pixels, 300, 100));
    }

    [Fact]
    public void A_radial_gradient_goes_from_the_center_to_the_edge()
    {
        var pixels = Frame(Record("s.ellipse({ x: 200, y: 100, width: 180, height: 180, gradient: ['#ffffff', '#000000'], radial: true });"));

        Assert.True(Pixel(pixels, 200, 100).R > 240);
        Assert.InRange(Pixel(pixels, 245, 100).R, 100, 160);
        Assert.True(Pixel(pixels, 285, 100).R < 30);
    }

    [Fact]
    public void A_text_and_the_background_accept_a_gradient()
    {
        var text = Frame(Record("s.text('MMMMMM', { x: 200, y: 100, size: 90, bold: true, gradient: ['#ff0000', '#0000ff'], gradientAngle: 0 });"));
        var colors = Enumerable.Range(20, 360).Select(x => Pixel(text, x, 100)).Where(c => c.R + c.B > 200).ToArray();
        Assert.True(colors.First().R > colors.First().B);
        Assert.True(colors.Last().B > colors.Last().R);

        var back = Frame(Record("", ", background: ['#000000', '#00ff00'], backgroundAngle: 0"));
        Assert.True(Pixel(back, 5, 100).G < 15);
        Assert.InRange(Pixel(back, 200, 100).G, 118, 138);
        Assert.True(Pixel(back, 395, 100).G > 240);
    }

    [Fact]
    public void A_gradient_with_one_color_gives_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.rect({ gradient: ['#ff0000'] });"));
        Assert.Contains("two colors", error.Message);
    }

    [Fact]
    public void A_shadow_is_dark_below_the_node_and_soft_at_its_edge()
    {
        var plain = Frame(Record("s.rect({ x: 200, y: 80, width: 160, height: 60, fill: '#ffffff' });", ", background: '#808080'"));
        var shadow = Frame(Record("s.rect({ x: 200, y: 80, width: 160, height: 60, fill: '#ffffff', shadow: { y: 20, blur: 20, opacity: 1 } });", ", background: '#808080'"));

        Assert.Equal(128, Pixel(plain, 200, 122).R);
        Assert.True(Pixel(shadow, 200, 122).R < 40);
        Assert.InRange(Pixel(shadow, 200, 138).R, 41, 127);
        Assert.Equal(128, Pixel(shadow, 200, 170).R);
        Assert.Equal(255, Pixel(shadow, 200, 80).R);
    }

    [Fact]
    public void A_shadow_has_a_color_and_an_offset()
    {
        var pixels = Frame(Record("s.text('MMM', { x: 150, y: 100, size: 80, bold: true, fill: '#ffffff', shadow: { x: 60, y: 0, blur: 0, color: '#ff0000', opacity: 1 } });"));

        var red = Enumerable.Range(0, 400).Where(x => Pixel(pixels, x, 100) is { R: > 200, G: < 60 }).ToArray();
        var white = Enumerable.Range(0, 400).Where(x => Pixel(pixels, x, 100) is { R: > 200, G: > 200 }).ToArray();
        Assert.NotEmpty(red);
        Assert.InRange(red.Max() - white.Max(), 50, 62);
    }

    [Fact]
    public void A_blur_makes_the_edge_of_a_node_soft_and_an_animation_changes_it()
    {
        var timeline = Record("const box = s.rect({ x: 200, y: 100, width: 100, height: 100, fill: '#ffffff', blur: 30 }); s.play(box.to({ blur: 0 }, 1, 'linear'));");

        var soft = Frame(timeline, 0);
        Assert.InRange(Pixel(soft, 150, 100).R, 60, 200);
        Assert.InRange(Pixel(soft, 142, 100).R, 10, 130);

        var sharp = Frame(timeline, 1);
        Assert.Equal(255, Pixel(sharp, 151, 100).R);
        Assert.Equal(0, Pixel(sharp, 148, 100).R);
    }

    [Fact]
    public void A_backdrop_blur_makes_the_picture_below_a_rectangle_soft_and_only_inside_the_rectangle()
    {
        const string stripes = "for (let i = 0; i < 40; i++) s.rect({ x: 5 + i * 10, y: 100, width: 5, height: 200, fill: '#ffffff' });";
        var plain = Frame(Record(stripes));
        var glass = Frame(Record(stripes + "s.rect({ x: 200, y: 100, width: 200, height: 100, fill: '#000000', opacity: 0.01, backdropBlur: 30 });"));

        // Outside the rectangle the stripes are white and black. Inside, each pixel is a gray between them.
        Assert.Equal(Pixel(plain, 44, 30), Pixel(glass, 44, 30));
        Assert.Equal(255, Pixel(glass, 44, 100).R);
        Assert.Equal(0, Pixel(glass, 48, 100).R);
        foreach (var x in (int[])[164, 168, 204, 208])
            Assert.InRange(Pixel(glass, x, 100).R, 70, 190);
    }

    [Fact]
    public void A_caption_box_makes_the_picture_below_it_soft()
    {
        const string stripes = "for (let i = 0; i < 80; i++) s.rect({ x: 2 + i * 5, y: 100, width: 2, height: 200, fill: '#ffffff' }); s.caption('AAAAAA');";
        var pixels = Frame(Record(stripes), captions: true);

        // The row below the text and inside the box has no full white and no full black stripe.
        var values = Enumerable.Range(190, 20).Select(x => Pixel(pixels, x, 187).R).ToArray();
        Assert.True(values.Max() - values.Min() < 60, $"The stripes below the caption box go from {values.Min()} to {values.Max()}.");
    }

    [Fact]
    public void The_check_command_gives_no_contrast_finding_for_a_gradient()
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 1920, height: 1080, fps: 10, background: ['#000000', '#202020'] });
            scene('one', s => {
              s.text('A dark text on a dark gradient', { x: 960, y: 300, size: 60, fill: '#101010' });
              s.rect({ x: 960, y: 700, width: 900, height: 200, gradient: ['#ffffff', '#dddddd'] });
              s.text('A light text on a light box', { x: 960, y: 700, size: 60, fill: '#ffffff' });
              s.wait(2);
            });
            """);

        Assert.Empty(Checker.Check(timeline));
    }

    [Fact]
    public void A_bundle_keeps_the_gradients_the_shadows_and_the_blur()
    {
        var script = Record("""
            const card = s.rect({ x: 200, y: 100, width: 240, height: 120, radius: 16, gradient: ['#203050', '#101828'], shadow: { y: 10, blur: 24 } });
            const title = s.text('Card', { x: 200, y: 100, size: 50, bold: true, gradient: ['#b7f04a', '#3fa7d6'], gradientAngle: 0, blur: 12 });
            s.rect({ x: 200, y: 170, width: 300, height: 40, fill: '#ffffff', opacity: 0.1, backdropBlur: 16, radius: 8 });
            s.play(title.to({ blur: 0 }, 1));
            """, ", background: ['#0e1420', '#1b2a4a'], backgroundAngle: 45");
        Bundle.Write(script, _folder);
        var bundle = Bundle.Read(_folder);

        foreach (var time in (double[])[0, 0.5, 1])
            Assert.True(Frame(bundle, time).AsSpan().SequenceEqual(Frame(script, time)), $"The frame at {time} is different.");
    }
}
