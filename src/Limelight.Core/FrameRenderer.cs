using SkiaSharp;

namespace Limelight.Core;

/// <summary>Draws the frame of a timeline at a given time. The pixels are RGBA, 8 bits for each channel.</summary>
public sealed class FrameRenderer : IDisposable
{
    private readonly Timeline _timeline;
    private readonly SKBitmap _bitmap;
    private readonly SKCanvas _canvas;

    public FrameRenderer(Timeline timeline)
    {
        _timeline = timeline;
        _bitmap = new SKBitmap(new SKImageInfo(timeline.Width, timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        _canvas = new SKCanvas(_bitmap);
    }

    /// <summary>Draws the frame and returns its pixels. The next call to Render overwrites the returned memory.</summary>
    public ReadOnlySpan<byte> Render(double time)
    {
        Draw(time);
        return _bitmap.GetPixelSpan();
    }

    public void WritePng(double time, string path)
    {
        Draw(time);
        using var data = _bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
    }

    /// <summary>Draws the frame into a rectangle of another canvas.</summary>
    public void DrawTo(SKCanvas canvas, double time, SKRect destination)
    {
        Draw(time);
        using var image = SKImage.FromBitmap(_bitmap);
        canvas.DrawImage(image, destination, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
    }

    private void Draw(double time)
    {
        _canvas.Clear(Color(_timeline.Background));
        var scene = _timeline.SceneAt(time);
        if (scene is null) return;
        foreach (var node in scene.Nodes) DrawNode(node, time);
        _canvas.Flush();
    }

    private void DrawNode(Node node, double time)
    {
        var opacity = Math.Clamp(node.Value(Node.Opacity, time), 0, 1);
        if (opacity <= 0) return;

        using var paint = new SKPaint { IsAntialias = true, Color = Color(node.Fill).WithAlpha((byte)Math.Round(opacity * 255)) };
        var scale = (float)node.Value(Node.Scale, time);

        _canvas.Save();
        _canvas.Translate((float)node.Value(Node.X, time), (float)node.Value(Node.Y, time));
        _canvas.RotateDegrees((float)node.Value(Node.Rotation, time));
        _canvas.Scale(scale);

        var halfWidth = (float)node.Width / 2;
        var halfHeight = (float)node.Height / 2;
        switch (node.Kind)
        {
            case NodeKind.Rect:
                _canvas.DrawRect(-halfWidth, -halfHeight, (float)node.Width, (float)node.Height, paint);
                break;
            case NodeKind.Ellipse:
                _canvas.DrawOval(0, 0, halfWidth, halfHeight, paint);
                break;
            case NodeKind.Text:
                using (var font = new SKFont(SKTypeface.Default, (float)node.Size))
                {
                    var metrics = font.Metrics;
                    var baseline = -(metrics.Ascent + metrics.Descent) / 2;
                    _canvas.DrawText(node.Text, 0, baseline, SKTextAlign.Center, font, paint);
                }
                break;
        }
        _canvas.Restore();
    }

    private static SKColor Color(string text) =>
        SKColor.TryParse(text, out var color)
            ? color
            : throw new ScriptException($"The color \"{text}\" is not valid. Use a hex color such as #ff8800.");

    public void Dispose()
    {
        _canvas.Dispose();
        _bitmap.Dispose();
    }
}
