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
    };

    public static string ToJson(Timeline timeline) => JsonSerializer.Serialize(new
    {
        version = 1,
        timeline.Width,
        timeline.Height,
        timeline.Fps,
        timeline.Duration,
        scenes = timeline.Scenes.Select(s => new { s.Name, s.Start, s.End }),
        marks = timeline.Marks.Select(m => new { m.Kind, m.Time }),
    }, Options);
}
