using SkiaSharp;

namespace Limelight.Core;

/// <summary>The services of the renderer that a node kind uses to draw a node.</summary>
public interface IDrawHost
{
    SKCanvas Canvas { get; }

    Timeline Timeline { get; }

    /// <summary>The picture of an image node. The renderer reads each file one time.</summary>
    SKImage Image(Node node);

    /// <summary>The text of a text node, with the value of each state variable at the place of its name in braces.</summary>
    string Text(Node node);

    /// <summary>The text of a text node with the values of the state, and its spans at their places in that text.</summary>
    (string Text, IReadOnlyList<TextSpan> Spans) Spans(Node node);

    /// <summary>The frames of a video node.</summary>
    IFrameSource Video(Node node);

    /// <summary>The picture of the scene of an embed node at a time of that scene. The next call overwrites the picture.</summary>
    SKImage Embed(Node node, double time);

    /// <summary>The animation of a Lottie node. Each renderer has its own, because a seek changes its state.</summary>
    SkiaSharp.Skottie.Animation Lottie(Node node);

    /// <summary>Draws a picture into a rectangle, with round corners and an outline if the node has them.</summary>
    void Picture(SKImage image, SKRect rect, float radius, SKPaint paint, SKPaint? outline, bool flat);
}

/// <summary>
/// What the renderer gives to a node kind for one draw of a node. The canvas already has the transform of the node,
/// and the paint already has its color, its gradient, its shadow and its blur.
/// </summary>
/// <param name="Time">The time for the values of the tracks. In a wait loop, this is a time of the loop.</param>
/// <param name="MediaTime">The time of the presentation, for a video, an animation, particles and a shader.</param>
public readonly record struct Shape(
    Node Node, double Time, double Drift, SKPaint Paint, SKPaint? Outline, bool Filled, SKRect Box, float Radius, bool Flat, double MediaTime);

/// <summary>
/// One kind of node: the properties that an animation can change, the box of its content, and its draw code. Each
/// kind is one class, thus a new kind does not add a case to the renderer and to the geometry.
/// </summary>
public abstract class NodeType
{
    private static readonly Dictionary<NodeKind, NodeType> Types = new NodeType[]
    {
        new TextType(), new RectType(), new EllipseType(), new LineType(), new ImageType(), new VideoType(), new GroupType(), new ShaderType(), new LottieType(), new ParticlesType(), new EmbedType(),
    }.ToDictionary(type => type.Kind);

    /// <summary>The properties that each node has.</summary>
    private static readonly (string Name, double Initial)[] Common =
    [
        (Node.X, 0), (Node.Y, 0), (Node.Opacity, 1), (Node.Scale, 1), (Node.Rotation, 0),
        (Node.Z, 0), (Node.RotationX, 0), (Node.RotationY, 0), (Node.Blur, 0), (Node.Layer, 0),
    ];

    private static readonly (string Name, double Initial)[] Size =
        [(Node.WidthTrack, 0), (Node.HeightTrack, 0), (Node.StrokeRed, 255), (Node.StrokeGreen, 255), (Node.StrokeBlue, 255)];

    private static readonly (string Name, double Initial)[] Fill = [(Node.FillRed, 255), (Node.FillGreen, 255), (Node.FillBlue, 255)];

    public static NodeType For(NodeKind kind) => Types[kind];

    public abstract NodeKind Kind { get; }

    /// <summary>True for a kind that has a width, a height, an anchor and an outline.</summary>
    public virtual bool HasSize => false;

    /// <summary>True for a kind that has a fill color.</summary>
    public virtual bool HasFill => false;

    /// <summary>The properties of this kind that only this kind has, with their start values.</summary>
    protected virtual IEnumerable<(string Name, double Initial)> Own => [];

    /// <summary>Makes the tracks of a new node of this kind: the common properties and those of the kind.</summary>
    public Dictionary<string, Track> NewTracks() => Common
        .Concat(HasSize ? Size : [])
        .Concat(HasFill ? Fill : [])
        .Concat(Own)
        .ToDictionary(track => track.Name, track => new Track(track.Initial));

    /// <summary>The box of the content of a node in its own space, before its transform, or null for a kind with no content.</summary>
    public abstract SKRect? LocalBox(Node node, double time);

    /// <summary>Draws the content of a node.</summary>
    public abstract void Draw(IDrawHost host, in Shape shape);

    /// <summary>The box of a kind that has a size: its width and its height around its anchor.</summary>
    protected static SKRect SizedBox(Node node, double time)
    {
        float halfWidth = (float)node.Value(Node.WidthTrack, time) / 2, halfHeight = (float)node.Value(Node.HeightTrack, time) / 2;
        float centerX = -node.AnchorX * halfWidth, centerY = -node.AnchorY * halfHeight;
        return new SKRect(centerX - halfWidth, centerY - halfHeight, centerX + halfWidth, centerY + halfHeight);
    }
}

public sealed class GroupType : NodeType
{
    public override NodeKind Kind => NodeKind.Group;

    public override SKRect? LocalBox(Node node, double time) => null;

    /// <summary>A group draws nothing. The renderer draws its nodes.</summary>
    public override void Draw(IDrawHost host, in Shape shape)
    {
    }
}

public sealed class RectType : NodeType
{
    public override NodeKind Kind => NodeKind.Rect;

    public override bool HasSize => true;

    public override bool HasFill => true;

    public override SKRect? LocalBox(Node node, double time) => SizedBox(node, time);

    public override void Draw(IDrawHost host, in Shape shape)
    {
        if (shape.Filled) host.Canvas.DrawRoundRect(shape.Box, shape.Radius, shape.Radius, shape.Paint);
        if (shape.Outline is not null) host.Canvas.DrawRoundRect(shape.Box, shape.Radius, shape.Radius, shape.Outline);
    }
}

/// <summary>
/// A rectangle that a shader draws. A shader is a small program in the shader language of Skia that gives the color
/// of each pixel. It gets the size of the rectangle, a time and one value that an animation can change.
/// </summary>
public sealed class ShaderType : NodeType
{
    /// <summary>The names of the values that a shader can read.</summary>
    public const string Resolution = "iResolution", Time = "iTime", Value = "iValue";

    /// <summary>The size of the picture that the shader draws, as a part of the size of the rectangle.</summary>
    private const float Detail = 0.5f;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SKRuntimeEffect> Effects = new();
    /// <summary>The pictures that the shaders of one thread draw into. Each renderer of a render has its own thread.</summary>
    [ThreadStatic] private static Dictionary<(int Width, int Height), SKSurface>? _surfaces;

    private static Dictionary<(int Width, int Height), SKSurface> Surfaces => _surfaces ??= [];

    public override NodeKind Kind => NodeKind.Shader;

    public override bool HasSize => true;

    protected override IEnumerable<(string Name, double Initial)> Own => [(Node.ShaderValue, 0)];

    public override SKRect? LocalBox(Node node, double time) => SizedBox(node, time);

    /// <summary>Compiles shader code. Code that is not correct is an error with the message of the compiler.</summary>
    public static SKRuntimeEffect Compile(string code) => Effects.GetOrAdd(code, text =>
        SKRuntimeEffect.CreateShader(text, out var errors)
            ?? throw new ScriptException($"The shader code is not correct: {errors.Trim()} A shader has the function half4 main(float2 position), and it can read uniform float2 {Resolution}, uniform float {Time} and uniform float {Value}."));

    public override void Draw(IDrawHost host, in Shape shape)
    {
        var effect = Compile(shape.Node.Text);
        using var uniforms = new SKRuntimeEffectUniforms(effect);
        // A shader gets only the values that it names.
        if (effect.Uniforms.Contains(Resolution)) uniforms[Resolution] = new[] { shape.Box.Width, shape.Box.Height };
        // The time follows the elapsed clock, thus a shader continues to move while the playback waits at a mark.
        if (effect.Uniforms.Contains(Time)) uniforms[Time] = (float)(shape.MediaTime - shape.Node.Start + shape.Drift);
        if (effect.Uniforms.Contains(Value)) uniforms[Value] = (float)shape.Node.Value(Node.ShaderValue, shape.Time);
        // The shader draws a picture with less pixels than the rectangle, and the picture then fills the rectangle.
        // A shader runs on the processor for each pixel, and a full frame at the full size needs more than the time of a frame.
        int width = Math.Max(1, (int)Math.Ceiling(shape.Box.Width * Detail)), height = Math.Max(1, (int)Math.Ceiling(shape.Box.Height * Detail));
        {
            if (!Surfaces.TryGetValue((width, height), out var surface))
            {
                // Only some sizes stay, because an animation of the size makes a new size in each frame.
                if (Surfaces.Count >= 8)
                {
                    foreach (var old in Surfaces.Values) old.Dispose();
                    Surfaces.Clear();
                }
                Surfaces[(width, height)] = surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
            }
            using (var shader = effect.ToShader(uniforms))
            using (var fill = new SKPaint { Shader = shader })
            {
                surface.Canvas.Clear(SKColors.Transparent);
                surface.Canvas.Save();
                // The position that the shader gets is from the top left of the rectangle, in pixels of the rectangle.
                surface.Canvas.Scale(width / shape.Box.Width, height / shape.Box.Height);
                surface.Canvas.DrawRect(0, 0, shape.Box.Width, shape.Box.Height, fill);
                surface.Canvas.Restore();
            }

            using var picture = surface.Snapshot();
            using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha(shape.Paint.Color.Alpha), ImageFilter = shape.Paint.ImageFilter };
            using var corners = new SKRoundRect(shape.Box, shape.Radius);
            host.Canvas.Save();
            host.Canvas.ClipRoundRect(corners, antialias: true);
            host.Canvas.DrawImage(picture, shape.Box, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), paint);
            host.Canvas.Restore();
        }
        if (shape.Outline is not null) host.Canvas.DrawRoundRect(shape.Box, shape.Radius, shape.Radius, shape.Outline);
    }
}

public sealed class EllipseType : NodeType
{
    public override NodeKind Kind => NodeKind.Ellipse;

    public override bool HasSize => true;

    public override bool HasFill => true;

    public override SKRect? LocalBox(Node node, double time) => SizedBox(node, time);

    public override void Draw(IDrawHost host, in Shape shape)
    {
        if (shape.Filled) host.Canvas.DrawOval(0, 0, shape.Box.Width / 2, shape.Box.Height / 2, shape.Paint);
        if (shape.Outline is not null) host.Canvas.DrawOval(0, 0, shape.Box.Width / 2, shape.Box.Height / 2, shape.Outline);
    }
}

public sealed class ImageType : NodeType
{
    public override NodeKind Kind => NodeKind.Image;

    public override bool HasSize => true;

    public override SKRect? LocalBox(Node node, double time) => SizedBox(node, time);

    public override void Draw(IDrawHost host, in Shape shape) =>
        host.Picture(host.Image(shape.Node), shape.Box, shape.Radius, shape.Paint, shape.Outline, shape.Flat);
}

public sealed class VideoType : NodeType
{
    public override NodeKind Kind => NodeKind.Video;

    public override bool HasSize => true;

    public override SKRect? LocalBox(Node node, double time) => SizedBox(node, time);

    public override void Draw(IDrawHost host, in Shape shape)
    {
        // An ambient video follows the elapsed clock, which is the time of the timeline plus the drift.
        var node = shape.Node;
        var time = node.Ambient ? shape.MediaTime + shape.Drift : shape.MediaTime;
        using var frame = SKImage.FromBitmap(host.Video(node).Frame(node.SourceFrame(time, host.Timeline.Fps)));
        host.Picture(frame, shape.Box, shape.Radius, shape.Paint, shape.Outline, shape.Flat);
    }
}

/// <summary>An animation from a Lottie file, which After Effects and other programs export. Skia draws it as shapes.</summary>
public sealed class LottieType : NodeType
{
    public override NodeKind Kind => NodeKind.Lottie;

    public override bool HasSize => true;

    public override SKRect? LocalBox(Node node, double time) => SizedBox(node, time);

    /// <summary>The largest side of the picture that the animation draws into, in pixels.</summary>
    private const int LargestSide = 2048;

    public override void Draw(IDrawHost host, in Shape shape)
    {
        var node = shape.Node;
        if (shape.Box.Width < 1 || shape.Box.Height < 1) return;
        // An ambient animation follows the elapsed clock, as an ambient video does.
        var time = node.Ambient ? shape.MediaTime + shape.Drift : shape.MediaTime;
        var animation = host.Lottie(node);
        animation.SeekFrameTime(node.SourceStart + (double)node.SourceFrame(time, host.Timeline.Fps) / host.Timeline.Fps);
        // The picture has two pixels for each pixel of the node, thus it stays sharp when the node becomes larger.
        var scale = Math.Min(2, LargestSide / Math.Max(shape.Box.Width, shape.Box.Height));
        var info = new SKImageInfo((int)Math.Ceiling(shape.Box.Width * scale), (int)Math.Ceiling(shape.Box.Height * scale), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.Transparent);
        animation.Render(surface.Canvas, new SKRect(0, 0, info.Width, info.Height));
        using var picture = surface.Snapshot();
        host.Picture(picture, shape.Box, shape.Radius, shape.Paint, shape.Outline, shape.Flat);
    }
}

/// <summary>A scene that plays in a rectangle of a different scene, with its own time. The node holds the timeline of that scene.</summary>
public sealed class EmbedType : NodeType
{
    public override NodeKind Kind => NodeKind.Embed;

    public override bool HasSize => true;

    public override SKRect? LocalBox(Node node, double time) => SizedBox(node, time);

    public override void Draw(IDrawHost host, in Shape shape)
    {
        var node = shape.Node;
        // An ambient scene follows the elapsed clock, as an ambient video does.
        var time = node.Ambient ? shape.MediaTime + shape.Drift : shape.MediaTime;
        using var picture = host.Embed(node, node.SourceStart + (double)node.SourceFrame(time, host.Timeline.Fps) / host.Timeline.Fps);
        host.Picture(picture, shape.Box, shape.Radius, shape.Paint, shape.Outline, shape.Flat);
    }
}

/// <summary>Many small parts that leave a place or an area: confetti, sparks, snow. The text of the node holds the settings.</summary>
public sealed class ParticlesType : NodeType
{
    public override NodeKind Kind => NodeKind.Particles;

    public override bool HasSize => true;

    public override SKRect? LocalBox(Node node, double time) => SizedBox(node, time);

    public override void Draw(IDrawHost host, in Shape shape)
    {
        var node = shape.Node;
        // The parts follow the elapsed clock, thus they continue to move while the playback waits at a mark.
        ParticleSettings.FromText(node.Text).Draw(host.Canvas, shape.MediaTime - node.Start + shape.Drift, shape.Box, node.Loop, shape.Paint.Color.Alpha);
    }
}

public sealed class LineType : NodeType
{
    public override NodeKind Kind => NodeKind.Line;

    public override bool HasFill => true;

    protected override IEnumerable<(string Name, double Initial)> Own => [(Node.Progress, 1)];

    public override SKRect? LocalBox(Node node, double time)
    {
        float minX = 0, minY = 0, maxX = 0, maxY = 0;
        foreach (var (x, y) in node.Points)
        {
            minX = Math.Min(minX, (float)x);
            maxX = Math.Max(maxX, (float)x);
            minY = Math.Min(minY, (float)y);
            maxY = Math.Max(maxY, (float)y);
        }
        var half = (float)node.StrokeWidth / 2;
        return new SKRect(minX - half, minY - half, maxX + half, maxY + half);
    }

    /// <summary>
    /// Draws a line node from its start to the part of its length that the progress gives. An arrow head is a
    /// triangle at the end of that part, thus the head moves with the line while the line grows.
    /// </summary>
    public override void Draw(IDrawHost host, in Shape shape)
    {
        var (canvas, node, time, paint) = (host.Canvas, shape.Node, shape.Time, shape.Paint);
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
        using (var path = builder.Detach()) canvas.DrawPath(path, paint);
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
        canvas.DrawPath(headPath, paint);
    }
}

public sealed class TextType : NodeType
{
    public override NodeKind Kind => NodeKind.Text;

    public override bool HasFill => true;

    protected override IEnumerable<(string Name, double Initial)> Own => [(Node.Reveal, 1)];

    public override SKRect? LocalBox(Node node, double time)
    {
        using var font = Fonts.For(node);
        var block = TextLayout.Of(node, font);
        var left = node.Align switch { TextAlign.Left => 0, TextAlign.Right => -block.Width, _ => -block.Width / 2 };
        return new SKRect(left, -block.Height / 2, left + block.Width, block.Height / 2);
    }

    public override void Draw(IDrawHost host, in Shape shape)
    {
        var (canvas, node, time, paint) = (host.Canvas, shape.Node, shape.Time, shape.Paint);
        if (node.Spans.Count > 0)
        {
            DrawSpans(host, canvas, node, time, paint);
            return;
        }
        using (var font = Fonts.For(node))
        {
            var block = TextLayout.Of(host.Text(node), font, (float)node.Width, (float)(node.Size * node.LineHeight));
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
                    canvas.DrawText(line, 0, baseline, align, font, paint);
                    continue;
                }
                var lineWidth = font.MeasureText(line);
                var start = node.Align switch { TextAlign.Left => 0, TextAlign.Right => -lineWidth, _ => -lineWidth / 2 };
                canvas.DrawText(line[..Math.Min(line.Length, shown)], start, baseline, SKTextAlign.Left, font, paint);
                shown -= line.Length;
            }
        }
    }

    /// <summary>
    /// Draws a text that has spans. Each line is a sequence of runs, and a run is a part of the line with one color
    /// and one weight. The runs of a line go from its left edge, one after the other.
    /// </summary>
    private static void DrawSpans(IDrawHost host, SKCanvas canvas, Node node, double time, SKPaint paint)
    {
        var (text, spans) = host.Spans(node);
        using var regular = Fonts.For(node, bold: false);
        using var bold = Fonts.For(node, bold: true);
        using var code = Fonts.For(node, bold: false, mono: true);
        using var boldCode = Fonts.For(node, bold: true, mono: true);
        using var own = Fonts.For(node);
        SKFont FontOf(TextSpan? style) => ((style?.Bold ?? false) || node.Bold, style?.Mono ?? false) switch
        {
            (true, true) => boldCode,
            (false, true) => code,
            (true, false) => bold,
            _ => regular,
        };
        var block = TextLayout.Of(text, own, (float)node.Width, (float)(node.Size * node.LineHeight));
        var metrics = own.Metrics;
        var total = block.Lines.Sum(line => line.Length);
        var reveal = Math.Clamp(node.Value(Node.Reveal, time), 0, 1);
        var shown = reveal >= 1 ? total : (int)Math.Round(reveal * total);

        // The style of each character of the text: the span that holds it, or null.
        var styles = new TextSpan?[text.Length];
        foreach (var span in spans)
            for (var i = Math.Max(0, span.Start); i < Math.Min(text.Length, span.End); i++) styles[i] = span;

        // A place after the end of the text has no style.
        TextSpan? StyleAt(int index) => index < styles.Length ? styles[index] : null;

        var position = 0;
        for (var i = 0; i < block.Lines.Count && shown > 0; i++)
        {
            var line = block.Lines[i];
            var baseline = -block.Height / 2 + (i + 0.5f) * block.LineHeight - (metrics.Ascent + metrics.Descent) / 2;
            // The width of the line is the sum of its runs, because a bold run is wider than the same text in the regular weight.
            var lineWidth = 0f;
            if (node.Align != TextAlign.Left)
                for (var from = 0; from < line.Length;)
                {
                    var to = from + 1;
                    while (to < line.Length && StyleAt(position + to) == StyleAt(position + from)) to++;
                    lineWidth += FontOf(StyleAt(position + from)).MeasureText(line[from..to]);
                    from = to;
                }
            var x = node.Align switch { TextAlign.Left => 0f, TextAlign.Right => -lineWidth, _ => -lineWidth / 2 };
            var visible = Math.Min(line.Length, shown);
            for (var from = 0; from < visible;)
            {
                var style = StyleAt(position + from);
                var to = from + 1;
                while (to < line.Length && StyleAt(position + to) == style) to++;
                var font = FontOf(style);
                var run = line[from..to];
                using var color = paint.Clone();
                if (style?.Fill is { } fill)
                {
                    color.Shader = null;
                    color.Color = ScriptHost.Color(fill).WithAlpha(paint.Color.Alpha);
                }
                canvas.DrawText(run[..Math.Min(run.Length, visible - from)], x, baseline, SKTextAlign.Left, font, color);
                x += font.MeasureText(run);
                from = to;
            }
            shown -= line.Length;
            // The line break after the line is one character of the text.
            position += line.Length + 1;
        }
    }
}
