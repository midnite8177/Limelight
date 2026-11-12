namespace Limelight.Core;

/// <summary>
/// The state of a preview: the timeline from the last good run of the script, the time position, and the playback
/// state. It has no window, thus a test can control it directly.
/// </summary>
public sealed class PreviewSession
{
    private static readonly Timeline Empty = new(1280, 720, 30, "#000000", [], []);

    private readonly Func<Timeline> _load;
    private Mark? _released;

    /// <summary>Makes a session for a script. Each reload runs the script again.</summary>
    public PreviewSession(Func<string> readScript, string? baseDirectory = null)
        : this(() => ScriptHost.Record(readScript(), baseDirectory))
    {
    }

    /// <summary>Makes a session for a timeline from a different origin, for example a bundle.</summary>
    public PreviewSession(Func<Timeline> load)
    {
        _load = load;
        Timeline = Empty;
        Reload();
    }

    /// <summary>The timeline from the last run of the script that had no error.</summary>
    public Timeline Timeline { get; private set; }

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

    /// <summary>True when the presentation shows to an audience: the playback moves, or it waits at a hold mark.</summary>
    public bool Presenting => Playing || Holding;

    public Scene? Scene => Timeline.SceneAt(Time);

    /// <summary>Occurs when the time position moves to a different place, other than by playback.</summary>
    public event Action? Jumped;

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
            Timeline = _load();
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
            if (Holding) Drift += seconds;
            return;
        }

        var target = Time + seconds;
        var mark = Timeline.Marks.Where(m => m.Time > Time && m.Time <= target).MinBy(m => m.Time);
        if (mark is { Kind: MarkKind.Hold })
        {
            Time = mark.Time;
            Playing = false;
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
    /// playback does not move, it starts the playback. While the playback moves outside a loop, it does nothing.
    /// </summary>
    public void Continue()
    {
        if (Looping) _released = Loop;
        else if (!Playing && Time < Timeline.Duration) Playing = true;
    }

    /// <summary>Goes back to the nearest earlier place where a presenter can wait: a mark, a loop start or a scene start.</summary>
    public void Back()
    {
        var places = Timeline.Marks.SelectMany(m => (double[])[m.LoopStart ?? m.Time, m.Kind == MarkKind.Hold ? m.Time : 0])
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

    public void Seek(double time)
    {
        Playing = false;
        _released = null;
        Time = Math.Clamp(time, 0, Timeline.Duration);
        Jumped?.Invoke();
    }
}
