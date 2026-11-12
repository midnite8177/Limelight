namespace Limelight.Core;

public enum NodeKind { Text, Rect, Ellipse }

public enum MarkKind { Hold }

/// <summary>A point in time where the player stops until the presenter gives an input.</summary>
public sealed record Mark(MarkKind Kind, double Time);

/// <summary>One change of a property value between two times.</summary>
public sealed record Segment(double Start, double End, double From, double To, Func<double, double> Ease);

/// <summary>A property value that changes with time.</summary>
public sealed class Track(double initial)
{
    private readonly List<Segment> _segments = [];

    public double Initial { get; } = initial;

    public void Add(Segment segment) => _segments.Add(segment);

    public double At(double time)
    {
        var value = Initial;
        foreach (var s in _segments)
        {
            if (time < s.Start) break;
            if (time >= s.End || s.End <= s.Start) { value = s.To; continue; }
            var u = (time - s.Start) / (s.End - s.Start);
            return s.From + (s.To - s.From) * s.Ease(u);
        }
        return value;
    }
}

public sealed class Node
{
    public const string X = "x", Y = "y", Opacity = "opacity", Scale = "scale", Rotation = "rotation";

    public required NodeKind Kind { get; init; }
    public string Text { get; init; } = "";
    public double Width { get; init; }
    public double Height { get; init; }
    public double Size { get; init; } = 48;
    public string Fill { get; init; } = "#ffffff";

    public Dictionary<string, Track> Tracks { get; } = new()
    {
        [X] = new Track(0),
        [Y] = new Track(0),
        [Opacity] = new Track(1),
        [Scale] = new Track(1),
        [Rotation] = new Track(0),
    };

    public double Value(string property, double time) => Tracks[property].At(time);
}

public sealed record Scene(string Name, double Start, double End, IReadOnlyList<Node> Nodes);

/// <summary>The full record of a presentation. A frame is a function of the timeline and a time.</summary>
public sealed record Timeline(
    int Width,
    int Height,
    int Fps,
    string Background,
    IReadOnlyList<Scene> Scenes,
    IReadOnlyList<Mark> Marks)
{
    public double Duration => Scenes.Count == 0 ? 0 : Scenes[^1].End;

    public int FrameCount => (int)Math.Round(Duration * Fps);

    public Scene? SceneAt(double time)
    {
        foreach (var scene in Scenes)
            if (time >= scene.Start && time < scene.End) return scene;
        return Scenes.Count > 0 && time >= Duration ? Scenes[^1] : null;
    }
}

public static class Easing
{
    public static Func<double, double> Named(string name) => name switch
    {
        "linear" => u => u,
        "easeInCubic" => u => u * u * u,
        "easeOutCubic" => u => 1 - Math.Pow(1 - u, 3),
        "easeInOutCubic" => u => u < 0.5 ? 4 * u * u * u : 1 - Math.Pow(-2 * u + 2, 3) / 2,
        _ => throw new ScriptException($"The easing \"{name}\" does not exist. Use linear, easeInCubic, easeOutCubic, or easeInOutCubic."),
    };
}

public sealed class ScriptException(string message, Exception? inner = null) : Exception(message, inner);
