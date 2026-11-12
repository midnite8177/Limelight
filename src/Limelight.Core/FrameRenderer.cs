using SkiaSharp;

namespace Limelight.Core;

/// <summary>Draws the frame of a timeline at a given time. The pixels are RGBA, 8 bits for each channel.</summary>
public sealed class FrameRenderer : IDisposable
{
    private readonly Timeline _timeline;
    private readonly SKBitmap _bitmap;
    private readonly SKCanvas _canvas;
    private readonly Dictionary<Node, SKImage> _images = [];
    private readonly Dictionary<Node, IFrameSource> _videos = [];
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    public FrameRenderer(Timeline timeline)
    {
        _timeline = timeline;
        _bitmap = new SKBitmap(new SKImageInfo(timeline.Width, timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        _canvas = new SKCanvas(_bitmap);
    }

    /// <summary>Draws the frame and returns its pixels. The next call to Render overwrites the returned memory.</summary>
    /// <param name="time">The time of the timeline.</param>
    /// <param name="drift">The time that the playback spent at marks. Ambient nodes add it to the time.</param>
    /// <summary>True to draw the caption of the frame time at the bottom of each frame.</summary>
    public bool ShowCaptions { get; set; }

    public ReadOnlySpan<byte> Render(double time, double drift = 0)
    {
        Draw(time, drift);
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

    private void Draw(double time, double drift = 0)
    {
        _canvas.Clear(Color(_timeline.Background));
        var scene = _timeline.SceneAt(time);
        if (scene is null) return;
        foreach (var node in scene.Nodes) DrawNode(node, time, drift);
        if (ShowCaptions && _timeline.CaptionAt(time) is { } caption) DrawCaption(caption);
        _canvas.Flush();
    }

    /// <summary>Draws a caption at the bottom center, as white text on a dark box.</summary>
    private void DrawCaption(Caption caption)
    {
        var size = _timeline.Height / 22f;
        using var font = new SKFont(Fonts.Default(), size);
        using var text = new SKPaint { IsAntialias = true, Color = SKColors.White };
        using var box = new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, 190) };

        var lines = caption.Text.Split('\n');
        var lineHeight = size * 1.3f;
        var width = lines.Max(line => font.MeasureText(line));
        float padding = size * 0.5f, bottom = _timeline.Height - size * 1.2f;
        var top = bottom - lines.Length * lineHeight - padding;
        var center = _timeline.Width / 2f;

        _canvas.DrawRoundRect(new SKRect(center - width / 2 - padding, top, center + width / 2 + padding, bottom), size * 0.3f, size * 0.3f, box);
        for (var i = 0; i < lines.Length; i++)
            _canvas.DrawText(lines[i], center, top + padding / 2 + (i + 0.78f) * lineHeight, SKTextAlign.Center, font, text);
    }

    private void DrawNode(Node node, double time, double drift)
    {
        var opacity = Math.Clamp(node.Value(Node.Opacity, time), 0, 1);
        if (opacity <= 0) return;

        using var paint = new SKPaint { IsAntialias = true, Color = Color(node.Kind is NodeKind.Image or NodeKind.Video ? "#ffffff" : node.Fill).WithAlpha((byte)Math.Round(opacity * 255)) };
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
            case NodeKind.Image:
                if (!_images.TryGetValue(node, out var image))
                {
                    image = SKImage.FromEncodedData(node.Source)
                        ?? throw new ScriptException($"Limelight cannot read the image \"{node.Source}\".");
                    _images[node] = image;
                }
                _canvas.DrawImage(image, new SKRect(-halfWidth, -halfHeight, halfWidth, halfHeight), Sampling, paint);
                break;
            case NodeKind.Video:
                var video = Video(node);
                using (var frame = SKImage.FromBitmap(video.Frame(node.SourceFrame(node.Ambient ? time + drift : time, _timeline.Fps))))
                    _canvas.DrawImage(frame, new SKRect(-halfWidth, -halfHeight, halfWidth, halfHeight), Sampling, paint);
                break;
            case NodeKind.Text:
                using (var font = Fonts.For(node))
                {
                    var metrics = font.Metrics;
                    var baseline = -(metrics.Ascent + metrics.Descent) / 2;
                    _canvas.DrawText(node.Text, 0, baseline, SKTextAlign.Center, font, paint);
                }
                break;
        }
        _canvas.Restore();
    }

    private IFrameSource Video(Node node)
    {
        if (_videos.TryGetValue(node, out var video)) return video;
        var (width, height) = VideoSource.FrameSize(node);
        var fps = _timeline.Fps;
        return _videos[node] = node.Source.EndsWith(H264Video.Extension, StringComparison.OrdinalIgnoreCase)
            ? new H264Video(node.Source)
            : new VideoSource(node.Source, node.SourceStart, width, height, fps);
    }

    /// <summary>
    /// Opens each video of a bundle before the first frame, thus the first frame of a video node has no delay. A
    /// live player calls this one time before the playback starts.
    /// </summary>
    public void Prepare()
    {
        foreach (var node in _timeline.Scenes.SelectMany(s => s.Nodes).Where(n => n.Kind == NodeKind.Video))
            if (node.Source.EndsWith(H264Video.Extension, StringComparison.OrdinalIgnoreCase)) Video(node);
    }

    private static SKColor Color(string text) =>
        SKColor.TryParse(text, out var color)
            ? color
            : throw new ScriptException($"The color \"{text}\" is not valid. Use a hex color such as #ff8800.");

    public void Dispose()
    {
        foreach (var image in _images.Values) image.Dispose();
        foreach (var video in _videos.Values) video.Dispose();
        _canvas.Dispose();
        _bitmap.Dispose();
    }
}
