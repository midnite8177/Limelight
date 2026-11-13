using Limelight.Core;

namespace Limelight.Tests;

public class ChoiceTests(MediaFolder media) : IClassFixture<MediaFolder>, IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-choice").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // menu: 0 to 2, with the choice at 1. details: 2 to 4. summary: 4 to 6. end: 6 to 7.
    private const string Deck = """
        presentation({ width: 64, height: 32, fps: 10 });
        scene("menu", s => { s.wait(1); s.choice({ 1: "details", 2: "summary", Q: "end" }); s.wait(1); });
        scene("details", s => { s.wait(2); s.goTo("menu"); });
        scene("summary", s => { s.wait(2); s.goTo("menu"); });
        scene("end", s => { s.wait(1); });
        """;

    private static PreviewSession AtChoice()
    {
        var session = new PreviewSession(() => Deck);
        session.Continue();
        session.Advance(1.5);
        return session;
    }

    [Fact]
    public void Choice_and_goTo_record_marks()
    {
        var timeline = ScriptHost.Record(Deck);

        var choice = timeline.Marks[0];
        Assert.Equal((MarkKind.Choice, 1.0), (choice.Kind, choice.Time));
        Assert.Equal("details", choice.Choices!["1"]);
        Assert.Equal("end", choice.Choices["q"]);
        Assert.Equal([(MarkKind.Jump, 4.0, "menu"), (MarkKind.Jump, 6.0, "menu")],
            timeline.Marks.Skip(1).Select(m => (m.Kind, m.Time, m.Target!)));
    }

    [Theory]
    [InlineData("s.choice({ 1: 'nowhere' }); s.wait(1);", "nowhere")]
    [InlineData("s.wait(1); s.goTo('nowhere');", "nowhere")]
    [InlineData("s.choice({ space: 'one' }); s.wait(1);", "space")]
    [InlineData("s.choice({}); s.wait(1);", "one key")]
    public void A_choice_error_names_its_cause(string body, string expected)
    {
        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record("scene('one', s => { " + body + " });"));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void The_playback_stops_at_a_choice_mark_and_the_elapsed_clock_continues()
    {
        var session = AtChoice();

        Assert.Equal(1, session.Time);
        Assert.NotNull(session.Choice);
        Assert.True(session.Presenting);

        session.Advance(2);
        Assert.Equal(1, session.Time);
        Assert.Equal(2, session.Drift, 6);
    }

    [Fact]
    public void A_key_of_the_choice_goes_to_its_scene_and_starts_the_playback()
    {
        var session = AtChoice();
        var moves = new List<(double, double)>();
        session.Moved += (from, to) => moves.Add((from, to));

        Assert.True(session.Choose("2"));

        Assert.Equal("summary", session.Scene!.Name);
        Assert.Equal(4, session.Time);
        Assert.True(session.Playing);
        Assert.Equal([(1.0, 4.0)], moves);
    }

    [Fact]
    public void A_key_that_the_choice_does_not_have_and_the_continue_input_do_nothing()
    {
        var session = AtChoice();

        Assert.False(session.Choose("9"));
        session.Continue();

        Assert.Equal(1, session.Time);
        Assert.False(session.Playing);
    }

    [Fact]
    public void A_key_does_nothing_when_the_scene_has_no_choice_mark_with_that_key_ahead()
    {
        var session = new PreviewSession(() => Deck);
        session.Continue();
        session.Advance(0.5);

        // The choice mark ahead does not have this key.
        Assert.False(session.Choose("9"));
        Assert.Equal(0.5, session.Time, 6);

        // The scene of the details has no choice mark.
        session.Advance(1);
        Assert.True(session.Choose("1"));
        session.Advance(0.5);
        Assert.False(session.Choose("1"));
        Assert.Equal("details", session.Scene!.Name);
    }

    [Fact]
    public void A_key_is_valid_in_upper_case_and_in_lower_case()
    {
        var session = AtChoice();

        Assert.True(session.Choose("Q"));
        Assert.Equal("end", session.Scene!.Name);
    }

    [Fact]
    public void A_jump_mark_sends_the_playback_to_its_scene_and_the_playback_stops_at_the_choice_again()
    {
        var session = AtChoice();
        session.Choose("1");

        session.Advance(1.5);
        Assert.Equal(3.5, session.Time, 6);
        session.Advance(1);
        Assert.Equal("menu", session.Scene!.Name);
        Assert.Equal(0.5, session.Time, 6);
        Assert.True(session.Playing);

        session.Advance(1);
        Assert.NotNull(session.Choice);
    }

    [Fact]
    public void The_elapsed_clock_has_no_step_at_a_choice_or_at_a_jump()
    {
        var session = AtChoice();
        var before = session.Time + session.Drift;

        session.Choose("1");
        Assert.Equal(before, session.Time + session.Drift, 6);

        session.Advance(1.5);
        session.Advance(1);
        Assert.Equal(before + 2.5, session.Time + session.Drift, 6);
    }

    [Fact]
    public void Back_goes_to_the_choice_mark()
    {
        var session = AtChoice();
        session.Choose("2");
        session.Advance(0.5);

        session.Back();
        Assert.Equal(4, session.Time);
        session.Back();
        Assert.Equal(2, session.Time);
        session.Back();
        Assert.Equal(1, session.Time);
        Assert.NotNull(session.Choice);
    }

    [Fact]
    public void A_choice_mark_at_the_end_of_a_scene_shows_the_last_frame_of_that_scene()
    {
        var session = new PreviewSession(() => """
            presentation({ width: 64, height: 32, fps: 10 });
            scene("menu", s => { s.wait(1); s.choice({ 1: "topic" }); });
            scene("topic", s => { s.wait(1); s.goTo("menu"); });
            """);

        session.Continue();
        session.Advance(1.5);

        Assert.Equal(1, session.Time);
        Assert.Equal("menu", session.Scene!.Name);
        Assert.Equal(0.9, session.FrameTime, 6);

        session.Choose("1");
        Assert.Equal("topic", session.Scene!.Name);
        Assert.Equal(1, session.FrameTime, 6);
    }

    private static double Level(AudioMixer mixer, double elapsed, double drift)
    {
        var samples = new short[AudioMix.SampleRate / 10 * AudioMix.Channels];
        mixer.Mix(elapsed, drift, samples);
        double sum = 0;
        foreach (var sample in samples) sum += (double)sample * sample;
        return Math.Sqrt(sum / samples.Length);
    }

    [Fact]
    public void A_clip_that_sounds_before_and_after_a_jump_continues_with_no_break()
    {
        // beep.wav is a tone for 0.5 seconds, then silence for 0.5 seconds. The clip plays it again and again.
        var timeline = ScriptHost.Record("""
            presentation({ width: 64, height: 32, fps: 10 });
            scene('one', s => { s.audio('beep.wav', { loop: true }); s.wait(10); });
            """, media.Path);
        var mixer = new AudioMixer(timeline);

        // The playback goes from 2.2 seconds to 6.7 seconds, thus the drift becomes -4.5 seconds.
        mixer.Jump(2.2, 6.7, -4.5);

        // The elapsed clock is at 2.2 seconds. The clip continues from 2.2 seconds: a tone to 2.5, then silence.
        Assert.True(Level(mixer, 2.25, -4.5) > 1500);
        Assert.True(Level(mixer, 2.6, -4.5) < 30);
    }

    [Fact]
    public void A_clip_that_does_not_sound_before_a_jump_starts_at_its_place_on_the_timeline()
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 64, height: 32, fps: 10 });
            scene('one', s => { s.wait(5); s.audio('beep.wav', { loop: true }); s.wait(5); });
            """, media.Path);
        var mixer = new AudioMixer(timeline);

        // The playback goes from 2 seconds to 5.6 seconds, where the clip is 0.6 seconds old and silent.
        mixer.Jump(2, 5.6, -3.6);

        Assert.True(Level(mixer, 2.05, -3.6) < 30);
        Assert.True(Level(mixer, 2.45, -3.6) > 1500);
    }

    [Fact]
    public void A_bundle_keeps_the_choice_marks_and_the_jump_marks()
    {
        Bundle.Write(ScriptHost.Record(Deck), _folder);
        var bundle = Bundle.Read(_folder);

        Assert.Equal("summary", bundle.Marks[0].Choices!["2"]);
        Assert.Equal((MarkKind.Jump, "menu"), (bundle.Marks[1].Kind, bundle.Marks[1].Target));
    }

    [Fact]
    public void The_manifest_gives_the_keys_of_a_choice_and_the_target_of_a_jump()
    {
        var json = Manifest.ToJson(ScriptHost.Record(Deck));

        Assert.Contains("{\"kind\":\"choice\",\"time\":1,\"choices\":{\"1\":\"details\",\"2\":\"summary\",\"q\":\"end\"}}", json);
        Assert.Contains("{\"kind\":\"jump\",\"time\":4,\"target\":\"menu\"}", json);
    }
}
