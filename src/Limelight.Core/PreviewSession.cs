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
    private Dictionary<string, double> _state = [];
    // The state marks whose changes the playback did, or went past with no playback.
    // Two marks with the same values are two marks, thus the set compares the objects and not their values.
    private readonly HashSet<Mark> _done = new(ReferenceEqualityComparer.Instance);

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
    /// True to go to a hold mark or a choice mark as soon as the picture is still before it. The window sets this.
    /// The wait before such a mark is for a viewer of the MP4, and a presenter does not wait for it.
    /// </summary>
    public bool SkipStill { get; set; }

    /// <summary>
    /// The values of the state variables now. Each change makes a new object, thus a reader can keep an object as
    /// the values of one moment.
    /// </summary>
    public IReadOnlyDictionary<string, double> State => _state;

    /// <summary>
    /// The time that the playback spent at marks: the time at hold marks, and the time of each completed loop. The
    /// time plus the drift is the elapsed clock, which ambient nodes and audio clips follow.
    /// </summary>
    public double Drift { get; private set; }

    public bool Playing { get; private set; }

    private double _heldAt = -1, _held;

    /// <summary>
    /// The mark at which the playback waits now, and the seconds since that wait started. Null while the playback
    /// does not wait. The renderer shows the wait loop of a character from it.
    /// </summary>
    public (double Mark, double Held)? Wait => !Playing && (Holding || Choice is not null) ? (Time, _heldAt == Time ? _held : 0) : null;

    /// <summary>
    /// True while the thumbnail shows in place of the frame. The time does not move then. The input that continues
    /// the presentation removes the thumbnail and starts the playback.
    /// </summary>
    public bool Poster => _poster && Timeline.Thumbnail is not null;

    private bool _poster;

    /// <summary>Shows the thumbnail before the first scene. A presentation with no thumbnail does not change.</summary>
    public void ShowThumbnail()
    {
        if (Timeline.Thumbnail is null) return;
        _poster = true;
        Playing = false;
    }

    /// <summary>Shows the thumbnail, or removes it. The time position stays, and the playback stops.</summary>
    public void ToggleThumbnail()
    {
        if (Poster) _poster = false;
        else ShowThumbnail();
    }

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
            ResetState();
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
    /// Runs the script again for a presentation that grows while a person looks at it. The viewer stays in the
    /// same scene, which the session finds by its name, at the same time from the start of that scene. A viewer
    /// after the last scene stays at that time, which is the start of a new scene. The state variables keep their values, and the
    /// playback continues if it was on. If the script has an error, nothing changes and the result is false.
    /// </summary>
    public bool Extend()
    {
        Timeline next;
        var imports = new List<string>();
        try
        {
            next = _load(imports);
        }
        catch (ScriptException e)
        {
            Error = e.Message;
            return false;
        }
        catch (IOException e)
        {
            Error = $"Limelight cannot read the script: {e.Message}";
            return false;
        }

        // At a wait at the end of a scene, the time is also the start of the scene that follows. The viewer is
        // then in the scene that ends.
        var waits = Timeline.Marks.Any(m => m.Kind is MarkKind.Hold or MarkKind.Choice && m.Time == Time);
        var scene = Timeline.Scenes.FirstOrDefault(s => Time >= s.Start && (Time < s.End || (Time == s.End && waits)));
        var offset = scene is null ? 0 : Time - scene.Start;
        var values = _state;

        (Timeline, Imports, Error) = (next, imports, null);
        if (scene is not null && Timeline.Scenes.FirstOrDefault(s => s.Name == scene.Name) is { } same) Time = Math.Min(same.Start + offset, same.End);
        else Time = Math.Min(Time, Timeline.Duration);
        _state = Timeline.State.ToDictionary(pair => pair.Key, pair => values.GetValueOrDefault(pair.Key, pair.Value));
        _released = null;
        Playing = Playing && Time < Timeline.Duration;
        SkipStates();
        Jumped?.Invoke();
        return true;
    }

    /// <summary>
    /// Moves the time position forward if the playback is on. The playback stops at a hold mark and at the end. At a
    /// loop mark, the playback goes back to the loop start unless the input came.
    /// </summary>
    public void Advance(double seconds)
    {
        if (Poster) return;
        if (!Playing)
        {
            if (Holding || Choice is not null)
            {
                Drift += seconds;
                // The wait starts again when the playback comes to a different mark, or comes back to this one.
                if (_heldAt != Time) (_heldAt, _held) = (Time, 0);
                _held += seconds;
            }
            return;
        }

        var target = Time + seconds;
        // The next mark that can stop the playback or move it. A jump whose condition does not pass is not such a mark.
        Mark? mark;
        var passed = new HashSet<Mark>(ReferenceEqualityComparer.Instance);
        // A jump that the script made after a wait at the same time is the next mark when the playback leaves the wait.
        var marks = Timeline.Marks;
        var wait = -1;
        for (var i = 0; i < marks.Count && wait < 0; i++)
            if (marks[i].Kind is MarkKind.Hold or MarkKind.Choice && marks[i].Time == Time) wait = i;
        var afterWait = wait < 0 ? [] : marks.Skip(wait + 1).Where(m => m.Kind == MarkKind.Jump && m.Time == Time).ToHashSet(ReferenceEqualityComparer.Instance);
        while (true)
        {
            mark = marks.Where(m => m.Kind != MarkKind.State && (m.Time > Time || afterWait.Contains(m)) && m.Time <= target && !passed.Contains(m)).MinBy(m => m.Time);
            if (mark is not { Kind: MarkKind.Jump, Condition: { } condition }) break;
            // The condition reads the state at the mark, thus the changes before the mark come first.
            ApplyStates(mark.Time, mark);
            if (condition.All(test => test.Passes(_state.GetValueOrDefault(test.Name)))) break;
            passed.Add(mark);
        }

        // With no mark in this step, the playback goes to the next hold mark or choice mark now if the picture does
        // not change before it. The elapsed clock does not jump, thus the audio continues with no break.
        if (mark is null && SkipStill && marks.Where(m => m.Kind != MarkKind.State && m.Time > Time).MinBy(m => m.Time) is { Kind: MarkKind.Hold or MarkKind.Choice } ahead
            && Loop is null && target >= Timeline.StillTime(ahead))
        {
            ApplyStates(ahead.Time, ahead);
            Drift += target - ahead.Time;
            Time = ahead.Time;
            Playing = false;
            return;
        }

        if (mark is { Kind: MarkKind.Hold or MarkKind.Choice })
        {
            ApplyStates(mark.Time, mark);
            Time = mark.Time;
            Playing = false;
        }
        else if (mark is { Kind: MarkKind.Jump, Target: { } scene })
        {
            ApplyStates(mark.Time, mark);
            MoveTo(mark.Time, Start(scene) + (target - mark.Time), target);
        }
        else if (mark is { Kind: MarkKind.Loop, LoopStart: { } start } && mark != _released)
        {
            ApplyStates(mark.Time, mark);
            Time = start + (target - mark.Time) % (mark.Time - start);
            Drift += target - Time;
            // The state marks in the loop do their changes again in each turn of the loop.
            _done.RemoveWhere(m => m.Time >= start);
            Wrapped?.Invoke(start);
        }
        else
        {
            if (mark is not null) _released = null;
            Time = Math.Min(target, Timeline.Duration);
            ApplyStates(Time, null);
            Playing = Time < Timeline.Duration;
        }
    }

    /// <summary>
    /// The input of the presenter. In a loop, it lets the playback continue after the loop. If not, it starts or
    /// stops the playback. At the end of the timeline, the playback starts again from zero.
    /// </summary>
    public void TogglePlay()
    {
        _poster = false;
        if (Looping)
        {
            _released = Loop;
            return;
        }
        if (!Playing && Time >= Timeline.Duration)
        {
            Time = 0;
            ResetState();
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
        _poster = false;
        _heldAt = -1;
        if (Looping) _released = Loop;
        else if (!Playing && Choice is null && Time < Timeline.Duration) Playing = true;
    }

    /// <summary>
    /// The key of the presenter at a choice mark. If the mark has the key, the playback goes to the scene of the key
    /// and returns true. If not, nothing changes.
    /// </summary>
    public bool Choose(string key)
    {
        // A presenter who knows the answer presses the key before the playback is at the choice mark. If that mark
        // is the next mark of the scene and has the key, the playback goes to the mark immediately.
        if (Playing && Choice is null && NextChoice() is { } ahead && ahead.Choices!.ContainsKey(key.ToLowerInvariant()))
        {
            ApplyStates(ahead.Time, ahead);
            // The elapsed clock does not jump, thus the audio and the ambient nodes continue with no break.
            Drift -= ahead.Time - Time;
            Time = ahead.Time;
            Playing = false;
        }
        if (Choice is not { Choices: { } choices } choice || !choices.TryGetValue(key.ToLowerInvariant(), out var scene)) return false;
        if (choice.ChoiceChanges is { } all && all.TryGetValue(key.ToLowerInvariant(), out var changes)) Change(changes);
        MoveTo(Time, Start(scene), Time);
        Playing = true;
        return true;
    }

    /// <summary>The choice mark that the playback comes to next in the current scene, if no other mark is before it.</summary>
    private Mark? NextChoice()
    {
        var end = Timeline.SceneAt(Time)?.End ?? Timeline.Duration;
        var next = Timeline.Marks.Where(m => m.Kind != MarkKind.State && m.Time > Time && m.Time <= end).MinBy(m => m.Time);
        return next is { Kind: MarkKind.Choice } && Loop is null ? next : null;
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
        SkipStates();
        Moved?.Invoke(from, Time);
    }

    /// <summary>Goes back to the nearest earlier place where a presenter can wait: a mark, a loop start or a scene start.</summary>
    public void Back()
    {
        // Nothing is before the thumbnail.
        if (Poster) return;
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
        _poster = false;
        Playing = false;
        _released = null;
        Time = Math.Clamp(time, 0, Timeline.Duration);
        SkipStates();
        Jumped?.Invoke();
    }

    /// <summary>Gives each state variable its start value.</summary>
    private void ResetState()
    {
        _state = new Dictionary<string, double>(Timeline.State);
        _done.Clear();
        SkipStates();
    }

    /// <summary>
    /// After a move of the time position with no playback, the state marks before the position do not do their
    /// changes, and the state marks at the position and after it do them when the playback passes them.
    /// </summary>
    private void SkipStates()
    {
        _done.Clear();
        foreach (var mark in Timeline.Marks.Where(m => m.Kind == MarkKind.State && (m.Time < Time || (m.Time == Time && m.AtEnd)))) _done.Add(mark);
    }

    /// <summary>
    /// Does the changes of the state marks that the playback passed. A state mark at the time of a mark that stops
    /// the playback does its changes before the stop only if the script made it before that mark.
    /// </summary>
    private void ApplyStates(double time, Mark? stop)
    {
        var marks = Timeline.Marks;
        var limit = marks.Count;
        for (var i = 0; stop is not null && i < marks.Count; i++)
            if (ReferenceEquals(marks[i], stop)) limit = i;
        for (var i = 0; i < marks.Count; i++)
        {
            var mark = marks[i];
            if (mark.Kind != MarkKind.State || mark.Changes is null || _done.Contains(mark)) continue;
            if (mark.Time < time || (mark.Time == time && i < limit))
            {
                _done.Add(mark);
                Change(mark.Changes);
            }
        }
    }

    private void Change(IReadOnlyList<StateChange> changes)
    {
        var next = new Dictionary<string, double>(_state);
        foreach (var change in changes) next[change.Name] = change.Apply(next.GetValueOrDefault(change.Name));
        _state = next;
    }
}
