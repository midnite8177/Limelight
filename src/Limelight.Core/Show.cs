using System.Diagnostics;
using System.Text.Json;

namespace Limelight.Core;

/// <summary>One answer of a viewer: the key of a choice, with the scene of the question.</summary>
/// <param name="Scene">The name of the scene with the choice mark.</param>
/// <param name="Line">The line of the script where that scene starts, or zero.</param>
/// <param name="Key">The key that the viewer selected.</param>
/// <param name="Goes">The scene that the playback went to.</param>
public sealed record ShowAnswer(string Scene, int Line, string Key, string Goes);

/// <summary>
/// Plays a presentation for a viewer with no window. A web page shows the picture and has the buttons, and the
/// output gets one line of JSON for each event: the start, each scene, each answer, and the end. A program that
/// made the presentation, such as an LLM, reads these lines and thus knows what the viewer did.
/// </summary>
public sealed class Show : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly PreviewSession _session;
    private readonly FrameRenderer _frames;
    private readonly TextWriter _output;
    private readonly List<ShowAnswer> _answers = [];
    private double _elapsed;
    private int _scene = -1;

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
        _session.Advance(seconds);
        _elapsed += seconds;

        var current = _session.Timeline.Scenes.Index().FirstOrDefault(s => ReferenceEquals(s.Item, _session.Scene), (Index: -1, Item: null!)).Index;
        if (current != _scene && current >= 0)
        {
            _scene = current;
            Write(new { @event = "scene", index = current, name = _session.Scene!.Name, line = _session.Scene.Line });
        }

        _frames.State = _session.State;
        _frames.Wait = _session.Wait;
        Server.PublishFrame(_frames.Render(_session.FrameTime, _session.Drift), _session.Timeline.Width, _session.Timeline.Height);
        Server.Publish(RemoteState.From(_session, TimeSpan.FromSeconds(_elapsed), DateTime.Now), Ended);
        return true;
    }

    /// <summary>True if the playback is at the end of the presentation.</summary>
    public bool Ended => !_session.Playing && _session.Time >= _session.Timeline.Duration - 1e-6;

    /// <summary>Plays the presentation in real time until the viewer ends it, or until the time limit.</summary>
    /// <param name="limit">The longest time. After it, the output gets a line with the event "timeout".</param>
    /// <param name="stop">Stops the playback.</param>
    public void Run(TimeSpan limit, CancellationToken stop = default)
    {
        // The viewer goes through the scenes at the speed of a person, thus some frames each second are enough.
        var step = 1.0 / Math.Min(_session.Timeline.Fps, 15);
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
