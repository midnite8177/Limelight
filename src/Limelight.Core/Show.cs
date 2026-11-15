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
        // A line is for a program or an LLM, not for a web page, thus HTML and other text stay as they are.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The question that the playback waits at, or null. A question that got its answer at this wait is not open.</summary>
    public Question? Question => _session.Holding && _session.Timeline.QuestionAt(_session.Time) is { } question && question.Name != _answered ? question : null;

    // The name of the question that got its answer while the playback stays at its mark. This occurs at the
    // end of a presentation that grows, where the playback cannot continue.
    private string? _answered;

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
            case "html" when value.ValueKind == JsonValueKind.Object:
                // The value of each control of the form: a text, a number, true or false, a list of texts, or
                // nothing for a number field with no number.
                var fields = new Dictionary<string, object?>();
                foreach (var field in value.EnumerateObject())
                {
                    if (field.Name.Length > 60) return null;
                    switch (field.Value.ValueKind)
                    {
                        case JsonValueKind.String: fields[field.Name] = field.Value.GetString(); break;
                        case JsonValueKind.Number: fields[field.Name] = field.Value.GetDouble(); break;
                        case JsonValueKind.True or JsonValueKind.False: fields[field.Name] = field.Value.GetBoolean(); break;
                        case JsonValueKind.Null: fields[field.Name] = null; break;
                        case JsonValueKind.Array when field.Value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String):
                            fields[field.Name] = field.Value.EnumerateArray().Select(item => item.GetString()!).ToArray();
                            break;
                        default: return null;
                    }
                }
                return fields.Count > 0 ? fields : null;
            case "text" when value.ValueKind == JsonValueKind.String:
                var text = value.GetString()!.Trim();
                return text.Length > 500 ? text[..500] : text;
            default:
                return null;
        }
    }

    private readonly PreviewSession _session;
    private FrameRenderer _frames;
    private readonly TextWriter _output;
    private readonly List<ShowAnswer> _answers = [];
    private double _elapsed;
    private int _scene = -1;
    private double _drawn = -1;
    private bool _told;
    private AudioMixer? _mixer;
    // The time of the elapsed clock to which the audio is complete, or a negative number if the audio must start again.
    private double _audioAt = -1;

    /// <summary>Reads the audio clips of the presentation. A presentation with no audio, or with audio that Limelight cannot read, has no sound.</summary>
    private void LoadAudio()
    {
        (_mixer, _audioAt) = (null, -1);
        if (_session.Timeline.Audio.Count == 0) return;
        try
        {
            _mixer = new AudioMixer(_session.Timeline);
            _mixer.Seek(_session.Drift);
        }
        catch (ScriptException)
        {
            _mixer = null;
        }
    }

    /// <summary>Mixes the audio for the time of one step and gives it to the server, while a page plays the audio.</summary>
    private void Sound(double seconds)
    {
        if (_mixer is null || !Server.Listening || !_session.Presenting || _session.Poster)
        {
            _audioAt = -1;
            return;
        }
        _mixer.Track(_session.Time, _session.Drift);
        var elapsed = _session.Time + _session.Drift;
        // After a jump, the audio starts again at the new time.
        if (_audioAt < 0 || Math.Abs(_audioAt - elapsed) > 0.15) _audioAt = elapsed;
        var frames = Math.Min((int)Math.Round((elapsed + seconds - _audioAt) * AudioMix.SampleRate), AudioMix.SampleRate);
        if (frames <= 0) return;
        var samples = new short[frames * AudioMix.Channels];
        _mixer.Mix(_audioAt, _session.Drift, samples);
        _audioAt += (double)frames / AudioMix.SampleRate;
        Server.PublishAudio(samples);
    }
    private DateTime _seen, _written;

    // The count of the scenes that the last run of the script added and the index of the first of them, while
    // the viewer did not go to a different scene.
    private (int Count, int First)? _added;
    private string? _addedIn;

    /// <summary>The count of the new scenes that the page offers to the viewer, and the index of the first of them. Null if there is none.</summary>
    public (int Count, int First)? Added => _added;
    private readonly string? _script;

    /// <summary>The time of the last change of the script file.</summary>
    private DateTime Written() => _script is not null && File.Exists(_script) ? File.GetLastWriteTimeUtc(_script) : default;

    /// <param name="timeline">The presentation.</param>
    /// <param name="output">The place for the lines of JSON.</param>
    /// <param name="port">The port of the web server, or zero for a port that the system selects.</param>
    public Show(Timeline timeline, TextWriter output, int port = RemoteServer.DefaultPort + 1)
        : this(() => timeline, output, port)
    {
    }

    /// <param name="load">Runs the script and gives its timeline. A presentation that grows runs it again for each change of the script.</param>
    /// <param name="output">The place for the lines of JSON.</param>
    /// <param name="port">The port of the web server, or zero for a port that the system selects.</param>
    /// <param name="script">The script file. When it changes while the show runs, the show runs it again. Null for a presentation that does not change.</param>
    public Show(Func<Timeline> load, TextWriter output, int port = RemoteServer.DefaultPort + 1, string? script = null)
    {
        // The time of the file comes before the first run of the script, thus a change after that run is a change.
        _script = script;
        _written = _seen = Written();
        _session = new PreviewSession(load) { SkipStill = true };
        if (_session.Error is not null) throw new ScriptException(_session.Error);
        _frames = new FrameRenderer(_session.Timeline) { Live = true, FastVideo = true };
        _output = output;
        Server = new RemoteServer(port, viewer: true) { Shape = (_session.Timeline.Width, _session.Timeline.Height) };
        _session.Jumped += () => { _mixer?.Seek(_session.Drift); _audioAt = -1; };
        _session.Wrapped += loopStart => _mixer?.Wrap(loopStart, _session.Drift);
        _session.Moved += (from, to) => _mixer?.Jump(from, to, _session.Drift);
        LoadAudio();
        _session.Continue();
    }

    /// <summary>
    /// True if the viewer is at the end and the script told that more scenes come. The page then shows that the
    /// next scene is not ready.
    /// </summary>
    public bool Pending => Ended && _session.Timeline.More;

    /// <summary>
    /// Runs the script again, for a script that got more scenes. The viewer keeps the place in the scene. A viewer
    /// who waited at the end for the next scene goes on into it. The output gets a line with the event "reloaded",
    /// or with the event "error" and the message if the script has an error. The presentation then does not change.
    /// </summary>
    public bool Reload()
    {
        var waited = Pending;
        var before = _session.Timeline.Scenes.Select(s => s.Name).ToHashSet();
        if (!_session.Extend())
        {
            Write(new { @event = "error", message = _session.Error });
            return false;
        }
        var timeline = _session.Timeline;
        _frames.Dispose();
        _frames = new FrameRenderer(timeline) { Live = true, FastVideo = true };
        Server.Shape = (timeline.Width, timeline.Height);
        (_drawn, _told) = (-1, false);
        LoadAudio();
        if (waited && !Ended) _session.Continue();
        // The page offers the new scenes to a viewer who is not on the way into them.
        var added = timeline.Scenes.Index().Where(s => !before.Contains(s.Item.Name)).ToArray();
        _added = added.Length > 0 && !_session.Playing ? (added.Length, added[0].Index) : null;
        _addedIn = _session.Scene?.Name;
        Write(new { @event = "reloaded", scenes = timeline.Scenes.Select(s => s.Name), added = added.Select(s => s.Item.Name), more = timeline.More });
        return true;
    }

    public RemoteServer Server { get; }

    /// <summary>
    /// True to keep the playback at its start until a page asks the server for something. A viewer who opens the
    /// page some time after the start of the program then sees the first scene from its start.
    /// </summary>
    public bool WaitForViewer { get; init; }

    /// <summary>The answers of the viewer until now.</summary>
    public IReadOnlyList<ShowAnswer> Answers => _answers;

    /// <summary>A small page for a chat that shows HTML. It loads the page of the viewer from the server into a frame.</summary>
    public string Page => Server.ShellPage();

    /// <summary>Writes the line that tells the reader where the page is.</summary>
    /// <param name="pagePath">The file with the page, or null.</param>
    public void Ready(string? pagePath) =>
        Write(new { @event = "ready", url = Server.Url, localUrl = Server.LocalUrl, page = pagePath, scenes = _session.Timeline.Scenes.Select(s => s.Name), next = 1, html = Page });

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
                case "start":
                    _go = true;
                    break;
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
                    _answered = question.Name;
                    break;
                case "question":
                    string words;
                    try
                    {
                        words = JsonSerializer.Deserialize<string>(command.Argument)?.Trim() ?? "";
                    }
                    catch (JsonException)
                    {
                        break;
                    }
                    if (words.Length == 0) break;
                    Write(new
                    {
                        @event = "question", scene = _session.Scene?.Name, line = _session.Scene?.Line,
                        seconds = Math.Round(_session.Time - (_session.Scene?.Start ?? 0), 2), text = words.Length > 500 ? words[..500] : words,
                    });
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
        if (Started)
        {
            Sound(seconds);
            _session.Advance(seconds);
            _elapsed += seconds;
        }

        var current = _session.Timeline.Scenes.Index().FirstOrDefault(s => ReferenceEquals(s.Item, _session.Scene), (Index: -1, Item: null!)).Index;
        // The offer of the new scenes ends when the viewer goes to a different scene.
        if (_added is not null && _session.Scene?.Name != _addedIn) _added = null;
        if (current != _scene && current >= 0)
        {
            _scene = current;
            Write(new { @event = "scene", index = current, name = _session.Scene!.Name, line = _session.Scene.Line });
        }

        if (!_session.Holding) _answered = null;

        // A program that makes the scenes must know that the viewer waits for the next scene.
        if (Pending && !_told) Write(new { @event = "waiting", scene = _session.Scene?.Name, answers = _answers });
        _told = Pending;

        // A picture that is still needs no new frame: the playback waits, and no character moves in the wait.
        var still = !_session.Playing && (_session.Wait is not { } wait || _session.Timeline.WaitAt(wait.Mark) is null);
        var same = still && _drawn == _session.FrameTime;
        _frames.State = _session.State;
        _frames.Wait = _session.Wait;
        // The server does not take each frame. The still picture is complete only after the server took it.
        if (!same) _drawn = Server.PublishFrame(_frames.Render(_session.FrameTime, _session.Drift), _session.Timeline.Width, _session.Timeline.Height) && still ? _session.FrameTime : -1;
        Server.Publish(RemoteState.From(_session, TimeSpan.FromSeconds(_elapsed), DateTime.Now), Ended, Question, Pending, _added, _mixer is not null, !Started);
        return true;
    }

    private bool _go;

    /// <summary>
    /// True after the playback started. A show that waits for its viewer starts at the first request of a page. If
    /// the presentation has audio, it starts at the start command of the page, because a browser plays sound only
    /// after an action of the person, and the person must not lose the first sentence.
    /// </summary>
    public bool Started => !WaitForViewer || (_mixer is null ? Server.Used : _go);

    /// <summary>True if the playback is at the end of the presentation.</summary>
    public bool Ended => !_session.Playing && _session.Time >= _session.Timeline.Duration - 1e-6;

    /// <summary>Plays the presentation in real time until the viewer ends it, or until the time limit.</summary>
    /// <param name="limit">The longest time. After it, the output gets a line with the event "timeout".</param>
    /// <param name="stop">Stops the playback.</param>
    public void Run(TimeSpan limit, CancellationToken stop = default)
    {
        var looked = TimeSpan.Zero;
        var step = 1.0 / Math.Min(_session.Timeline.Fps, 30);
        var clock = Stopwatch.StartNew();
        var last = clock.Elapsed;
        while (!stop.IsCancellationRequested)
        {
            var now = clock.Elapsed;
            // An editor can write a file in more than one step, thus the file must be the same at two looks.
            if (_script is not null && now - looked > TimeSpan.FromMilliseconds(250))
            {
                looked = now;
                var current = Written();
                if (current != _written && current == _seen) { _written = current; Reload(); }
                _seen = current;
            }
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
        var json = JsonSerializer.Serialize(line, Json);
        Server.AddEvent(json);
        _output.WriteLine(json);
        _output.Flush();
    }

    public void Dispose()
    {
        Server.Dispose();
        _frames.Dispose();
    }
}
