namespace Limelight.Core;

/// <summary>
/// The state of a preview: the timeline from the last good run of the script, the time position, and the playback
/// state. It has no window, thus a test can control it directly.
/// </summary>
public sealed class PreviewSession
{
    private static readonly Timeline Empty = new(1280, 720, 30, "#000000", [], []);

    private readonly Func<string> _readScript;
    private readonly string? _baseDirectory;

    public PreviewSession(Func<string> readScript, string? baseDirectory = null)
    {
        _readScript = readScript;
        _baseDirectory = baseDirectory;
        Timeline = Empty;
        Reload();
    }

    /// <summary>The timeline from the last run of the script that had no error.</summary>
    public Timeline Timeline { get; private set; }

    /// <summary>The error from the last run of the script, or null if that run had no error.</summary>
    public string? Error { get; private set; }

    public double Time { get; private set; }

    public bool Playing { get; private set; }

    /// <summary>True when the time position is on a hold mark and the playback does not move.</summary>
    public bool Holding => !Playing && Timeline.Marks.Any(m => m.Kind == MarkKind.Hold && m.Time == Time);

    public Scene? Scene => Timeline.SceneAt(Time);

    /// <summary>
    /// Runs the script again. The time position stays the same. If the script has an error, the session keeps the
    /// earlier timeline and returns false.
    /// </summary>
    public bool Reload()
    {
        try
        {
            Timeline = ScriptHost.Record(_readScript(), _baseDirectory);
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
        return Error is null;
    }

    /// <summary>Moves the time position forward if the playback is on. The playback stops at a hold mark and at the end.</summary>
    public void Advance(double seconds)
    {
        if (!Playing) return;
        var target = Time + seconds;
        var hold = Timeline.Marks
            .Where(m => m.Kind == MarkKind.Hold && m.Time > Time && m.Time <= target)
            .Select(m => (double?)m.Time)
            .Min();
        if (hold is { } stop)
        {
            Time = stop;
            Playing = false;
        }
        else if (target >= Timeline.Duration)
        {
            Time = Timeline.Duration;
            Playing = false;
        }
        else
        {
            Time = target;
        }
    }

    /// <summary>Starts or stops the playback. At the end of the timeline, the playback starts again from zero.</summary>
    public void TogglePlay()
    {
        if (!Playing && Time >= Timeline.Duration) Time = 0;
        Playing = !Playing && Timeline.Duration > 0;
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
        Time = Math.Clamp(time, 0, Timeline.Duration);
    }
}
