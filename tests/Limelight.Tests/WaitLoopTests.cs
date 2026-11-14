using Limelight.Core;

namespace Limelight.Tests;

public class WaitLoopTests
{
    /// <summary>
    /// A scene with a box that a bake turns, a second box with an animation, and a wait in the middle of that
    /// animation. The turn is a function of the count of the ticks, thus it continues in the wait.
    /// </summary>
    private static Timeline Record(string waits = ", { waits: 4 }", string after = "s.wait(1);") => ScriptHost.Record($$"""
        presentation({ width: 400, height: 200, fps: 10, background: "#000000" });
        scene("a", s => {
          const turner = s.rect({ x: 100, y: 100, width: 60, height: 60 });
          const mover = s.rect({ x: 300, y: 50, width: 20, height: 20 });
          let ticks = 0;
          s.bake((time, step, waiting) => { ticks++; turner.set({ rotation: ticks }, time); }{{waits}});
          s.play(mover.to({ y: 150 }, 2, "linear"));
          s.at(1, () => s.waitForInput());
          {{after}}
        });
        """);

    private static byte[] Frame(Timeline timeline, double time, (double Mark, double Held)? wait = null)
    {
        using var frames = new FrameRenderer(timeline) { Live = true, Wait = wait };
        return frames.Render(time).ToArray();
    }

    [Fact]
    public void A_bake_with_the_waits_option_makes_a_loop_for_each_wait_of_its_scene()
    {
        var timeline = Record();

        var loop = Assert.Single(timeline.Waits);
        Assert.Equal((1.0, WaitLoop.FirstBase, 4.0), (loop.Mark, loop.Base, loop.Length));
        Assert.Empty(Record("").Waits);
    }

    [Fact]
    public void The_loop_starts_at_the_frame_of_the_wait_and_ends_at_it()
    {
        var timeline = Record();

        Assert.Equal(Frame(timeline, 1), Frame(timeline, 1, (1, 0)));
        Assert.Equal(Frame(timeline, 1), Frame(timeline, 1, (1, 4)));
    }

    [Fact]
    public void In_a_wait_the_tick_continues_and_the_other_nodes_keep_their_place()
    {
        var timeline = Record();
        var (turner, mover) = (timeline.Scenes[0].Nodes[0], timeline.Scenes[0].Nodes[1]);
        var loop = timeline.Waits[0];

        // The bake turns its box by one degree for each tick: 11 ticks until the wait, then one more for each frame of the loop.
        Assert.Equal(11, turner.Value(Node.Rotation, 1));
        Assert.Equal(21, turner.Value(Node.Rotation, loop.Base + 1), 3);
        Assert.NotEqual(Frame(timeline, 1, (1, 1)), Frame(timeline, 1, (1, 2)));
        // The box with the animation is in the middle of its move at the wait, and it stays there in the loop.
        Assert.Equal((100, 100, 100), (mover.Value(Node.Y, 1), mover.Value(Node.Y, loop.Base + 1), mover.Value(Node.Y, loop.Base + 3.9)));
        // After the length of the loop, the loop starts again.
        Assert.Equal(Frame(timeline, 1, (1, 1.5)), Frame(timeline, 1, (1, 5.5)));
    }

    [Fact]
    public void The_presentation_after_the_wait_and_the_mp4_are_the_same_as_with_no_loop()
    {
        var (with, without) = (Record(), Record(""));
        var turner = with.Scenes[0].Nodes[0];

        // The box that the bake turns continues after the wait from the count that the loop left.
        Assert.True(turner.Value(Node.Rotation, 1.1) > turner.Value(Node.Rotation, 1));
        Assert.Equal(with.Duration, without.Duration);
        // The box with the animation has the same place at each time of the presentation.
        Assert.All(new[] { 0.5, 1, 1.5, 2, 2.9 }, time => Assert.Equal(without.Scenes[0].Nodes[1].Value(Node.Y, time), with.Scenes[0].Nodes[1].Value(Node.Y, time)));
        // With no wait in the renderer, a frame of a timeline with loops does not use them.
        Assert.Equal(11, turner.Value(Node.Rotation, 1));
    }

    [Fact]
    public void The_session_gives_the_mark_and_the_seconds_of_the_wait()
    {
        var session = new PreviewSession(() => Record());
        Assert.Null(session.Wait);

        // The step that comes to the mark stops there. The wait starts with the next step.
        session.Continue();
        session.Advance(1.5);
        Assert.Equal((1.0, 0.0), (session.Wait!.Value.Mark, session.Wait.Value.Held));
        session.Advance(2);
        Assert.Equal(2, session.Wait!.Value.Held, 3);

        session.Continue();
        session.Advance(0.2);
        Assert.Null(session.Wait);
    }

    [Fact]
    public void A_wait_that_starts_again_starts_its_loop_again()
    {
        var session = new PreviewSession(() => Record());
        session.Continue();
        session.Advance(3);
        session.Continue();
        session.Advance(0.5);

        session.Back();
        session.Advance(0.4);

        Assert.InRange(session.Wait!.Value.Held, 0, 0.45);
    }

    [Fact]
    public void A_bundle_keeps_the_loops()
    {
        var timeline = Record();
        var folder = Directory.CreateTempSubdirectory("limelight-wait").FullName;
        try
        {
            var file = Path.Combine(folder, "deck" + Bundle.Extension);
            Bundle.WriteFile(timeline, file);
            var read = Bundle.Read(file);

            Assert.Equal(timeline.Waits, read.Waits);
            Assert.Equal(Frame(timeline, 1, (1, 2.3)), Frame(read, 1, (1, 2.3)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_character_lives_in_a_wait_and_gets_no_event_there()
    {
        var timeline = ScriptHost.Record("""
            import { avatar } from "limelight/parts";
            presentation({ width: 800, height: 400, fps: 10, background: "#000000", speech: "none" });
            scene("a", s => {
              const guide = avatar(s, { x: 400, y: 200, height: 300 });
              s.wait(1);
              s.waitForInput();
              s.wait(0.5);
              s.play(guide.costume("hat"));
              s.say("One two three.");
            });
            """);
        var loop = Assert.Single(timeline.Waits);
        var nodes = timeline.Scenes[0].Nodes;
        var eye = nodes.First(n => n.Kind == NodeKind.Ellipse && n.Tracks[Node.HeightTrack].Initial == 80);
        var hat = nodes.First(n => n.Kind == NodeKind.Group && n.Parent == nodes[0] && n.Tracks[Node.Y].Initial == -150);
        var mouth = nodes.Single(n => n.Kind == NodeKind.Ellipse && n.Tracks[Node.WidthTrack].Initial == 86);
        var times = Enumerable.Range(0, 80).Select(i => loop.Base + i / 10.0).ToArray();

        Assert.Equal(8, loop.Length);
        // In the eight seconds of the loop, the eyes blink. The hat and the sentence come after the wait, thus the loop has no hat and a closed mouth.
        Assert.Contains(times, time => eye.Value(Node.HeightTrack, time) < 60);
        Assert.All(times, time => Assert.Equal((0, 10), (Math.Round(hat.Value(Node.Opacity, time), 6), Math.Round(mouth.Value(Node.HeightTrack, time), 6))));
        Assert.Equal(1, hat.Value(Node.Opacity, 2.5));
    }

    [Fact]
    public void A_node_that_gets_its_first_animation_after_a_wait_keeps_its_place_in_the_loop_of_that_wait()
    {
        var timeline = Record(after: "const late = s.rect({ x: 50, y: 20, width: 10, height: 10 }); s.play(late.to({ x: 350 }, 1, 'linear'));");
        var (late, loop) = (timeline.Scenes[0].Nodes[2], timeline.Waits[0]);

        // The animation is after the wait. In the loop of the wait, the node is at its place before the animation.
        Assert.Equal((50, 50, 350), (late.Value(Node.X, loop.Base), late.Value(Node.X, loop.Base + 2), late.Value(Node.X, timeline.Duration)));
    }

    [Fact]
    public void A_wait_at_the_end_of_a_scene_that_is_between_two_frames_has_a_loop()
    {
        // The scene ends at 1.04 seconds, and the frames are at each 0.1 seconds.
        var timeline = ScriptHost.Record("""
            presentation({ width: 400, height: 200, fps: 10, background: "#000000" });
            scene("a", s => {
              const turner = s.rect({ x: 100, y: 100, width: 60, height: 60 });
              let ticks = 0;
              s.bake(time => { ticks++; turner.set({ rotation: ticks }, time); }, { waits: 4 });
              s.wait(1.04);
              s.waitForInput();
            });
            """);
        var session = new PreviewSession(() => timeline) { SkipStill = true };
        session.Continue();
        for (var i = 0; i < 200 && session.Wait is null; i++) session.Advance(0.05);
        session.Advance(1.5);

        var loop = Assert.Single(timeline.Waits);
        Assert.Equal(1.04, loop.Mark);
        // The session waits at the mark, and the frame of the wait changes with the seconds of the wait.
        Assert.Equal(1.5, session.Wait!.Value.Held, 3);
        Assert.NotEqual(Frame(timeline, session.FrameTime, (1.04, 0.5)), Frame(timeline, session.FrameTime, session.Wait));
    }

    [Fact]
    public void Each_example_with_a_character_has_a_loop_for_each_of_its_waits()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples");
        foreach (var name in (string[])["avatar.js", "character.js"])
        {
            var timeline = ScriptHost.Record(File.ReadAllText(Path.Combine(folder, name)), folder);
            var marks = timeline.Marks.Where(m => m.Kind is MarkKind.Hold or MarkKind.Choice).Select(m => m.Time).ToArray();

            Assert.NotEmpty(marks);
            Assert.Equal(marks, timeline.Waits.Select(wait => wait.Mark));
        }
    }

    [Fact]
    public void A_value_of_the_waits_option_below_two_seconds_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record(", { waits: 1 }"));

        Assert.Contains("The waits option of bake() is the length of the loop for a wait in seconds", error.Message);
    }

    [Fact]
    public void The_frames_of_a_recorded_talk_show_the_loop_while_the_presenter_waits()
    {
        var timeline = Record();
        var recording = new TalkRecording { Duration = 3, Events = [new(0, "continue")] };
        var waits = Talk.Waits(timeline, recording);

        List<byte[]> Draw(IReadOnlyList<(double Mark, double Held)?>? given)
        {
            var frames = new List<byte[]>();
            ParallelFrames.Draw(timeline, Talk.Frames(timeline, recording), false, true, pixels => frames.Add(pixels.ToArray()), waits: given);
            return frames;
        }

        Assert.Null(waits[5]);
        Assert.Equal(1.0, waits[20]!.Value.Mark);
        Assert.True(waits[28]!.Value.Held > waits[20]!.Value.Held);
        var still = Draw(null);
        var alive = Draw(waits);
        Assert.Equal(still[20], still[28]);
        Assert.NotEqual(alive[20], alive[28]);
        Assert.Equal(still[5], alive[5]);
    }
}
