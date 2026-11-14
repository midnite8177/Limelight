using System.Globalization;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>The limits of the check command.</summary>
public sealed record CheckOptions
{
    /// <summary>The smallest text height, as a part of the frame height. The default is 24 pixels in a frame of 1080.</summary>
    public double MinTextSize { get; init; } = 24.0 / 1080;

    /// <summary>The smallest contrast ratio between a text and what is below it.</summary>
    public double MinContrast { get; init; } = 3;

    /// <summary>The largest number of characters of a caption for each second that it shows.</summary>
    public double MaxCaptionSpeed { get; init; } = 20;

    /// <summary>A fault that shows for less than this time is not a fault. It is a node on its way in or out.</summary>
    public double MinSeconds { get; init; } = 0.5;
}

/// <summary>One layout fault, with the scene and the time span where it shows.</summary>
/// <param name="Line">The line of the script whose code made the node of the fault, or zero.</param>
/// <param name="Origin">The file and the line that made the node, if that code is in a file that the script imports.</param>
public sealed record Finding(string Kind, string Scene, double Start, double End, string Message, int Node = -1, int Line = 0, string Origin = "");

/// <summary>
/// Finds layout faults in a timeline with no picture: text that leaves the frame, text that covers other text, text
/// that is wider than the box below it, small text, text with low contrast, and a caption that an audience cannot
/// read in its time.
/// </summary>
public static class Checker
{
    private const double Step = 0.1;

    /// <summary>The opacity below which a node does not count as visible.</summary>
    private const double Visible = 0.3;

    /// <summary>The scene name of a finding in the thumbnail. A scene of a script cannot have this name by accident.</summary>
    public const string ThumbnailScene = "(thumbnail)";

    /// <summary>How many times larger the smallest text of a thumbnail is than the smallest text of a scene.</summary>
    public const double ThumbnailTextScale = 2;

    public static IReadOnlyList<Finding> Check(Timeline timeline, CheckOptions? options = null)
    {
        options ??= new CheckOptions();
        var spans = new Dictionary<(string Kind, Scene Scene, int Node, int Other), (double Start, double End, double Last, string Message)>();
        var findings = new List<Finding>();

        void Close((string Kind, Scene Scene, int Node, int Other) key)
        {
            var (start, end, _, message) = spans[key];
            spans.Remove(key);
            if (end - start + Step >= options.MinSeconds)
            {
                var node = key.Node >= 0 ? key.Scene.Nodes[key.Node] : null;
                findings.Add(new Finding(key.Kind, key.Scene.Name, Math.Round(start, 2), Math.Round(end + Step, 2), message, key.Node, node?.Line ?? 0, node?.Origin ?? ""));
            }
        }

        void Report(string kind, Scene scene, double time, int node, string message, int other = -1)
        {
            var key = (kind, scene, node, other);
            if (spans.TryGetValue(key, out var span) && time - span.Last > Step * 1.5) Close(key);
            spans[key] = spans.TryGetValue(key, out span) ? (span.Start, time, time, span.Message) : (time, time, time, message);
        }

        foreach (var scene in timeline.Scenes)
        {
            for (var time = scene.Start; time < scene.End; time += Step)
                CheckFrame(timeline, scene, time, options, Report);
            foreach (var node in scene.Nodes.Where(n => n.Kind == NodeKind.Embed && n.Inner is not null))
                CheckEmbedded(timeline, scene, node, options, Report);
        }

        foreach (var key in spans.Keys.ToArray()) Close(key);

        // A viewer sees a thumbnail at a small size, thus its text has a larger limit than the text of a scene.
        if (timeline.Thumbnail is { Own: { } own } thumbnail)
            CheckFrame(own, own.Scenes[0], thumbnail.At, options with { MinTextSize = options.MinTextSize * ThumbnailTextScale }, (kind, scene, _, node, message, _) =>
            {
                var made = node >= 0 ? scene.Nodes[node] : null;
                findings.Add(new Finding(kind, ThumbnailScene, 0, 0, message, node, made?.Line ?? thumbnail.Line, made?.Origin ?? ""));
            });

        foreach (var caption in timeline.Captions)
        {
            var seconds = caption.End - caption.Start;
            var needed = Math.Max(1, caption.Text.Length / options.MaxCaptionSpeed);
            if (seconds + 1e-6 < needed)
                findings.Add(new Finding("caption", timeline.SceneAt(caption.Start)?.Name ?? "", caption.Start, caption.End,
                    string.Create(CultureInfo.InvariantCulture, $"The caption \"{Short(caption.Text)}\" shows for {seconds:0.##} seconds. An audience needs {needed:0.##} seconds to read {caption.Text.Length} characters.")));
        }

        return [.. findings.OrderBy(f => f.Start).ThenBy(f => f.Kind)];
    }

    /// <summary>
    /// Checks the scene of an embed node, for the time that the node plays it. A text of that scene shows smaller
    /// or larger than its size, as the node is smaller or larger than the frame, thus the limit for small text
    /// changes with that scale. A finding has the name of the scene that holds the node, and a time of that scene.
    /// </summary>
    private static void CheckEmbedded(Timeline timeline, Scene scene, Node node, CheckOptions options, Action<string, Scene, double, int, string, int> report)
    {
        var inner = node.Inner!;
        var embedded = inner.Scenes[0] with { Name = scene.Name };
        var shown = Math.Min(scene.End, node.Loop ? scene.End : node.Start + (node.SourceEnd - node.SourceStart)) - node.Start;
        for (var offset = 0.0; offset < Math.Min(shown, node.SourceEnd - node.SourceStart); offset += Step)
        {
            var time = node.Start + offset;
            if (Geometry.Opacity(scene, node, time) < Visible) continue;
            // The height in the frame of one pixel of the embedded scene.
            var scale = Geometry.VerticalScale(timeline, node, time) * node.Value(Node.HeightTrack, time) / inner.Height;
            if (scale <= 0.01) continue;
            CheckFrame(inner, embedded, node.SourceStart + offset, options,
                (kind, found, _, index, message, other) => report(kind, found, time, index, "In an embedded scene: " + message, other), scale);
        }
    }

    /// <summary>The box in the frame of the clip of the nearest group around a node that has a clip, or null.</summary>
    private static (SKRect Box, Node Group)? Clip(Timeline timeline, Node node, double time)
    {
        for (var group = node.Parent; group is not null; group = group.Parent)
        {
            if (group.Clip is null) continue;
            if (Geometry.Projection(timeline, Geometry.World(group, time)) is not { } matrix) return null;
            float width = (float)group.Value(Node.ClipWidth, time), height = (float)group.Value(Node.ClipHeight, time);
            float x = (float)group.Value(Node.ClipX, time), y = (float)group.Value(Node.ClipY, time);
            SKPoint[] corners = [new(x - width / 2, y - height / 2), new(x + width / 2, y - height / 2), new(x + width / 2, y + height / 2), new(x - width / 2, y + height / 2)];
            var mapped = corners.Select(matrix.MapPoint).ToArray();
            return (new SKRect(mapped.Min(p => p.X), mapped.Min(p => p.Y), mapped.Max(p => p.X), mapped.Max(p => p.Y)), group);
        }
        return null;
    }

    /// <summary>True if an animation changes the clip of a group at a time. A text is cut on purpose while its clip opens.</summary>
    private static bool ClipMoves(Node group, double time) => ((string[])[Node.ClipX, Node.ClipY, Node.ClipWidth, Node.ClipHeight])
        .Any(track => group.Tracks[track].Segments.Any(s => s.Start <= time + Step && s.End >= time - Step && s.From != s.To));

    /// <param name="pixel">The size at which one pixel of the timeline shows in the frame: 1 for a presentation, and the scale of the node for an embedded scene.</param>
    private static void CheckFrame(Timeline timeline, Scene scene, double time, CheckOptions options, Action<string, Scene, double, int, string, int> report, double pixel = 1)
    {
        var frame = new SKRect(0, 0, timeline.Width, timeline.Height);
        var places = Geometry.DrawSequence(scene, time);
        var shown = new List<(int Index, Node Node, SKRect Bounds, double Opacity)>();
        for (var i = 0; i < scene.Nodes.Count; i++)
        {
            var node = scene.Nodes[i];
            var opacity = Geometry.Opacity(scene, node, time);
            if (opacity < Visible || node.Value(Node.Scale, time) <= 0.05) continue;
            if (Geometry.Bounds(timeline, node, time) is { } bounds && bounds.Width > 0 && bounds.Height > 0)
                shown.Add((i, node, bounds, opacity));
        }

        // A text that the clip of its group hides fully is not on the screen, thus it has no finding. A text that
        // the clip cuts has one, but not while the clip opens or closes.
        var hidden = new HashSet<Node>(ReferenceEqualityComparer.Instance);
        foreach (var candidate in shown.Where(s => s.Node.Kind == NodeKind.Text))
        {
            if (Clip(timeline, candidate.Node, time) is not var (box, group)) continue;
            var visible = SKRect.Intersect(candidate.Bounds, box);
            if (visible.IsEmpty || visible.Width < 2 || visible.Height < 2)
            {
                hidden.Add(candidate.Node);
                continue;
            }
            var cut = Math.Max(Math.Max(box.Left - candidate.Bounds.Left, candidate.Bounds.Right - box.Right), Math.Max(box.Top - candidate.Bounds.Top, candidate.Bounds.Bottom - box.Bottom));
            if (cut > 2 && candidate.Node.Text.Trim().Length > 0 && !ClipMoves(group, time))
                report("cut", scene, time, candidate.Index, string.Create(CultureInfo.InvariantCulture, $"The text \"{Short(candidate.Node.Text)}\" is cut by the clip of its group by {cut:0} pixels."), -1);
        }
        shown.RemoveAll(s => hidden.Contains(s.Node));

        var texts = shown.Where(s => s.Node.Kind == NodeKind.Text && s.Node.Text.Trim().Length > 0 && s.Node.Value(Node.Reveal, time) > 0).ToArray();
        foreach (var text in texts)
        {
            var name = $"The text \"{Short(text.Node.Text)}\"";

            // The frame.
            var outside = Math.Max(Math.Max(-text.Bounds.Left, text.Bounds.Right - frame.Right), Math.Max(-text.Bounds.Top, text.Bounds.Bottom - frame.Bottom));
            // A camera that is not at rest shows a part of the scene on purpose, thus the frame cuts the nodes around
            // that part. Only a node that does not follow the camera must then stay in the frame.
            var cut = Root(text.Node).Camera is { } camera && !Geometry.IsAtRest(camera, time);
            if (outside > 2 && !cut)
                report("outside", scene, time, text.Index, string.Create(CultureInfo.InvariantCulture, $"{name} is outside the frame by {outside:0} pixels."), -1);

            // The size.
            using (var font = Fonts.For(text.Node))
            {
                var size = text.Node.Size * Geometry.VerticalScale(timeline, text.Node, time) * pixel;
                // The limit follows the shorter side of the frame, thus a tall frame has the same limit as a wide frame.
                var limit = options.MinTextSize * Math.Min(timeline.Width, timeline.Height);
                if (size + 0.5 < limit)
                    report("small", scene, time, text.Index, string.Create(CultureInfo.InvariantCulture, $"{name} has a size of {size:0} pixels. The limit is {limit:0} pixels."), -1);
            }

            // The box below the text: the smallest rectangle that draws before the text and holds the center of the text. Of two
            // rectangles with the same size, it is the one that draws nearer to the text.
            var center = new SKPoint(text.Bounds.MidX, text.Bounds.MidY);
            var below = shown
                .Where(s => places[s.Index] < places[text.Index] && s.Node.Kind == NodeKind.Rect && s.Bounds.Contains(center) && (s.Node.Fill != Node.NoFill || s.Node.Stroke.Length > 0))
                .OrderBy(s => s.Bounds.Width * s.Bounds.Height)
                .ThenByDescending(s => places[s.Index])
                .Select(s => ((int Index, Node Node, SKRect Bounds, double Opacity)?)s)
                .FirstOrDefault();
            if (below is { } box && box.Bounds.Width < frame.Width * 0.95)
            {
                var over = Math.Max(Math.Max(box.Bounds.Left - text.Bounds.Left, text.Bounds.Right - box.Bounds.Right), 0);
                if (over > 2)
                    report("overflow", scene, time, text.Index, string.Create(CultureInfo.InvariantCulture, $"{name} is wider than the box below it by {over:0} pixels on one side."), box.Index);
            }

            // The contrast, against the fill of the box below the text or against the background.
            var filled = shown
                .Where(s => places[s.Index] < places[text.Index] && s.Node.Kind == NodeKind.Rect && s.Node.Fill != Node.NoFill && s.Opacity > 0.9 && s.Bounds.Contains(center))
                .OrderBy(s => places[s.Index])
                .Select(s => ((int Index, Node Node)?)(s.Index, s.Node))
                .LastOrDefault();
            var picture = shown.Any(s => places[s.Index] < places[text.Index] && s.Node.Kind is NodeKind.Image or NodeKind.Video or NodeKind.Shader or NodeKind.Lottie or NodeKind.Embed && s.Bounds.Contains(center)
                && (filled is null || places[s.Index] > places[filled.Value.Index]));
            // A gradient has no one color, thus the check has no contrast for it.
            var gradient = text.Node.Gradient.Count > 1 || (filled is null ? timeline.BackgroundGradient.Count > 1 : filled.Value.Node.Gradient.Count > 1);
            if (!picture && !gradient && text.Opacity > 0.9)
            {
                var back = filled is null ? ScriptHost.Color(timeline.Background) : Color(filled.Value.Node, time, Node.FillRed, Node.FillGreen, Node.FillBlue);
                var ratio = Contrast(Color(text.Node, time, Node.FillRed, Node.FillGreen, Node.FillBlue), back);
                if (ratio < options.MinContrast)
                    report("contrast", scene, time, text.Index, string.Create(CultureInfo.InvariantCulture, $"{name} has a contrast of {ratio:0.0} to 1 against what is below it. The limit is {options.MinContrast:0.0} to 1."), -1);
            }
        }

        // A caption that covers a text. The captions show in the picture in the live player and with the captions option.
        if (timeline.CaptionAt(time) is { } caption)
        {
            using var font = new SKFont(Fonts.Default(), Captions.TextSize(timeline));
            var (_, area) = Captions.Layout(timeline, caption, font);
            foreach (var text in texts)
            {
                var both = SKRect.Intersect(text.Bounds, area);
                if (!both.IsEmpty && both.Height > 4 && both.Width > 4)
                    report("caption-overlap", scene, time, text.Index, $"The caption \"{Short(caption.Text)}\" covers the text \"{Short(text.Node.Text)}\".", -1);
            }
        }

        // Two texts that cover each other.
        for (var a = 0; a < texts.Length; a++)
            for (var b = a + 1; b < texts.Length; b++)
            {
                // The parts of one text are side by side as the letters of a text are, thus they are not two texts.
                if (texts[a].Node.Part && texts[b].Node.Part && ReferenceEquals(texts[a].Node.Parent, texts[b].Node.Parent)) continue;
                var both = SKRect.Intersect(texts[a].Bounds, texts[b].Bounds);
                if (both.IsEmpty) continue;
                var smaller = Math.Min(texts[a].Bounds.Width * texts[a].Bounds.Height, texts[b].Bounds.Width * texts[b].Bounds.Height);
                if (both.Width * both.Height > smaller * 0.1 && both.Height > texts[a].Node.Size * 0.3)
                    report("overlap", scene, time, texts[a].Index, $"The text \"{Short(texts[a].Node.Text)}\" and the text \"{Short(texts[b].Node.Text)}\" cover each other.", texts[b].Index);
            }
    }

    private static Node Root(Node node)
    {
        while (node.Parent is not null) node = node.Parent;
        return node;
    }

    private static SKColor Color(Node node, double time, string red, string green, string blue)
    {
        static byte Part(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
        return new SKColor(Part(node.Value(red, time)), Part(node.Value(green, time)), Part(node.Value(blue, time)));
    }

    /// <summary>The contrast ratio of two colors, from 1 (the same) to 21 (black and white), by the WCAG formula.</summary>
    public static double Contrast(SKColor first, SKColor second)
    {
        static double Channel(byte value)
        {
            var part = value / 255.0;
            return part <= 0.03928 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
        }
        static double Luminance(SKColor color) => 0.2126 * Channel(color.Red) + 0.7152 * Channel(color.Green) + 0.0722 * Channel(color.Blue);
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static string Short(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= 40 ? line : line[..37] + "...";
    }

    /// <summary>The findings as lines of text for a person or an LLM.</summary>
    public static string Format(IReadOnlyList<Finding> findings)
    {
        if (findings.Count == 0) return "The check found no fault.";
        var lines = findings.Select(f => string.Create(CultureInfo.InvariantCulture,
            $"[{f.Kind}] {(f.Scene == ThumbnailScene ? "the thumbnail" : $"scene \"{f.Scene}\", {f.Start:0.00} to {f.End:0.00} s")}{(f.Node >= 0 ? $", node {f.Node}" : "")}{(f.Line > 0 ? $", line {f.Line}" : "")}{(f.Origin.Length > 0 ? $" (in {f.Origin})" : "")}: {f.Message}"));
        return string.Join("\n", lines) + $"\nThe check found {findings.Count} {(findings.Count == 1 ? "fault" : "faults")}.";
    }
}
