using System.Runtime.InteropServices;
using System.Text.Json;

namespace Limelight.Core;

/// <summary>One action of the presenter in a live presentation, with its time from the start of the record.</summary>
/// <param name="Action">continue, back, choose, scene, pause or thumbnail.</param>
/// <param name="Argument">The key of a choice, or the index of a scene.</param>
public sealed record TalkEvent(double At, string Action, string Argument = "");

/// <summary>
/// The record of a talk: each action of the presenter with its time, and the file with the voice of the presenter.
/// The record has no pictures. Limelight draws the frames again from the timeline and the actions, thus the MP4 of
/// a talk has the full quality.
/// </summary>
public sealed class TalkRecording
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public int Version { get; set; } = 1;

    /// <summary>The length of the talk in seconds.</summary>
    public double Duration { get; set; }

    public List<TalkEvent> Events { get; set; } = [];

    /// <summary>The name of the audio file with the voice of the presenter, beside the record file. Null if the record has no voice.</summary>
    public string? Microphone { get; set; }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Options));

    public static TalkRecording Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<TalkRecording>(File.ReadAllText(path), Options)
                ?? throw new ScriptException($"\"{path}\" is not the record of a talk.");
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            throw new ScriptException($"Limelight cannot read the record of a talk \"{path}\": {e.Message}", e);
        }
    }
}

/// <summary>Plays the record of a talk again with no window, to make its frames and its audio.</summary>
public static class Talk
{
    /// <summary>
    /// Does one action of the presenter. The live player and the replay use this function, thus an action has the
    /// same effect in the two. Returns false if the action did nothing.
    /// </summary>
    public static bool Apply(PreviewSession session, string action, string argument = "")
    {
        switch (action)
        {
            case "continue":
                session.Continue();
                return true;
            case "back":
                session.Back();
                return true;
            case "thumbnail":
                session.ToggleThumbnail();
                return session.Timeline.Thumbnail is not null;
            case "pause":
                session.Seek(session.Time);
                return true;
            case "choose":
                return session.Choose(argument);
            case "scene" when int.TryParse(argument, out var index) && index >= 0 && index < session.Timeline.Scenes.Count:
                session.GoToScene(index, play: true);
                return true;
            default:
                return false;
        }
    }

    /// <summary>The time of the timeline and the drift for each frame of the talk.</summary>
    public static IReadOnlyList<(double Time, double Drift)> Frames(Timeline timeline, TalkRecording recording) =>
        [.. Replay(timeline, recording, null).Select(f => (f.Time, f.Drift))];

    /// <summary>The values of the state variables for each frame of the talk.</summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, double>> States(Timeline timeline, TalkRecording recording) =>
        [.. Replay(timeline, recording, null).Select(f => f.State)];

    /// <summary>For each frame of the talk, the mark at which the playback waits and the seconds of that wait, or null.</summary>
    public static IReadOnlyList<(double Mark, double Held)?> Waits(Timeline timeline, TalkRecording recording) =>
        [.. Replay(timeline, recording, null).Select(f => f.Wait)];

    /// <summary>For each frame of the talk, true if the frame shows the thumbnail.</summary>
    public static IReadOnlyList<bool> Posters(Timeline timeline, TalkRecording recording) =>
        [.. Replay(timeline, recording, null).Select(f => f.Poster)];

    /// <summary>
    /// The audio of the presentation in the talk: signed 16 bits, little endian, stereo, at the sample rate of the
    /// mix. The audio clips follow the actions of the presenter, as they did in the live player.
    /// </summary>
    public static byte[] Audio(Timeline timeline, TalkRecording recording)
    {
        if (timeline.Audio.Count == 0) return [];
        var samples = new List<short>();
        foreach (var _ in Replay(timeline, recording, samples)) { }
        return MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(samples)).ToArray();
    }

    /// <summary>Moves a session through the talk in steps of one frame, and gives the state of each frame.</summary>
    private static IEnumerable<(double Time, double Drift, IReadOnlyDictionary<string, double> State, bool Poster, (double Mark, double Held)? Wait)> Replay(Timeline timeline, TalkRecording recording, List<short>? audio)
    {
        // The live player goes to a mark as soon as the picture is still, and the replay must do the same.
        var session = new PreviewSession(() => timeline) { SkipStill = true };
        var mixer = audio is null ? null : new AudioMixer(timeline);
        if (mixer is not null)
        {
            mixer.Seek(0);
            session.Jumped += () => mixer.Seek(session.Drift);
            session.Wrapped += loopStart => mixer.Wrap(loopStart, session.Drift);
            session.Moved += (from, to) => mixer.Jump(from, to, session.Drift);
        }

        var events = recording.Events.OrderBy(e => e.At).ToArray();
        var next = 0;
        var frames = (int)Math.Ceiling(recording.Duration * timeline.Fps - 1e-6);
        var step = 1.0 / timeline.Fps;
        for (var frame = 0; frame < frames; frame++)
        {
            // The number of samples of a frame is not a whole number at each frame rate, thus it comes from the sample positions.
            var chunk = new short[((int)Math.Round((frame + 1) * step * AudioMix.SampleRate) - (int)Math.Round(frame * step * AudioMix.SampleRate)) * AudioMix.Channels];
            var at = frame * step;
            while (next < events.Length && events[next].At <= at + 1e-9)
            {
                Apply(session, events[next].Action, events[next].Argument);
                next++;
            }
            yield return (session.FrameTime, session.Drift, session.State, session.Poster, session.Wait);

            if (mixer is not null && audio is not null)
            {
                // The audio sounds only while the presentation presents, as in the live player.
                if (session.Presenting && !session.Poster)
                {
                    mixer.Track(session.Time, session.Drift);
                    mixer.Mix(session.Time + session.Drift, session.Drift, chunk);
                }
                audio.AddRange(chunk);
            }
            session.Advance(step);
        }
    }
}
