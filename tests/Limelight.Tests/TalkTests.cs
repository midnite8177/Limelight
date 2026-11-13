using System.Diagnostics;
using Limelight.Core;

namespace Limelight.Tests;

public class TalkTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-talk").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Deck = """
        presentation({ width: 400, height: 200, fps: 10 });
        scene("one", s => { s.text("One", { x: 200, y: 100 }); s.wait(1); s.waitForInput(); s.wait(1); });
        scene("two", s => { s.text("Two", { x: 200, y: 100 }); s.wait(1); s.choice({ a: "one", b: "three" }); });
        scene("three", s => { s.text("Three", { x: 200, y: 100 }); s.wait(2); });
        """;

    private static TalkRecording Recording(double duration, params TalkEvent[] events) => new() { Duration = duration, Events = [.. events] };

    private static string Run(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, errors.Result);
        return text;
    }

    [Fact]
    public void The_frames_of_a_talk_wait_at_a_mark_until_the_action_of_the_presenter()
    {
        var timeline = ScriptHost.Record(Deck);

        var frames = Talk.Frames(timeline, Recording(6, new(0, "continue"), new(3, "continue")));

        Assert.Equal(60, frames.Count);
        // The picture is still from the start of the scene, thus the playback is at the hold mark immediately.
        Assert.Equal(1.0, frames[5].Time, 6);
        // The playback waits at the hold mark at 1 second, and the drift counts the time of the wait.
        Assert.Equal(1.0, frames[20].Time);
        Assert.InRange(frames[20].Drift, 0.85, 1.05);
        // After the action at 3 seconds, the playback continues, and the drift stays.
        Assert.InRange(frames[35].Time, 1.4, 1.6);
        Assert.InRange(frames[35].Drift, 1.85, 2.05);
    }

    [Fact]
    public void A_choice_a_move_to_a_scene_a_step_back_and_a_pause_have_the_same_effect_as_in_the_live_player()
    {
        var timeline = ScriptHost.Record(Deck);

        var frames = Talk.Frames(timeline, Recording(12,
            new(0, "continue"), new(1.5, "continue"), new(4, "choose", "b"), new(5, "pause"), new(6, "continue"), new(8, "scene", "0"), new(9, "back")));

        Assert.Equal("two", timeline.SceneAt(frames[39].Time)?.Name);
        Assert.Equal("three", timeline.SceneAt(frames[45].Time)?.Name);
        Assert.Equal(frames[51].Time, frames[59].Time);
        Assert.True(frames[65].Time > frames[59].Time);
        Assert.Equal("one", timeline.SceneAt(frames[85].Time)?.Name);
        Assert.Equal(0, frames[95].Time);
    }

    [Fact]
    public void An_action_with_no_effect_is_not_an_action()
    {
        var session = new PreviewSession(() => ScriptHost.Record(Deck));

        Assert.False(Talk.Apply(session, "choose", "a"));
        Assert.False(Talk.Apply(session, "scene", "7"));
        Assert.False(Talk.Apply(session, "fly"));
        Assert.True(Talk.Apply(session, "continue"));
        Assert.True(session.Playing);
    }

    [Fact]
    public void The_record_of_a_talk_goes_to_a_file_and_comes_back()
    {
        var file = Path.Combine(_folder, "deck.talk.json");
        var recording = Recording(6.5, new(0, "continue"), new(3.25, "choose", "b"));
        recording.Microphone = "deck.talk.wav";

        recording.Save(file);
        var read = TalkRecording.Load(file);

        Assert.Equal((6.5, "deck.talk.wav"), (read.Duration, read.Microphone));
        Assert.Equal(recording.Events, read.Events);
        Assert.Contains("is not the record of a talk", Assert.Throws<ScriptException>(() => { File.WriteAllText(file, "null"); TalkRecording.Load(file); }).Message);
    }

    [Fact]
    public void The_audio_of_a_talk_continues_while_the_playback_waits_at_a_mark()
    {
        Run("ffmpeg", "-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=440:duration=4", Path.Combine(_folder, "tone.wav"));
        var timeline = ScriptHost.Record("""
            presentation({ width: 400, height: 200, fps: 10 });
            scene("one", s => { s.audio("tone.wav"); s.wait(1); s.waitForInput(); s.wait(1); });
            """, _folder);

        var pcm = Talk.Audio(timeline, Recording(5, new(0, "continue"), new(3, "continue")));

        Assert.Equal(5 * AudioMix.SampleRate * AudioMix.Channels * 2, pcm.Length);
        double Level(double from, double to)
        {
            double sum = 0;
            int first = (int)(from * AudioMix.SampleRate) * 4, last = (int)(to * AudioMix.SampleRate) * 4;
            for (var i = first; i < last; i += 2) sum += Math.Pow(BitConverter.ToInt16(pcm, i), 2);
            return Math.Sqrt(sum / ((last - first) / 2));
        }
        // The tone of 4 seconds sounds through the wait from 1 to 3 seconds, and it stops at 4 seconds.
        Assert.True(Level(1.5, 2.5) > 1000);
        Assert.True(Level(4.3, 4.9) < 30);
    }

    [Fact]
    public void The_render_of_a_talk_has_the_length_of_the_talk_and_the_voice_of_the_presenter()
    {
        string script = Path.Combine(_folder, "deck.js"), talk = Path.Combine(_folder, "deck.talk.json"), video = Path.Combine(_folder, "talk.mp4");
        File.WriteAllText(script, Deck);
        Run("ffmpeg", "-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=440:duration=4.4", "-ac", "1", Path.Combine(_folder, "deck.talk.wav"));
        var recording = Recording(4, new(0, "continue"), new(2.5, "continue"));
        recording.Microphone = "deck.talk.wav";
        recording.Save(talk);
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["render", script, "--talk", talk, "-o", video], output, new StringWriter()));

        Assert.Contains("the talk of 4 seconds with 2 actions", output.ToString());
        var streams = Run("ffprobe", "-v", "error", "-show_entries", "stream=codec_type,nb_frames:format=duration", "-of", "csv=p=0", video).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("video,40", streams[0]);
        Assert.StartsWith("audio,", streams[1]);
        Assert.Equal(4, double.Parse(streams[2], System.Globalization.CultureInfo.InvariantCulture), 1);
    }

    [Fact]
    public void A_talk_with_a_voice_file_that_does_not_exist_is_an_error()
    {
        string script = Path.Combine(_folder, "deck.js"), talk = Path.Combine(_folder, "deck.talk.json");
        File.WriteAllText(script, Deck);
        var recording = Recording(2, new TalkEvent(0, "continue"));
        recording.Microphone = "none.wav";
        recording.Save(talk);
        var error = new StringWriter();

        Assert.Equal(1, Cli.Run(["render", script, "--talk", talk], new StringWriter(), error));

        Assert.Contains("none.wav\" of the talk does not exist", error.ToString());
    }
}
