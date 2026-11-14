using Limelight.Core;

namespace Limelight.Tests;

public class StateTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-state").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string Examples => Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples");

    private const string Deck = """
        presentation({ width: 400, height: 200, fps: 10, background: "#000000", state: { score: 0, lives: 3 } });
        scene("ask", s => {
          s.text("Score {score}, lives {lives}", { x: 200, y: 100, size: 30 });
          s.wait(1);
          s.choice({ a: { scene: "end", add: { score: 1 } }, b: { scene: "end", set: { lives: 0 }, add: { score: 10 } }, c: "end" });
        });
        scene("end", s => {
          s.wait(1);
          s.addState({ score: 5 });
          s.wait(1);
          s.waitForInput();
          s.goTo("win", { if: { score: { atLeast: 6 }, lives: 3 } });
          s.setState({ score: 0 });
          s.goTo("ask");
        });
        scene("win", s => { s.wait(1); });
        """;

    private static PreviewSession Session(string script = Deck)
    {
        var session = new PreviewSession(() => ScriptHost.Record(script));
        session.Continue();
        return session;
    }

    private static void Play(PreviewSession session, double seconds)
    {
        for (var i = 0; i < (int)Math.Round(seconds * 10); i++) session.Advance(0.1);
    }

    [Fact]
    public void A_presentation_has_state_variables_with_start_values()
    {
        var session = Session();

        Assert.Equal(new Dictionary<string, double> { ["score"] = 0, ["lives"] = 3 }, session.Timeline.State);
        Assert.Equal(session.Timeline.State, session.State);
    }

    [Fact]
    public void A_key_of_a_choice_changes_the_state()
    {
        var session = Session();
        Play(session, 1.5);

        Assert.True(session.Choose("b"));

        Assert.Equal((10.0, 0.0), (session.State["score"], session.State["lives"]));
        Assert.Equal("end", session.Scene?.Name);
    }

    [Fact]
    public void A_key_of_a_choice_works_before_the_playback_is_at_the_choice_mark()
    {
        var session = Session();
        Play(session, 0.4);
        var elapsed = session.Time + session.Drift;

        Assert.False(session.Choose("x"));
        Assert.True(session.Playing);
        Assert.True(session.Choose("a"));

        Assert.Equal(("end", 1.0, true), (session.Scene?.Name, session.State["score"], session.Playing));
        // The elapsed clock did not jump, thus the audio continues with no break.
        Assert.Equal(elapsed, session.Time + session.Drift, 6);
    }

    [Fact]
    public void A_key_of_a_choice_does_not_go_past_a_wait_that_is_before_the_choice_mark()
    {
        var session = Session("""
            presentation({ width: 400, height: 200, fps: 10 });
            scene("ask", s => { s.wait(1); s.waitForInput(); s.wait(1); s.choice({ a: "end" }); });
            scene("end", s => { s.wait(1); });
            """);
        Play(session, 0.4);

        Assert.False(session.Choose("a"));

        Assert.Equal("ask", session.Scene?.Name);
    }

    [Fact]
    public void A_state_mark_changes_the_state_when_the_playback_passes_it()
    {
        var session = Session();
        Play(session, 1.5);
        session.Choose("a");

        Play(session, 0.8);
        Assert.Equal(1, session.State["score"]);
        Play(session, 0.5);
        Assert.Equal(6, session.State["score"]);
    }

    [Fact]
    public void A_jump_with_a_condition_goes_to_its_scene_only_if_each_test_passes()
    {
        var win = Session();
        Play(win, 1.5);
        win.Choose("a");
        Play(win, 2.5);
        win.Continue();
        Play(win, 0.3);

        var again = Session();
        Play(again, 1.5);
        again.Choose("c");
        Play(again, 2.5);
        again.Continue();
        Play(again, 0.3);

        Assert.Equal(("win", 6.0), (win.Scene?.Name, win.State["score"]));
        // The condition did not pass, thus the state mark after the jump made the score zero, and the second jump went to the first scene.
        Assert.Equal(("ask", 0.0), (again.Scene?.Name, again.State["score"]));
    }

    [Fact]
    public void A_move_of_the_time_position_with_no_playback_does_not_change_the_state()
    {
        var session = Session();

        session.GoToScene(1, play: true);
        Play(session, 0.5);
        session.Seek(session.Timeline.Scenes[1].Start + 1.5);
        session.Continue();
        Play(session, 0.2);

        Assert.Equal(0, session.State["score"]);
    }

    [Fact]
    public void A_state_mark_in_a_loop_changes_the_state_in_each_turn_and_a_new_start_gives_the_start_values()
    {
        var session = Session("""
            presentation({ width: 400, height: 200, fps: 10, state: { turns: 0 } });
            scene("one", s => { s.loopUntilInput(() => { s.wait(0.5); s.addState({ turns: 1 }); s.wait(0.5); }); s.wait(1); });
            """);

        Play(session, 3.2);
        Assert.Equal(3, session.State["turns"]);

        session.Continue();
        Play(session, 3);
        session.TogglePlay();
        Assert.Equal(0, session.State["turns"]);
    }

    [Fact]
    public void A_text_shows_the_value_of_a_variable_at_the_place_of_its_name_in_braces()
    {
        Assert.Equal("Score 7, lives 2.5, {other}", Timeline.StateText("Score {score}, lives {lives}, {other}", new Dictionary<string, double> { ["score"] = 7, ["lives"] = 2.5 }));

        var timeline = ScriptHost.Record(Deck);
        using var frames = new FrameRenderer(timeline);
        var start = frames.Render(0.5).ToArray();
        frames.State = new Dictionary<string, double> { ["score"] = 88, ["lives"] = 3 };
        var changed = frames.Render(0.5).ToArray();
        frames.State = null;

        Assert.False(start.SequenceEqual(changed));
        Assert.True(start.SequenceEqual(frames.Render(0.5).ToArray()));
    }

    [Fact]
    public void The_record_of_a_talk_has_the_state_of_each_frame()
    {
        var timeline = ScriptHost.Record(Deck);
        var recording = new TalkRecording { Duration = 4, Events = [new(0, "continue"), new(1.5, "choose", "a")] };

        var states = Talk.States(timeline, recording);

        Assert.Equal(40, states.Count);
        Assert.Equal(0, states[10]["score"]);
        // The second scene has no animation, thus the playback goes to its hold mark immediately and passes the state mark.
        Assert.Equal(6, states[20]["score"]);
        Assert.Equal(6, states[35]["score"]);
    }

    [Fact]
    public void A_bundle_holds_the_state_the_changes_and_the_conditions()
    {
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(ScriptHost.Record(Deck), file);
        var session = new PreviewSession(() => Bundle.Read(file));
        session.Continue();

        Play(session, 1.5);
        session.Choose("a");
        Play(session, 2.5);
        session.Continue();
        Play(session, 0.3);

        Assert.Equal(("win", 6.0), (session.Scene?.Name, session.State["score"]));
    }

    [Fact]
    public void A_variable_that_the_presentation_does_not_have_and_a_test_that_does_not_exist_are_errors()
    {
        var missing = Assert.Throws<ScriptException>(() => ScriptHost.Record("scene('one', s => { s.addState({ score: 1 }); });"));
        var test = Assert.Throws<ScriptException>(() => ScriptHost.Record("presentation({ state: { score: 0 } }); scene('one', s => { s.wait(1); s.goTo('one', { if: { score: { above: 1 } } }); });"));

        Assert.Contains("addState() uses the state variable \"score\", which the presentation does not have", missing.Message);
        Assert.Contains("The test \"above\" of goTo() is not valid. Use is, not, atLeast, atMost, moreThan, lessThan", test.Message);
    }

    [Fact]
    public void The_quiz_example_gives_the_full_score_for_two_correct_answers()
    {
        var session = new PreviewSession(() => ScriptHost.Record(File.ReadAllText(Path.Combine(Examples, "quiz.js")), Examples));
        session.Continue();

        Play(session, 8);
        Assert.True(session.Choose("b"));
        Play(session, 8);
        Assert.True(session.Choose("a"));
        Play(session, 4);
        session.Continue();
        Play(session, 1);

        Assert.Equal((2.0, "perfect"), (session.State["score"], session.Scene?.Name));
    }

    private static (byte, byte, byte) Center(Timeline timeline, Dictionary<string, double>? state)
    {
        using var frames = new FrameRenderer(timeline) { State = state };
        var pixels = frames.Render(0.5);
        var i = (100 * timeline.Width + 200) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    private const string Crown = """
        presentation({ width: 400, height: 200, fps: 10, background: "#000000", state: { score: 0 } });
        scene("a", s => {
          NODE
          s.wait(1);
        });
        """;

    [Fact]
    public void A_node_with_a_condition_shows_only_for_a_state_that_passes_it()
    {
        var timeline = ScriptHost.Record(Crown.Replace("NODE", "s.rect({ x: 200, y: 100, width: 100, height: 100, fill: '#ff0000', when: { score: { atLeast: 3 } } });"));

        Assert.Equal((0, 0, 0), Center(timeline, null));
        Assert.Equal((0, 0, 0), Center(timeline, new() { ["score"] = 2 }));
        Assert.Equal((255, 0, 0), Center(timeline, new() { ["score"] = 3 }));
    }

    [Fact]
    public void A_group_with_a_condition_hides_all_its_nodes_and_a_number_is_a_test_for_that_value()
    {
        var timeline = ScriptHost.Record(Crown.Replace("NODE", "const g = s.group({ x: 200, y: 100, when: { score: 1 } }); g.rect({ width: 100, height: 100, fill: '#00ff00' });"));

        Assert.Equal((0, 0, 0), Center(timeline, new() { ["score"] = 0 }));
        Assert.Equal((0, 255, 0), Center(timeline, new() { ["score"] = 1 }));
        Assert.Equal((0, 0, 0), Center(timeline, new() { ["score"] = 2 }));
    }

    [Fact]
    public void A_condition_with_a_variable_that_the_presentation_does_not_have_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record(Crown.Replace("NODE", "s.rect({ when: { lives: 1 } });")));

        Assert.Contains("the when option uses the state variable \"lives\", which the presentation does not have.", error.Message);
    }

    [Fact]
    public void A_bundle_keeps_the_condition_of_a_node()
    {
        var timeline = ScriptHost.Record(Crown.Replace("NODE", "s.rect({ x: 200, y: 100, width: 100, height: 100, fill: '#ff0000', when: { score: { atLeast: 3 } } });"));
        var folder = Directory.CreateTempSubdirectory("limelight-when").FullName;
        try
        {
            var file = Path.Combine(folder, "deck" + Bundle.Extension);
            Bundle.WriteFile(timeline, file);
            var read = Bundle.Read(file);

            Assert.Equal((0, 0, 0), Center(read, new() { ["score"] = 2 }));
            Assert.Equal((255, 0, 0), Center(read, new() { ["score"] = 5 }));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
