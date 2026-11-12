using Jint;
using Jint.Native;
using Jint.Runtime;

namespace Limelight.Core;

/// <summary>Runs a presentation script one time and records the timeline that the script describes.</summary>
public static class ScriptHost
{
    /// <param name="script">The text of the script.</param>
    /// <param name="baseDirectory">The directory that the asset paths in the script are relative to.</param>
    public static Timeline Record(string script, string? baseDirectory = null)
    {
        var recorder = new Recorder(baseDirectory ?? Directory.GetCurrentDirectory());
        var engine = new Engine(options => options.TimeoutInterval(TimeSpan.FromSeconds(10)));
        engine.SetValue("presentation", new Action<JsValue>(recorder.Configure));
        engine.SetValue("scene", new Action<string, JsValue>((name, body) =>
        {
            var scene = recorder.StartScene(name);
            engine.Invoke(body, scene);
            recorder.EndScene(scene);
        }));

        try
        {
            engine.Execute(script);
        }
        catch (JavaScriptException e)
        {
            throw new ScriptException($"The script failed at line {e.Location.Start.Line}: {e.Message}", e);
        }
        catch (Exception e) when (e is not ScriptException)
        {
            throw new ScriptException($"The script failed: {e.Message}", e);
        }

        return recorder.Build();
    }

    internal static double Number(JsValue? options, string name, double fallback)
    {
        if (options is null || !options.IsObject()) return fallback;
        var value = options.AsObject().Get(name);
        return value.IsNumber() ? value.AsNumber() : fallback;
    }

    internal static bool Flag(JsValue? options, string name, bool fallback)
    {
        if (options is null || !options.IsObject()) return fallback;
        var value = options.AsObject().Get(name);
        return value.IsBoolean() ? value.AsBoolean() : fallback;
    }

    internal static string Text(JsValue? options, string name, string fallback)
    {
        if (options is null || !options.IsObject()) return fallback;
        var value = options.AsObject().Get(name);
        return value.IsString() ? value.AsString() : fallback;
    }
}

internal sealed class Recorder(string baseDirectory)
{
    private readonly List<Scene> _scenes = [];
    private readonly List<Mark> _marks = [];
    private int _width = 1920, _height = 1080, _fps = 30;
    private string _background = "#000000";
    private double _cursor;

    public void Configure(JsValue options)
    {
        _width = (int)ScriptHost.Number(options, "width", _width);
        _height = (int)ScriptHost.Number(options, "height", _height);
        _fps = (int)ScriptHost.Number(options, "fps", _fps);
        _background = ScriptHost.Text(options, "background", _background);
        if (_width <= 0 || _height <= 0 || _fps <= 0)
            throw new ScriptException("The width, the height, and the fps must be more than zero.");
        if (_width % 2 != 0 || _height % 2 != 0)
            throw new ScriptException("The width and the height must be even numbers.");
    }

    public int Fps => _fps;

    public string AssetPath(string path)
    {
        var full = Path.GetFullPath(path, baseDirectory);
        return File.Exists(full) ? full : throw new ScriptException($"The asset \"{path}\" does not exist. Limelight looked for {full}.");
    }

    public SceneRecorder StartScene(string name) => new(this, name, _cursor);

    public void EndScene(SceneRecorder scene)
    {
        _scenes.Add(new Scene(scene.Name, scene.Start, scene.Cursor, scene.Nodes));
        _cursor = scene.Cursor;
    }

    public void AddMark(Mark mark) => _marks.Add(mark);

    public Timeline Build() => new(_width, _height, _fps, _background, _scenes, _marks);
}

/// <summary>The object that a script gets for one scene. Each call adds to the timeline at the cursor.</summary>
public sealed class SceneRecorder
{
    private readonly Recorder _recorder;

    internal SceneRecorder(Recorder recorder, string name, double start)
    {
        _recorder = recorder;
        Name = name;
        Start = start;
        Cursor = start;
    }

    internal string Name { get; }
    internal double Start { get; }
    internal double Cursor { get; private set; }
    internal List<Node> Nodes { get; } = [];

    public NodeHandle Text(string text, JsValue? options = null) => Add(NodeKind.Text, text, options);

    public NodeHandle Rect(JsValue? options = null) => Add(NodeKind.Rect, "", options);

    /// <summary>Adds an image. With no size, the node has the size of the image. With one side, the other side keeps the shape.</summary>
    public NodeHandle Image(string path, JsValue? options = null)
    {
        var source = _recorder.AssetPath(path);
        return Add(NodeKind.Image, "", options, source, MediaProbe.Image(source));
    }

    /// <summary>Adds a video that starts its playback at the cursor.</summary>
    public NodeHandle Video(string path, JsValue? options = null)
    {
        var source = _recorder.AssetPath(path);
        return Add(NodeKind.Video, "", options, source, MediaProbe.Video(source));
    }

    public NodeHandle Ellipse(JsValue? options = null) => Add(NodeKind.Ellipse, "", options);

    /// <summary>Starts all the given animations at the cursor, then moves the cursor to the end of the longest one.</summary>
    public void Play(params object[] animations)
    {
        double longest = 0;
        foreach (var item in animations)
        {
            if (item is not Animation animation)
                throw new ScriptException("play() accepts only animations. Make an animation with node.to().");
            animation.Apply(Cursor);
            longest = Math.Max(longest, animation.Duration);
        }
        Advance(longest);
    }

    public void Wait(double seconds)
    {
        if (seconds < 0) throw new ScriptException("wait() needs a duration of zero or more.");
        Advance(seconds);
    }

    // The round removes the binary error that a sum of decimal durations collects.
    private void Advance(double seconds) => Cursor = Math.Round(Cursor + seconds, 6);

    public void WaitForInput() => _recorder.AddMark(new Mark(MarkKind.Hold, Cursor));

    private NodeHandle Add(NodeKind kind, string text, JsValue? options, string source = "", MediaInfo? media = null)
    {
        double width = ScriptHost.Number(options, "width", double.NaN), height = ScriptHost.Number(options, "height", double.NaN);
        if (media is not null)
        {
            var shape = (double)media.Width / media.Height;
            if (double.IsNaN(width)) width = double.IsNaN(height) ? media.Width : height * shape;
            if (double.IsNaN(height)) height = width / shape;
        }

        var sourceStart = ScriptHost.Number(options, "start", 0);
        var sourceEnd = ScriptHost.Number(options, "end", media?.Duration ?? 0);
        if (kind == NodeKind.Video && (sourceStart < 0 || sourceEnd <= sourceStart))
            throw new ScriptException("video() needs a start of zero or more, and an end that is after the start.");

        var node = new Node
        {
            Kind = kind,
            Text = text,
            Width = double.IsNaN(width) ? 100 : width,
            Height = double.IsNaN(height) ? 100 : height,
            Start = Cursor,
            Source = source,
            SourceStart = sourceStart,
            SourceEnd = sourceEnd,
            Loop = ScriptHost.Flag(options, "loop", false),
            Size = ScriptHost.Number(options, "size", 48),
            Fill = ScriptHost.Text(options, "fill", "#ffffff"),
        };
        foreach (var property in node.Tracks.Keys.ToArray())
            node.Tracks[property] = new Track(ScriptHost.Number(options, property, node.Tracks[property].Initial));
        Nodes.Add(node);
        return new NodeHandle(node);
    }
}

/// <summary>The object that a script gets for one node.</summary>
public sealed class NodeHandle
{
    private readonly Node _node;
    private readonly Dictionary<string, double> _latest;

    internal NodeHandle(Node node)
    {
        _node = node;
        _latest = node.Tracks.ToDictionary(p => p.Key, p => p.Value.Initial);
    }

    /// <summary>Makes an animation that changes the given properties to new values during the duration.</summary>
    public Animation To(JsValue properties, double duration = 0, string easing = "easeInOutCubic")
    {
        if (!properties.IsObject()) throw new ScriptException("to() needs an object of properties, for example { opacity: 1 }.");
        if (duration < 0) throw new ScriptException("to() needs a duration of zero or more.");
        var ease = Easing.Named(easing);
        var targets = new Dictionary<string, double>();
        foreach (var (key, value) in properties.AsObject().GetOwnProperties())
        {
            var name = key.ToString();
            if (!_node.Tracks.ContainsKey(name))
                throw new ScriptException($"The property \"{name}\" cannot change with time. Use {string.Join(", ", _node.Tracks.Keys)}.");
            targets[name] = TypeConverter.ToNumber(value.Value);
        }
        return new Animation(duration, start =>
        {
            foreach (var (name, target) in targets)
            {
                _node.Tracks[name].Add(new Segment(start, start + duration, _latest[name], target, ease));
                _latest[name] = target;
            }
        });
    }
}

public sealed class Animation
{
    private readonly Action<double> _apply;

    internal Animation(double duration, Action<double> apply)
    {
        Duration = duration;
        _apply = apply;
    }

    internal double Duration { get; }

    internal void Apply(double start) => _apply(start);
}
