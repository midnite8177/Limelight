using Limelight.Core;
using SkiaSharp;

namespace Limelight.Tests;

public class PictureShadowTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-shadow").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>A picture of 200 by 200 pixels: a red square of 100 pixels at its center, and a clear area around it.</summary>
    private void WritePicture()
    {
        using var bitmap = new SKBitmap(new SKImageInfo(200, 200, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            using var red = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(new SKRect(50, 50, 150, 150), red);
        }
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(_folder, "square.png"), data.ToArray());
    }

    private const string Shadow = "shadow: { x: 30, y: 30, blur: 0, color: '#000000', opacity: 1 }";

    private Timeline Record(string body)
    {
        WritePicture();
        return ScriptHost.Record($"presentation({{ width: 400, height: 400, fps: 10, background: '#ffffff' }});\nscene('a', s => {{ {body} s.wait(1); }});", _folder);
    }

    private static (byte, byte, byte) Pixel(Timeline timeline, int x, int y)
    {
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(0.5);
        var i = (y * timeline.Width + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    private static readonly (byte, byte, byte) Red = (255, 0, 0), Black = (0, 0, 0), White = (255, 255, 255);

    /// <summary>
    /// The picture is at the center of the frame, thus its square is from 150 to 250 and its rectangle from 100 to
    /// 300. The shadow is 30 pixels to the right and down.
    /// </summary>
    private static void AssertShadowOfTheSquare(Timeline timeline)
    {
        Assert.Equal(Red, Pixel(timeline, 200, 200));
        // The shadow of the square shows at its right bottom corner.
        Assert.Equal(Black, Pixel(timeline, 265, 265));
        // The clear area of the picture has no shadow: not in it, and not at the right bottom corner of its rectangle.
        Assert.Equal(White, Pixel(timeline, 120, 120));
        Assert.Equal(White, Pixel(timeline, 315, 315));
    }

    [Fact]
    public void The_shadow_of_a_picture_with_a_clear_area_follows_the_shape_in_the_picture()
    {
        AssertShadowOfTheSquare(Record($"s.image('square.png', {{ x: 200, y: 200, {Shadow} }});"));
    }

    [Fact]
    public void The_shadow_follows_the_shape_for_a_picture_in_a_group()
    {
        AssertShadowOfTheSquare(Record($"const g = s.group({{ x: 200, y: 200 }}); g.image('square.png', {{ {Shadow} }});"));
    }

    [Fact]
    public void The_shadow_of_an_embedded_scene_with_no_background_follows_its_nodes()
    {
        // The embedded scene has the size of the frame and one red square at its center.
        AssertShadowOfTheSquare(Record($"s.embed(inner => {{ inner.rect({{ x: 200, y: 200, width: 100, height: 100, fill: '#ff0000' }}); }}, {{ x: 200, y: 200, {Shadow} }});"));
    }

    [Fact]
    public void A_picture_with_no_clear_area_has_the_shadow_of_its_rectangle()
    {
        var timeline = Record($"s.embed(inner => {{ inner.rect({{ x: 200, y: 200, width: 100, height: 100, fill: '#ff0000' }}); }}, {{ x: 200, y: 200, width: 200, background: '#00ff00', {Shadow} }});");

        // The embedded scene is 200 by 200 with a green background, from 100 to 300. Its shadow shows at the right bottom corner of that rectangle.
        Assert.Equal(Black, Pixel(timeline, 315, 315));
        Assert.Equal((0, 255, 0), Pixel(timeline, 120, 120));
    }
}
