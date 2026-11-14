using System.Text.Json;
using System.Text.Json.Serialization;

namespace Limelight.Core;

/// <summary>The data that a player needs to control the playback of a rendered presentation.</summary>
public static class Manifest
{
    /// <summary>The name of the MP4 metadata tag that holds the manifest.</summary>
    public const string TagName = "limelight";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string ToJson(Timeline timeline) => JsonSerializer.Serialize(new
    {
        version = 1,
        timeline.Width,
        timeline.Height,
        timeline.Fps,
        timeline.Duration,
        scenes = timeline.Scenes.Select(s => new { s.Name, s.Start, s.End, fadeIn = s.FadeIn > 0 ? s.FadeIn : (double?)null, fadeOut = s.FadeOut > 0 ? s.FadeOut : (double?)null }),
        marks = timeline.Marks.Select(m => new { m.Kind, m.Time, m.LoopStart, m.Choices, m.Target, m.Changes, m.ChoiceChanges, m.Condition }),
        state = timeline.State.Count > 0 ? timeline.State : null,
        captions = timeline.Captions.Count > 0 ? timeline.Captions : null,
        notes = timeline.Notes.Count > 0 ? timeline.Notes : null,
        audio = timeline.Audio.Select(a => new
        {
            source = Path.GetFileName(a.Source), a.Time, a.Duration, a.Loop, a.Volume,
            fadeIn = a.FadeIn > 0 ? a.FadeIn : (double?)null,
            fadeOut = a.FadeOut > 0 ? a.FadeOut : (double?)null,
        }),
    }, Options);

    /// <summary>The scene at a time and the property values of each of its nodes at that time.</summary>
    public static string StateJson(Timeline timeline, double time)
    {
        var scene = timeline.SceneAt(time);
        return JsonSerializer.Serialize(new
        {
            time,
            scene = scene?.Name,
            sceneLine = scene?.Line > 0 ? scene.Line : (int?)null,
            camera = scene?.Camera is { } camera && !Geometry.IsAtRest(camera, time)
                ? new { x = camera.Value(Node.X, time), y = camera.Value(Node.Y, time), zoom = camera.Value(Node.Scale, time), rotation = camera.Value(Node.Rotation, time) }
                : null,
            caption = timeline.CaptionAt(time)?.Text,
            note = timeline.NoteAt(time)?.Text,
            mark = timeline.Marks.Where(m => m.Time == time).Select(m => (MarkKind?)m.Kind).FirstOrDefault(),
            loop = timeline.Marks.Where(m => m.LoopStart <= time && time < m.Time).Select(m => new { start = m.LoopStart, end = m.Time }).FirstOrDefault(),
            nodes = (scene?.Nodes ?? []).Select((node, index) => new
            {
                index,
                node.Kind,
                line = node.Line > 0 ? node.Line : (int?)null,
                origin = node.Origin.Length > 0 ? node.Origin : null,
                ambient = node.Ambient ? true : (bool?)null,
                only = node.Only == NodeOnly.Both ? (NodeOnly?)null : node.Only,
                @fixed = node.Parent is null && node.Camera is null ? true : (bool?)null,
                text = node.Kind == NodeKind.Text ? node.Text : null,
                font = node.Font.Length > 0 ? Path.GetFileName(node.Font) : null,
                bold = node.Bold ? true : (bool?)null,
                fill = !NodeType.For(node.Kind).HasFill ? null
                    : node.Fill == Node.NoFill ? Node.NoFill
                    : $"#{Part(node, Node.FillRed, time):x2}{Part(node, Node.FillGreen, time):x2}{Part(node, Node.FillBlue, time):x2}",
                stroke = node.Stroke.Length > 0 && NodeType.For(node.Kind).HasSize ? $"#{Part(node, Node.StrokeRed, time):x2}{Part(node, Node.StrokeGreen, time):x2}{Part(node, Node.StrokeBlue, time):x2}" : null,
                radius = node.Radius > 0 ? node.Radius : (double?)null,
                gradient = node.Gradient.Count > 1 ? node.Gradient : null,
                shadow = node.Shadow,
                layer = node.Value(Node.Layer, time) != 0 ? node.Value(Node.Layer, time) : (double?)null,
                blur = node.Value(Node.Blur, time) > 0 ? node.Value(Node.Blur, time) : (double?)null,
                backdropBlur = node.BackdropBlur > 0 ? node.BackdropBlur : (double?)null,
                x2 = node.Kind == NodeKind.Line ? node.Value(Node.X, time) + node.Points[^1].X : (double?)null,
                y2 = node.Kind == NodeKind.Line ? node.Value(Node.Y, time) + node.Points[^1].Y : (double?)null,
                points = node.Kind == NodeKind.Line && node.Points.Count > 1 ? node.Points.Count + 1 : (int?)null,
                anchor = (node.AnchorX, node.AnchorY) == (0, 0) ? null : $"{node.AnchorX},{node.AnchorY}",
                reveal = node.Kind == NodeKind.Text && node.Value(Node.Reveal, time) < 1 ? node.Value(Node.Reveal, time) : (double?)null,
                progress = node.Kind == NodeKind.Line ? node.Value(Node.Progress, time) : (double?)null,
                source = node.Source.Length > 0 ? node.Source : null,
                sourceFrame = node.Kind == NodeKind.Video ? node.SourceFrame(time, timeline.Fps) : (int?)null,
                x = node.Value(Node.X, time),
                y = node.Value(Node.Y, time),
                opacity = node.Value(Node.Opacity, time),
                scale = node.Value(Node.Scale, time),
                rotation = node.Value(Node.Rotation, time),
                z = node.Value(Node.Z, time) is var z and not 0 ? z : (double?)null,
                rotationX = node.Value(Node.RotationX, time) is var rx and not 0 ? rx : (double?)null,
                rotationY = node.Value(Node.RotationY, time) is var ry and not 0 ? ry : (double?)null,
                group = node.Parent is null ? (int?)null : scene!.Nodes.Index().First(n => n.Item == node.Parent).Index,
                width = node.Kind == NodeKind.Text ? Math.Round(TextSize(node).Width, 1) : node.Kind is NodeKind.Line or NodeKind.Group ? (double?)null : node.Value(Node.WidthTrack, time),
                height = node.Kind == NodeKind.Text ? Math.Round(TextSize(node).Height, 1) : node.Kind is NodeKind.Line or NodeKind.Group ? (double?)null : node.Value(Node.HeightTrack, time),
                align = node.Kind == NodeKind.Text && node.Align != TextAlign.Center ? node.Align : (TextAlign?)null,
                lines = node.Kind == NodeKind.Text && TextSize(node).Lines.Count > 1 ? TextSize(node).Lines.Count : (int?)null,
                size = node.Kind == NodeKind.Text ? node.Size : (double?)null,
                mono = node.Mono ? true : (bool?)null,
                lineHeight = node.Kind == NodeKind.Text && node.LineHeight != 1.25 ? node.LineHeight : (double?)null,
                strokeWidth = node.Stroke.Length > 0 ? node.StrokeWidth : (double?)null,
                thickness = node.Kind == NodeKind.Line ? node.StrokeWidth : (double?)null,
                arrow = node.Arrow ? true : (bool?)null,
            }),
        }, StateOptions);
    }

    private static int Part(Node node, string track, double time) => (int)Math.Clamp(Math.Round(node.Value(track, time)), 0, 255);

    /// <summary>The measured lines of a text node, with its own font.</summary>
    private static TextBlock TextSize(Node node)
    {
        using var font = Fonts.For(node);
        return TextLayout.Of(node, font);
    }

    private static readonly JsonSerializerOptions StateOptions = new(Options)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}
