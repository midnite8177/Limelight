namespace Limelight.Core;

/// <summary>
/// The state of a preview: the timeline from the last good run of the script, the time position, and the playback
/// state. It has no window, thus a test can control it directly.
/// </summary>
public sealed class PreviewSession
{
    private static readonly Timeline Empty = new(1280, 720, 30, "#000000", [], []);

    private readonly Func<ICollection<string>, Timeline> _load;
    private Mark? _released;

    /// <summary>Makes a session for a script. Each reload runs the script again.</summary>
    /// <param name="typeScript">True if the script is TypeScript.</param>
    public PreviewSession(Func<string> readScript, string? baseDirectory = null, bool typeScript = false)
        : this(imports => ScriptHost.Record(readScript(), baseDirectory, imports, typeScript))
    {
    }

    /// <summary>Makes a session for a timeline from a different origin, for example a bundle.</summary>
    public PreviewSession(Func<Timeline> load)
        : this(_ => load())
    {
    }

    private PreviewSession(Func<ICollection<string>, Timeline> load)
    {
        _load = load;
        Timeline = Empty;
        Reload();
    }

    /// <summary>The timeline from the last run of the script that had no error.</summary>
    public Timeline Timeline { get; private set; }

    /// <summary>
    /// The files that the last run of the script imported, also if that run had an error. A preview looks at these
    /// files to know when to run the script again.
    /// </summary>
    public IReadOnlyList<string> Imports { get; private set; } = [];

    /// <summary>The error from the last run of the script, or null if that run had no error.</summary>
    public string? Error { get; private set; }

    public double Time { get; private set; }

    /// <summary>
    /// The time that the playback spent at marks: the time at hold marks, and the time of each completed loop. The
    /// time plus the drift is the elapsed clock, which ambient nodes and audio clips follow.
    /// </summary>
    public double Drift { get; private set; }

    public bool Playing { get; private set; }

    /// <summary>True when the time position is on a hold mark and the playback does not move.</summary>
    public bool Holding => !Playing && Timeline.Marks.Any(m => m.Kind == MarkKind.Hold && m.Time == Time);

    /// <summary>True when the playback is in a loop and waits for the input that lets it continue after the loop.</summary>
    public bool Looping => Playing && Loop is not null;

    /// <summary>The choice mark that the playback waits at, or null.</summary>
    public Mark? Choice => Playing ? null : Timeline.Marks.FirstOrDefault(m => m.Kind == MarkKind.Choice && m.Time == Time);

    /// <summary>True when the presentation shows to an audience: the playback moves, or it waits at a mark.</summary>
    public bool Presenting => Playing || Holding || Choice is not null;

    /// <summary>The time of the frame that shows now. It is the start of the frame that contains the time position.</summary>
    public double FrameTime
    {
        get
        {
            var mark = Playing ? null : Timeline.Marks.FirstOrDefault(m => m.Kind is MarkKind.Hold or MarkKind.Choice && m.Time == Time);
            var time = mark is null ? Time : Timeline.WaitTime(mark);
            return Math.Floor(time * Timeline.Fps + 1e-9) / Timeline.Fps;
        }
    }

    /// <summary>The scene of the frame that shows now.</summary>
    public Scene? Scene => Timeline.SceneAt(FrameTime);

    /// <summary>Occurs when the time position moves to a different place, other than by playback.</summary>
    public event Action? Jumped;

    /// <summary>
    /// Occurs when the playback goes to a different scene for a choice or a jump. The arguments are the time before
    /// and the time after. The elapsed clock does not stop.
    /// </summary>
    public event Action<double, double>? Moved;

    /// <summary>Occurs when the playback goes back to the start of a loop. The argument is the loop start.</summary>
    public event Action<double>? Wrapped;

    private Mark? Loop => Timeline.Marks.FirstOrDefault(m =>
        m.Kind == MarkKind.Loop && m.LoopStart <= Time && Time < m.Time && m != _released);

    /// <summary>
    /// Runs the script again. The time position stays the same. If the script has an error, the session keeps the
    /// earlier timeline and returns false.
    /// </summary>
    public bool Reload()
    {
        try
        {
            var imports = new List<string>();
            Imports = imports;
            Timeline = _load(imports);
            Error = null;
        }
        catch (ScriptException e)
        {
            Error = e.Message;
        }
        catch (IOException e)
        {
            Error = $"Limelight cannot read the script: {e.Message}";
        }
        Time = Math.Min(Time, Timeline.Duration);
        _released = null;
        Jumped?.Invoke();
        return Error is null;
    }

    /// <summary>
    /// Moves the time position forward if the playback is on. The playback stops at a hold mark and at the end. At a
    /// loop mark, the playback goes back to the loop start unless the input came.
    /// </summary>
    public void Advance(double seconds)
    {
        if (!Playing)
        {
            if (Holding || Choice is not null) Drift += seconds;
            return;
        }

        var target = Time + seconds;
        var mark = Timeline.Marks.Where(m => m.Time > Time && m.Time <= target).MinBy(m => m.Time);
        if (mark is { Kind: MarkKind.Hold or MarkKind.Choice })
        {
            Time = mark.Time;
            Playing = false;
        }
        else if (mark is { Kind: MarkKind.Jump, Target: { } scene })
        {
            MoveTo(mark.Time, Start(scene) + (target - mark.Time), target);
        }
        else if (mark is { Kind: MarkKind.Loop, LoopStart: { } start } && mark != _released)
        {
            Time = start + (target - mark.Time) % (mark.Time - start);
            Drift += target - Time;
            Wrapped?.Invoke(start);
        }
        else
        {
            if (mark is not null) _released = null;
            Time = Math.Min(target, Timeline.Duration);
            Playing = Time < Timeline.Duration;
        }
    }

    /// <summary>
    /// The input of the presenter. In a loop, it lets the playback continue after the loop. If not, it starts or
    /// stops the playback. At the end of the timeline, the playback starts again from zero.
    /// </summary>
    public void TogglePlay()
    {
        if (Looping)
        {
            _released = Loop;
            return;
        }
        if (!Playing && Time >= Timeline.Duration)
        {
            Time = 0;
            Jumped?.Invoke();
        }
        Playing = !Playing && Timeline.Duration > 0;
    }

    /// <summary>
    /// The input of the presenter in a presentation. In a loop, it lets the playback continue after the loop. If the
    /// playback does not move, it starts the playback. While the playback moves outside a loop, and at a choice mark,
    /// it does nothing.
    /// </summary>
    public void Continue()
    {
        if (Looping) _released = Loop;
        else if (!Playing && Choice is null && Time < Timeline.Duration) Playing = true;
    }

    /// <summary>
    /// The key of the presenter at a choice mark. If the mark has the key, the playback goes to the scene of the key
    /// and returns true. If not, nothing changes.
    /// </summary>
    public bool Choose(string key)
    {
        if (Choice?.Choices is not { } choices || !choices.TryGetValue(key.ToLowerInvariant(), out var scene)) return false;
        MoveTo(Time, Start(scene), Time);
        Playing = true;
        return true;
    }

    private double Start(string scene) => Timeline.Scenes.First(s => s.Name == scene).Start;

    /// <summary>Goes to a different time with no stop of the elapsed clock.</summary>
    /// <param name="from">The time of the mark that the playback leaves.</param>
    /// <param name="to">The new time.</param>
    /// <param name="elapsedTime">The time that the playback had if it did not leave.</param>
    private void MoveTo(double from, double to, double elapsedTime)
    {
        Time = Math.Min(to, Timeline.Duration);
        Drift += elapsedTime - Time;
        _released = null;
        Moved?.Invoke(from, Time);
    }

    /// <summary>Goes back to the nearest earlier place where a presenter can wait: a mark, a loop start or a scene start.</summary>
    public void Back()
    {
        var places = Timeline.Marks
            .Select(m => m.Kind switch
            {
                MarkKind.Hold or MarkKind.Choice => m.Time,
                MarkKind.Loop => m.LoopStart ?? 0,
                _ => 0,
            })
            .Concat(Timeline.Scenes.Select(s => s.Start));
        Seek(places.Where(t => t < Time).DefaultIfEmpty(0).Max());
    }

    /// <summary>Stops the playback and moves the time position by a number of frames.</summary>
    public void Step(int frames) => Seek(Math.Round(Time * Timeline.Fps + frames) / Timeline.Fps);

    /// <summary>Stops the playback and moves to the start of the next scene or of the earlier scene.</summary>
    public void StepScene(int direction)
    {
        var starts = Timeline.Scenes.Select(s => s.Start);
        var target = direction > 0
            ? starts.Where(t => t > Time).Select(t => (double?)t).Min() ?? Timeline.Duration
            : starts.Where(t => t < Time).Select(t => (double?)t).Max() ?? 0;
        Seek(target);
    }

    /// <summary>Moves to the start of a scene, by the index of the scene. The playback starts there if play is true.</summary>
    public void GoToScene(int scene, bool play)
    {
        if (scene < 0 || scene >= Timeline.Scenes.Count) return;
        Seek(Timeline.Scenes[scene].Start);
        Playing = play && Time < Timeline.Duration;
    }

    public void Seek(double time)
    {
        Playing = false;
        _released = null;
        Time = Math.Clamp(time, 0, Timeline.Duration);
        Jumped?.Invoke();
    }
}
