using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class StillTests
{
    private const string Deck = """
        presentation({ width: 400, height: 200, fps: 10 });
        scene("one", { fadeIn: 0.5 }, s => {
          const box = s.rect({ x: 100, y: 100, opacity: 0 });
          s.wait(1);
          s.play(box.to({ opacity: 1 }, 1));
          s.wait(10);
          s.waitForInput();
          s.play(box.to({ x: 300 }, 1));
          s.wait(5);
          s.choice({ a: "two" });
        });
        scene("two", s => { s.text("Two", { x: 200, y: 100 }); s.wait(8); s.waitForInput(); s.wait(1); });
        """;

    private static PreviewSession Session(bool skip = true, string script = Deck)
    {
        var session = new PreviewSession(() => ScriptHost.Record(script)) { SkipStill = skip };
        session.Continue();
        return session;
    }

    private static void Play(PreviewSession session, double seconds)
    {
        for (var i = 0; i < (int)Math.Round(seconds * 10); i++) session.Advance(0.1);
    }

    [Fact]
    public void The_picture_is_still_after_the_last_animation_before_a_mark()
    {
        var timeline = ScriptHost.Record(Deck);

        Assert.Equal([2.0, 13.0, 18.0], timeline.Marks.Select(timeline.StillTime));
        // The second scene has no animation, and it has no fade in.
        Assert.Equal(timeline.Scenes[1].Start, timeline.StillTime(timeline.Marks[2]));
    }

    [Fact]
    public void The_playback_goes_to_a_hold_mark_when_the_picture_is_still()
    {
        var session = Session();

        Play(session, 1.5);
        Assert.True(session.Playing);
        Play(session, 0.7);

        Assert.Equal((12.0, true), (session.Time, session.Holding));
        // The elapsed clock did not jump, thus music continues with no break.
        Assert.Equal(2.2, session.Time + session.Drift, 1);
    }

    [Fact]
    public void The_playback_goes_to_a_choice_mark_when_the_picture_is_still_and_the_next_scene_starts_as_usual()
    {
        var session = Session();
        Play(session, 2.5);
        session.Continue();

        Play(session, 1.3);

        Assert.NotNull(session.Choice);
        Assert.True(session.Choose("a"));
        Play(session, 0.3);
        Assert.Equal(("two", true), (session.Scene?.Name, session.Holding));
    }

    [Fact]
    public void A_session_with_no_skip_plays_each_wait_as_the_mp4_does()
    {
        var session = Session(skip: false);

        Play(session, 5);

        Assert.Equal((5.0, true), (Math.Round(session.Time, 6), session.Playing));
    }

    [Fact]
    public void A_sentence_and_its_caption_are_not_still()
    {
        var engine = JsonSerializer.Serialize("ffmpeg -v error -y -f lavfi -i sine=frequency=300:duration=3 {out}");
        var timeline = ScriptHost.Record($"presentation({{ width: 400, height: 200, fps: 10, speech: {engine} }});\nscene('one', s => {{ s.wait(1); s.say('One sentence.'); s.wait(6); s.waitForInput(); }});");

        // The sentence sounds from 1 to 4 seconds.
        Assert.Equal(4.0, timeline.StillTime(timeline.Marks[0]), 1);
    }

    [Fact]
    public void A_wait_in_a_loop_is_not_a_wait_before_a_mark()
    {
        var session = Session(script: """
            presentation({ width: 400, height: 200, fps: 10 });
            scene("one", s => { s.loopUntilInput(() => { s.wait(2); }); s.wait(3); s.waitForInput(); });
            """);

        Play(session, 1);
        Assert.True(session.Looping);

        session.Continue();
        Play(session, 1.5);
        Assert.Equal((5.0, true), (session.Time, session.Holding));
    }
}
