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
        scenes = timeline.Scenes.Select(s => new { s.Name, s.Start, s.End }),
        marks = timeline.Marks.Select(m => new { m.Kind, m.Time, m.LoopStart, m.Choices, m.Target }),
        captions = timeline.Captions.Count > 0 ? timeline.Captions : null,
        audio = timeline.Audio.Select(a => new { source = Path.GetFileName(a.Source), a.Time, a.Duration, a.Loop, a.Volume }),
    }, Options);

    /// <summary>The scene at a time and the property values of each of its nodes at that time.</summary>
    public static string StateJson(Timeline timeline, double time)
    {
        var scene = timeline.SceneAt(time);
        return JsonSerializer.Serialize(new
        {
            time,
            scene = scene?.Name,
            caption = timeline.CaptionAt(time)?.Text,
            mark = timeline.Marks.Where(m => m.Time == time).Select(m => (MarkKind?)m.Kind).FirstOrDefault(),
            loop = timeline.Marks.Where(m => m.LoopStart <= time && time < m.Time).Select(m => new { start = m.LoopStart, end = m.Time }).FirstOrDefault(),
            nodes = (scene?.Nodes ?? []).Select((node, index) => new
            {
                index,
                node.Kind,
                ambient = node.Ambient ? true : (bool?)null,
                text = node.Kind == NodeKind.Text ? node.Text : null,
                font = node.Font.Length > 0 ? Path.GetFileName(node.Font) : null,
                bold = node.Bold ? true : (bool?)null,
                fill = node.Kind is NodeKind.Image or NodeKind.Video ? null : node.Fill,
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
                width = node.Kind == NodeKind.Text ? Math.Round(TextSize(node).Width, 1) : node.Width,
                height = node.Kind == NodeKind.Text ? Math.Round(TextSize(node).Height, 1) : node.Height,
                align = node.Kind == NodeKind.Text && node.Align != TextAlign.Center ? node.Align : (TextAlign?)null,
                lines = node.Kind == NodeKind.Text && TextSize(node).Lines.Count > 1 ? TextSize(node).Lines.Count : (int?)null,
                size = node.Kind == NodeKind.Text ? node.Size : (double?)null,
            }),
        }, StateOptions);
    }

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
