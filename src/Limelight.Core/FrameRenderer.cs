using System.Numerics;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>Draws the frame of a timeline at a given time. The pixels are RGBA, 8 bits for each channel.</summary>
public sealed class FrameRenderer : IDisposable
{
    private readonly Timeline _timeline;
    private readonly SKBitmap _bitmap;
    private readonly SKCanvas _canvas;
    private readonly Dictionary<Node, SKImage> _images = [];
    private readonly Dictionary<Node, IReadOnlyList<Node>> _children = [];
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
    /// <summary>The longest source part, in seconds, that <see cref="FastVideo"/> keeps in the cache.</summary>
    private const double LongestCachedPart = 120;

    /// <summary>
    /// True to play the video of a script through a prepared copy in a cache folder, as a bundle does. A loop, a
    /// seek and a step back then have no delay, but the picture passes through one more encode. The preview uses
    /// this. The render does not, because it must keep the full quality of the source.
    /// </summary>
    public bool FastVideo { get; init; }

    /// <summary>
    /// True to draw the frames as the live player shows them. If false, the frames are as in the linear MP4. A node
    /// can show in only one of the two.
    /// </summary>
    public bool Live { get; init; }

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
        var roots = scene.Nodes.Where(n => n.Parent is null);
        var fade = scene.Opacity(time);
        if (fade >= 1)
        {
            DrawNodes(roots, time, drift, Matrix4x4.Identity, 1, sort: false);
        }
        else if (fade > 0)
        {
            // The scene draws into one layer, and the layer gets the opacity of the fade.
            using var layer = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(fade * 255)) };
            _canvas.SaveLayer(layer);
            DrawNodes(roots, time, drift, Matrix4x4.Identity, 1, sort: false);
            _canvas.Restore();
        }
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

        // A caption that is wider than 90 % of the frame goes on to a new line.
        var lineHeight = size * 1.3f;
        var block = TextLayout.Balanced(caption.Text, font, _timeline.Width * 0.9f, lineHeight);
        var lines = block.Lines;
        var width = block.Width;
        float padding = size * 0.5f, bottom = _timeline.Height - size * 1.2f;
        var top = bottom - lines.Count * lineHeight - padding;
        var center = _timeline.Width / 2f;

        _canvas.DrawRoundRect(new SKRect(center - width / 2 - padding, top, center + width / 2 + padding, bottom), size * 0.3f, size * 0.3f, box);
        for (var i = 0; i < lines.Count; i++)
            _canvas.DrawText(lines[i], center, top + padding / 2 + (i + 0.78f) * lineHeight, SKTextAlign.Center, font, text);
    }

    /// <summary>
    /// Draws nodes that have the same parent. The nodes of a group go from the farthest to the nearest, thus a near
    /// node covers a far node. The nodes of the scene keep the sequence of the script.
    /// </summary>
    private void DrawNodes(IEnumerable<Node> nodes, double time, double drift, Matrix4x4 parent, double parentOpacity, bool sort)
    {
        var placed = nodes.Select(node => (Node: node, World: Local(node, time) * parent));
        if (sort)
        {
            // The sequence is by the distance from the viewer to the center of each node. For the faces of a box, this
            // puts each face that looks away from the viewer before each face that looks at the viewer.
            var viewer = new Vector3(_timeline.Width / 2f, _timeline.Height / 2f, Distance);
            placed = placed.OrderByDescending(p => Vector3.DistanceSquared(viewer, p.World.Translation)).ToArray();
        }

        foreach (var (node, world) in placed)
        {
            var opacity = parentOpacity * Math.Clamp(node.Value(Node.Opacity, time), 0, 1);
            if (opacity <= 0) continue;
            if (node.Only == (Live ? NodeOnly.Video : NodeOnly.Live)) continue;
            if (node.Kind == NodeKind.Group)
            {
                // Nodes that are all flat in the plane of their group have no depth sequence, thus they keep the
                // sequence of the script. A sort is necessary only if a node has a depth or a turn out of that plane.
                var children = Children(node);
                var deep = children.Any(c => c.Value(Node.Z, time) != 0 || c.Value(Node.RotationX, time) != 0 || c.Value(Node.RotationY, time) != 0);
                var own = Math.Clamp(node.Value(Node.Opacity, time), 0, 1);
                if (own >= 1)
                {
                    DrawNodes(children, time, drift, world, parentOpacity, sort: deep);
                }
                else
                {
                    // A group that is not opaque draws its nodes into one layer, then the layer gets the opacity.
                    // If each node got the opacity, a node of the group showed through the node above it.
                    using var layer = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(own * 255)) };
                    _canvas.SaveLayer(layer);
                    DrawNodes(children, time, drift, world, parentOpacity, sort: deep);
                    _canvas.Restore();
                }
            }
            else
                DrawNode(node, time, drift, world, opacity);
        }
    }

    /// <summary>The distance from the viewer to the plane of the frame.</summary>
    private float Distance => (float)(_timeline.Perspective > 0 ? _timeline.Perspective : 2.0 * _timeline.Height);

    private IReadOnlyList<Node> Children(Node group)
    {
        if (_children.TryGetValue(group, out var children)) return children;
        return _children[group] = [.. _timeline.Scenes.SelectMany(s => s.Nodes).Where(n => n.Parent == group)];
    }

    /// <summary>
    /// The transform of a node relative to its parent: the scale, then the rotation in the plane, then the rotation
    /// around the Y axis, then the rotation around the X axis, then the position.
    /// </summary>
    private static Matrix4x4 Local(Node node, double time)
    {
        static float Radians(double degrees) => (float)(degrees * Math.PI / 180);
        var scale = (float)node.Value(Node.Scale, time);
        return Matrix4x4.CreateScale(scale)
            * Matrix4x4.CreateRotationZ(Radians(node.Value(Node.Rotation, time)))
            * Matrix4x4.CreateRotationY(Radians(node.Value(Node.RotationY, time)))
            * Matrix4x4.CreateRotationX(Radians(node.Value(Node.RotationX, time)))
            * Matrix4x4.CreateTranslation((float)node.Value(Node.X, time), (float)node.Value(Node.Y, time), (float)node.Value(Node.Z, time));
    }

    /// <summary>
    /// Makes the matrix that draws the flat picture of a node at its place in space. The viewer is in front of the
    /// center of the frame at the perspective distance, thus a near point is large and a far point is small.
    /// Returns null if the node is behind the viewer.
    /// </summary>
    private SKMatrix? Projection(Matrix4x4 world)
    {
        var distance = Distance;
        float centerX = _timeline.Width / 2f, centerY = _timeline.Height / 2f;
        if (1 - world.M43 / distance <= 0.01f) return null;

        // A point of the picture (u, v) is at u * row 1 + v * row 2 + row 4 of the world matrix.
        return new SKMatrix
        {
            ScaleX = world.M11 - centerX * world.M13 / distance,
            SkewX = world.M21 - centerX * world.M23 / distance,
            TransX = world.M41 - centerX * world.M43 / distance,
            SkewY = world.M12 - centerY * world.M13 / distance,
            ScaleY = world.M22 - centerY * world.M23 / distance,
            TransY = world.M42 - centerY * world.M43 / distance,
            Persp0 = -world.M13 / distance,
            Persp1 = -world.M23 / distance,
            Persp2 = 1 - world.M43 / distance,
        };
    }

    private void DrawNode(Node node, double time, double drift, Matrix4x4 world, double opacity)
    {
        var alpha = (byte)Math.Round(opacity * 255);
        static byte Part(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
        var fill = node.Kind is NodeKind.Image or NodeKind.Video
            ? SKColors.White
            : new SKColor(Part(node.Value(Node.FillRed, time)), Part(node.Value(Node.FillGreen, time)), Part(node.Value(Node.FillBlue, time)));
        using var paint = new SKPaint { IsAntialias = true, Color = fill.WithAlpha(alpha) };
        using var outline = node.Stroke.Length > 0 && node.StrokeWidth > 0
            ? new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(Part(node.Value(Node.StrokeRed, time)), Part(node.Value(Node.StrokeGreen, time)), Part(node.Value(Node.StrokeBlue, time))).WithAlpha(alpha),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = (float)node.StrokeWidth,
            }
            : null;
        var filled = node.Fill != Node.NoFill;

        _canvas.Save();
        var flat = node.Parent is null && node.Value(Node.Z, time) == 0 && node.Value(Node.RotationX, time) == 0 && node.Value(Node.RotationY, time) == 0;
        if (flat)
        {
            var scale = (float)node.Value(Node.Scale, time);
            _canvas.Translate((float)node.Value(Node.X, time), (float)node.Value(Node.Y, time));
            _canvas.RotateDegrees((float)node.Value(Node.Rotation, time));
            _canvas.Scale(scale);
        }
        else if (Projection(world) is { } projection)
        {
            _canvas.SetMatrix(projection);
        }
        else
        {
            _canvas.Restore();
            return;
        }

        float width = (float)node.Value(Node.WidthTrack, time), height = (float)node.Value(Node.HeightTrack, time);
        float halfWidth = width / 2, halfHeight = height / 2;
        // The anchor is the point of the node that is at its position. The default is the center.
        if (node.Kind is NodeKind.Rect or NodeKind.Ellipse or NodeKind.Image or NodeKind.Video)
            _canvas.Translate(-node.AnchorX * halfWidth, -node.AnchorY * halfHeight);
        var box = new SKRect(-halfWidth, -halfHeight, halfWidth, halfHeight);
        var radius = (float)node.Radius;
        switch (node.Kind)
        {
            case NodeKind.Rect:
                if (filled) _canvas.DrawRoundRect(box, radius, radius, paint);
                if (outline is not null) _canvas.DrawRoundRect(box, radius, radius, outline);
                break;
            case NodeKind.Ellipse:
                if (filled) _canvas.DrawOval(0, 0, halfWidth, halfHeight, paint);
                if (outline is not null) _canvas.DrawOval(0, 0, halfWidth, halfHeight, outline);
                break;
            case NodeKind.Line:
                DrawLine(node, time, paint);
                break;
            case NodeKind.Image:
                if (!_images.TryGetValue(node, out var image))
                {
                    image = SKImage.FromEncodedData(node.Source)
                        ?? throw new ScriptException($"Limelight cannot read the image \"{node.Source}\".");
                    _images[node] = image;
                }
                DrawPicture(image, box, radius, paint, outline, flat);
                break;
            case NodeKind.Video:
                var video = Video(node);
                using (var frame = SKImage.FromBitmap(video.Frame(node.SourceFrame(node.Ambient ? time + drift : time, _timeline.Fps))))
                    DrawPicture(frame, box, radius, paint, outline, flat);
                break;
            case NodeKind.Text:
                using (var font = Fonts.For(node))
                {
                    var block = TextLayout.Of(node, font);
                    var metrics = font.Metrics;
                    var align = node.Align switch
                    {
                        TextAlign.Left => SKTextAlign.Left,
                        TextAlign.Right => SKTextAlign.Right,
                        _ => SKTextAlign.Center,
                    };
                    // The block of lines is centered on the position. Each line is centered in its own row.
                    // The reveal shows the characters of the text from the first one. A line that shows in part keeps
                    // the position of the full line, thus its characters do not move while more of them show.
                    var reveal = Math.Clamp(node.Value(Node.Reveal, time), 0, 1);
                    var hidden = reveal >= 1 ? 0 : block.Lines.Sum(line => line.Length) - (int)Math.Round(reveal * block.Lines.Sum(line => line.Length));
                    var shown = block.Lines.Sum(line => line.Length) - hidden;
                    for (var i = 0; i < block.Lines.Count && (reveal >= 1 || shown > 0); i++)
                    {
                        var line = block.Lines[i];
                        var baseline = -block.Height / 2 + (i + 0.5f) * block.LineHeight - (metrics.Ascent + metrics.Descent) / 2;
                        if (reveal >= 1)
                        {
                            _canvas.DrawText(line, 0, baseline, align, font, paint);
                            continue;
                        }
                        var lineWidth = font.MeasureText(line);
                        var start = node.Align switch { TextAlign.Left => 0, TextAlign.Right => -lineWidth, _ => -lineWidth / 2 };
                        _canvas.DrawText(line[..Math.Min(line.Length, shown)], start, baseline, SKTextAlign.Left, font, paint);
                        shown -= line.Length;
                    }
                }
                break;
        }
        _canvas.Restore();
    }

    /// <summary>
    /// Draws a line node from its start to the part of its length that the progress gives. An arrow head is a
    /// triangle at the end of that part, thus the head moves with the line while the line grows.
    /// </summary>
    private void DrawLine(Node node, double time, SKPaint paint)
    {
        var progress = (float)Math.Clamp(node.Value(Node.Progress, time), 0, 1);
        var corners = new List<SKPoint> { SKPoint.Empty };
        corners.AddRange(node.Points.Select(point => new SKPoint((float)point.X, (float)point.Y)));
        var length = 0f;
        for (var i = 1; i < corners.Count; i++) length += SKPoint.Distance(corners[i - 1], corners[i]);
        if (progress <= 0 || length <= 0) return;

        var thickness = (float)node.StrokeWidth;
        var drawn = length * progress;
        var head = node.Arrow ? Math.Min(thickness * 4, drawn) : 0;

        // The path goes through the points and stops where the arrow head starts. The tip is where the drawn part ends.
        using var builder = new SKPathBuilder();
        builder.MoveTo(corners[0]);
        float left = drawn - head, tipLeft = drawn;
        SKPoint end = corners[0], tip = corners[0], direction = new(1, 0);
        for (var i = 1; i < corners.Count; i++)
        {
            var part = SKPoint.Distance(corners[i - 1], corners[i]);
            if (part <= 0) continue;
            var unit = new SKPoint((corners[i].X - corners[i - 1].X) / part, (corners[i].Y - corners[i - 1].Y) / part);
            if (left > 0)
            {
                var step = Math.Min(left, part);
                end = new SKPoint(corners[i - 1].X + unit.X * step, corners[i - 1].Y + unit.Y * step);
                builder.LineTo(end);
                left -= step;
            }
            if (tipLeft > 0)
            {
                var step = Math.Min(tipLeft, part);
                tip = new SKPoint(corners[i - 1].X + unit.X * step, corners[i - 1].Y + unit.Y * step);
                direction = unit;
                tipLeft -= step;
            }
        }

        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = thickness;
        paint.StrokeCap = node.Arrow ? SKStrokeCap.Butt : SKStrokeCap.Round;
        paint.StrokeJoin = SKStrokeJoin.Round;
        using (var path = builder.Detach()) _canvas.DrawPath(path, paint);
        paint.Style = SKPaintStyle.Fill;

        if (head <= 0) return;
        var half = thickness * 2;
        var back = new SKPoint(tip.X - direction.X * head, tip.Y - direction.Y * head);
        using var triangle = new SKPathBuilder();
        triangle.MoveTo(tip);
        triangle.LineTo(back.X - direction.Y * half, back.Y + direction.X * half);
        triangle.LineTo(back.X + direction.Y * half, back.Y - direction.X * half);
        triangle.Close();
        using var headPath = triangle.Detach();
        _canvas.DrawPath(headPath, paint);
    }

    /// <summary>
    /// Draws an image into a rectangle. A node that is not flat gets the image as the fill of a rectangle, because
    /// Skia then makes the edges of the rectangle smooth.
    /// </summary>
    private void DrawPicture(SKImage image, SKRect rect, float radius, SKPaint paint, SKPaint? outline, bool flat)
    {
        if (radius > 0)
        {
            _canvas.Save();
            using var corners = new SKRoundRect(rect, radius);
            _canvas.ClipRoundRect(corners, SKClipOperation.Intersect, antialias: true);
        }

        if (flat)
        {
            _canvas.DrawImage(image, rect, Sampling, paint);
        }
        else
        {
            var fit = SKMatrix.CreateScaleTranslation(rect.Width / image.Width, rect.Height / image.Height, rect.Left, rect.Top);
            using var shader = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, Sampling, fit);
            paint.Shader = shader;
            _canvas.DrawRect(rect, paint);
            paint.Shader = null;
        }

        if (radius > 0) _canvas.Restore();
        if (outline is not null) _canvas.DrawRoundRect(rect, radius, radius, outline);
    }

    private IFrameSource Video(Node node)
    {
        if (_videos.TryGetValue(node, out var video)) return video;
        var (width, height) = VideoSource.FrameSize(node);
        var fps = _timeline.Fps;
        if (node.Source.EndsWith(H264Video.Extension, StringComparison.OrdinalIgnoreCase))
            return _videos[node] = new H264Video(node.Source);
        if (FastVideo && node.SourceEnd - node.SourceStart <= LongestCachedPart)
            return _videos[node] = new H264Video(H264Video.Cached(node, fps));
        return _videos[node] = new VideoSource(node.Source, node.SourceStart, width, height, fps);
    }

    /// <summary>
    /// Opens each video before the first frame, thus the first frame of a video node has no delay. A window calls
    /// this one time before the playback starts.
    /// </summary>
    public void Prepare()
    {
        foreach (var node in _timeline.Scenes.SelectMany(s => s.Nodes).Where(n => n.Kind == NodeKind.Video)) Video(node);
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
