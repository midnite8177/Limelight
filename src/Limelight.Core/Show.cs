using System.Diagnostics;
using System.Text.Json;

namespace Limelight.Core;

/// <summary>One answer of a viewer: the key of a choice, or the value of a question, with its scene.</summary>
/// <param name="Scene">The name of the scene with the choice mark or the question.</param>
/// <param name="Line">The line of the script of the question, or the line where the scene of the choice starts, or zero.</param>
/// <param name="Key">The key of a choice that the viewer selected, or null for a question.</param>
/// <param name="Goes">The scene that the playback went to after a choice, or null for a question.</param>
/// <param name="Name">The name of the question, or null for a choice.</param>
/// <param name="Value">The answer to a question: an option, a list of options, a number or a text. Null for a choice.</param>
public sealed record ShowAnswer(string Scene, int Line, string? Key = null, string? Goes = null, string? Name = null, object? Value = null);

/// <summary>
/// Plays a presentation for a viewer with no window. A web page shows the picture and has the buttons, and the
/// output gets one line of JSON for each event: the start, each scene, each answer, and the end. A program that
/// made the presentation, such as an LLM, reads these lines and thus knows what the viewer did.
/// </summary>
public sealed class Show : IDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The question that the playback waits at, or null.</summary>
    public Question? Question => _session.Holding ? _session.Timeline.QuestionAt(_session.Time) : null;

    /// <summary>
    /// The value of an answer, if it fits the question: an option, a list of options, a number of the scale, or a
    /// text. Null if it does not fit.
    /// </summary>
    private static object? Value(Question question, string json)
    {
        JsonElement value;
        try
        {
            value = JsonDocument.Parse(json).RootElement;
        }
        catch (JsonException)
        {
            return null;
        }
        switch (question.Kind)
        {
            case "options" when question.Many && value.ValueKind == JsonValueKind.Array:
                var items = value.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.String ? v.GetString()! : "").ToArray();
                // The answer has the sequence of the options of the question.
                return items.Length > 0 && items.All(question.Options.Contains) ? question.Options.Where(items.Contains).ToArray() : null;
            case "options" when !question.Many && value.ValueKind == JsonValueKind.String:
                return question.Options.Contains(value.GetString()!) ? value.GetString() : null;
            case "scale" when value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number):
                return number >= 1 && number <= question.Scale ? number : null;
            case "text" when value.ValueKind == JsonValueKind.String:
                var text = value.GetString()!.Trim();
                return text.Length > 500 ? text[..500] : text;
            default:
                return null;
        }
    }

    private readonly PreviewSession _session;
    private readonly FrameRenderer _frames;
    private readonly TextWriter _output;
    private readonly List<ShowAnswer> _answers = [];
    private double _elapsed;
    private int _scene = -1;
    private double _drawn = -1;

    /// <param name="timeline">The presentation.</param>
    /// <param name="output">The place for the lines of JSON.</param>
    /// <param name="port">The port of the web server, or zero for a port that the system selects.</param>
    public Show(Timeline timeline, TextWriter output, int port = RemoteServer.DefaultPort + 1)
    {
        _session = new PreviewSession(() => timeline) { SkipStill = true };
        _frames = new FrameRenderer(timeline) { Live = true, FastVideo = true };
        _output = output;
        Server = new RemoteServer(port, viewer: true) { Shape = (timeline.Width, timeline.Height) };
        _session.Continue();
    }

    public RemoteServer Server { get; }

    /// <summary>
    /// True to keep the playback at its start until a page asks the server for something. A viewer who opens the
    /// page some time after the start of the program then sees the first scene from its start.
    /// </summary>
    public bool WaitForViewer { get; init; }

    /// <summary>The answers of the viewer until now.</summary>
    public IReadOnlyList<ShowAnswer> Answers => _answers;

    /// <summary>The page of the viewer as one HTML document, for a chat that shows HTML.</summary>
    public string Page => Server.ViewerPage(_session.Timeline.Width, _session.Timeline.Height);

    /// <summary>Writes the line that tells the reader where the page is.</summary>
    /// <param name="pagePath">The file with the page, or null.</param>
    public void Ready(string? pagePath) =>
        Write(new { @event = "ready", url = Server.Url, localUrl = Server.LocalUrl, page = pagePath, scenes = _session.Timeline.Scenes.Select(s => s.Name) });

    /// <summary>
    /// Does the commands of the viewer, moves the playback by a time, and gives the server the new frame. Returns
    /// false after the viewer ended the presentation.
    /// </summary>
    public bool Step(double seconds)
    {
        while (Server.TryRead(out var command))
        {
            switch (command.Name)
            {
                case "done":
                    Write(new { @event = "done", answers = _answers, state = _session.State });
                    return false;
                case "next":
                    Talk.Apply(_session, "continue");
                    break;
                case "answer":
                    if (Question is not { } question || Value(question, command.Argument) is not { } value) break;
                    var given = new ShowAnswer(_session.Scene?.Name ?? "", question.Line, Name: question.Name, Value: value);
                    _answers.RemoveAll(a => a.Name == question.Name);
                    _answers.Add(given);
                    Write(new { @event = "answer", given.Scene, given.Line, given.Name, given.Value, state = _session.State });
                    Talk.Apply(_session, "continue");
                    break;
                case "choose":
                    var scene = _session.Scene;
                    // The scene of the key comes from the mark, because the session shows the new scene only after its next frame.
                    var goes = _session.Choice?.Choices?.GetValueOrDefault(command.Argument) ?? "";
                    if (!Talk.Apply(_session, "choose", command.Argument)) break;
                    var answer = new ShowAnswer(scene?.Name ?? "", scene?.Line ?? 0, command.Argument, goes);
                    _answers.Add(answer);
                    Write(new { @event = "answer", answer.Scene, answer.Line, answer.Key, answer.Goes, state = _session.State });
                    break;
                default:
                    Talk.Apply(_session, command.Name, command.Argument);
                    break;
            }
        }
        if (!WaitForViewer || Server.Used)
        {
            _session.Advance(seconds);
            _elapsed += seconds;
        }

        var current = _session.Timeline.Scenes.Index().FirstOrDefault(s => ReferenceEquals(s.Item, _session.Scene), (Index: -1, Item: null!)).Index;
        if (current != _scene && current >= 0)
        {
            _scene = current;
            Write(new { @event = "scene", index = current, name = _session.Scene!.Name, line = _session.Scene.Line });
        }

        // A picture that is still needs no new frame: the playback waits, and no character moves in the wait.
        var still = !_session.Playing && (_session.Wait is not { } wait || _session.Timeline.WaitAt(wait.Mark) is null);
        var same = still && _drawn == _session.FrameTime;
        _drawn = still ? _session.FrameTime : -1;
        _frames.State = _session.State;
        _frames.Wait = _session.Wait;
        if (!same) Server.PublishFrame(_frames.Render(_session.FrameTime, _session.Drift), _session.Timeline.Width, _session.Timeline.Height);
        Server.Publish(RemoteState.From(_session, TimeSpan.FromSeconds(_elapsed), DateTime.Now), Ended, Question);
        return true;
    }

    /// <summary>True if the playback is at the end of the presentation.</summary>
    public bool Ended => !_session.Playing && _session.Time >= _session.Timeline.Duration - 1e-6;

    /// <summary>Plays the presentation in real time until the viewer ends it, or until the time limit.</summary>
    /// <param name="limit">The longest time. After it, the output gets a line with the event "timeout".</param>
    /// <param name="stop">Stops the playback.</param>
    public void Run(TimeSpan limit, CancellationToken stop = default)
    {
        var step = 1.0 / Math.Min(_session.Timeline.Fps, 30);
        var clock = Stopwatch.StartNew();
        var last = clock.Elapsed;
        while (!stop.IsCancellationRequested)
        {
            var now = clock.Elapsed;
            if (!Step(Math.Min((now - last).TotalSeconds, 0.25))) return;
            last = now;
            if (now > limit)
            {
                Write(new { @event = "timeout", answers = _answers, state = _session.State });
                return;
            }
            var rest = step - (clock.Elapsed - now).TotalSeconds;
            if (rest > 0) Thread.Sleep(TimeSpan.FromSeconds(rest));
        }
    }

    private void Write(object line)
    {
        _output.WriteLine(JsonSerializer.Serialize(line, Json));
        _output.Flush();
    }

    public void Dispose()
    {
        Server.Dispose();
        _frames.Dispose();
    }
}
