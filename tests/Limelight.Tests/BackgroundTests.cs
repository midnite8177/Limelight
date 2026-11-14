using Limelight.Core;

namespace Limelight.Tests;

public class BackgroundTests
{
    private static Timeline Record(string body) =>
        ScriptHost.Record($"presentation({{ width: 800, height: 400, fps: 10, background: '#000000', speech: 'none' }});\nscene('a', s => {{ {body} }});");

    [Fact]
    public void A_background_body_does_not_move_the_cursor()
    {
        var timeline = Record("""
            const box = s.rect({ x: 100, y: 100, width: 50, height: 50 });
            s.wait(1);
            s.background(() => s.play(box.to({ x: 700 }, 4)));
            const second = s.rect({ x: 100, y: 300, width: 50, height: 50, opacity: 0 });
            s.play(second.to({ opacity: 1 }, 1));
            s.wait(4);
            """);
        var (box, second) = (timeline.Scenes[0].Nodes[0], timeline.Scenes[0].Nodes[1]);

        // The two animations start at the same time, one second after the start of the scene.
        Assert.Equal(6, timeline.Duration);
        Assert.Equal((100, 400, 700), (box.Value(Node.X, 1), box.Value(Node.X, 3), box.Value(Node.X, 5)));
        Assert.Equal((0, 1), (second.Value(Node.Opacity, 1), second.Value(Node.Opacity, 2)));
    }

    [Fact]
    public void A_group_turns_while_its_terminal_types()
    {
        var timeline = Record("""
            const frame = s.group({ x: 400, y: 200 });
            s.background(() => s.play(frame.to({ rotation: 90 }, 2, "linear")));
            frame.terminal(["$ limelight render deck.js"], { columns: 30, rows: 3, typeSpeed: 13 });
            """);
        var nodes = timeline.Scenes[0].Nodes;
        var command = nodes.Single(n => n.Kind == NodeKind.Text && n.Text.Contains("limelight"));

        // At one second, the group is at half of its turn and the terminal shows a part of the command.
        Assert.Equal(45, nodes[0].Value(Node.Rotation, 1), 3);
        Assert.InRange(command.Value(Node.Reveal, 1), 0.2, 0.8);
        Assert.Same(nodes[0], command.Parent!.Parent);
    }

    [Fact]
    public void A_terminal_in_a_group_is_at_the_center_of_the_group_and_a_terminal_of_a_scene_is_at_the_center_of_the_frame()
    {
        var timeline = Record("""
            const frame = s.group({ x: 100, y: 50 });
            frame.terminal(["one"], { columns: 20, rows: 2 });
            s.terminal(["two"], { columns: 20, rows: 2 });
            """);
        var terminals = timeline.Scenes[0].Nodes.Where(n => n.Kind == NodeKind.Group && n != timeline.Scenes[0].Nodes[0] && n.Parent?.Kind != NodeKind.Group || n.Parent == timeline.Scenes[0].Nodes[0] && n.Kind == NodeKind.Group).ToArray();

        Assert.Equal([(0.0, 0.0), (400.0, 200.0)], terminals.Take(2).Select(t => (t.Value(Node.X, 0), t.Value(Node.Y, 0))));
    }

    [Fact]
    public void A_sentence_in_a_background_body_sounds_while_the_script_continues()
    {
        var timeline = Record("""
            s.background(() => s.say("The voice speaks while the terminal types its commands."));
            s.terminal(["$ limelight check deck.js", "The check found no fault."], { columns: 40, rows: 4 });
            """);
        var caption = Assert.Single(timeline.Captions);

        // The sentence is longer than the session of the terminal, and the scene does not end before the sentence.
        Assert.Equal(0, caption.Start);
        Assert.True(caption.End > 2);
        Assert.True(timeline.Duration >= caption.End);
    }

    [Fact]
    public void A_wait_for_an_input_in_a_background_body_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.background(() => { s.wait(1); s.waitForInput(); });"));

        Assert.Contains("A background body cannot have a wait for an input", error.Message);
    }

    [Fact]
    public void A_background_call_with_no_body_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.background(5);"));

        Assert.Contains("background() needs a body", error.Message);
    }
}
