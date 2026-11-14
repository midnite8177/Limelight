using Limelight.Core;
using SkiaSharp;

namespace Limelight.Tests;

public class CharacterTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-character").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private Timeline Record(string body, string before = "") => ScriptHost.Record(
        $"{before}\npresentation({{ width: 800, height: 400, fps: 10, background: '#000000', speech: 'none' }});\nscene('a', s => {{ {body} }});", _folder);

    private static Node Named(Timeline timeline, int index) => timeline.Scenes[0].Nodes[index];

    [Fact]
    public void The_place_of_a_node_at_a_time_has_its_groups_and_its_animations()
    {
        // The text of the result node holds the places that the script reads.
        var timeline = Record("""
            const g = s.group({ x: 100, y: 50, rotation: 90, scale: 2 });
            const box = g.rect({ x: 30, y: 0, width: 10, height: 10 });
            s.play(g.to({ x: 300 }, 1, "linear"));
            const a = box.at(0), b = box.at(0.5), c = box.at(1);
            s.text([a.x, a.y, a.rotation, a.scale, b.x, c.x].join(" "), { x: 400, y: 300, rich: false });
            """);

        // The box is 30 pixels from the group in its space: 60 pixels below it after the turn and the scale.
        Assert.Equal("100 110 90 2 200 300", Named(timeline, 2).Text);
    }

    [Fact]
    public void A_point_of_the_frame_becomes_a_point_of_the_space_of_a_node()
    {
        var timeline = Record("""
            const g = s.group({ x: 100, y: 50, rotation: 90, scale: 2 });
            const p = g.toLocal(100, 110, 0);
            s.text(p.x + " " + p.y, { x: 400, y: 300, rich: false });
            """);

        Assert.Equal("30 0", Named(timeline, 1).Text);
    }

    [Fact]
    public void A_bake_runs_for_each_frame_to_the_end_of_the_scene_and_knows_the_animations_that_come_after_it()
    {
        var timeline = Record("""
            const leader = s.rect({ x: 100, y: 100, width: 20, height: 20 });
            const follower = s.rect({ x: 0, y: 300, width: 20, height: 20 });
            let ticks = 0;
            s.bake((time, step) => { ticks++; follower.set({ x: leader.at(time).x }, time); });
            s.wait(1);
            s.play(leader.to({ x: 700 }, 2, "linear"));
            s.wait(1);
            """);
        var follower = Named(timeline, 1);

        // The follower has the x of the leader in each frame, also for the animation that the script made after the bake call.
        Assert.Equal([100, 100, 400, 700, 700], new[] { 0, 0.9, 2, 3, 3.9 }.Select(time => follower.Value(Node.X, time)));
        Assert.Equal(250, follower.Value(Node.X, 1.5), 3);
        Assert.Equal(4, timeline.Duration);
    }

    [Fact]
    public void A_value_that_the_script_writes_one_time_is_a_step_and_a_value_for_each_frame_is_a_line()
    {
        var timeline = Record("""
            const hat = s.rect({ opacity: 0 });
            const arm = s.rect({ rotation: 0 });
            hat.set({ opacity: 0 }, 0);
            hat.set({ opacity: 1 }, 2);
            arm.set({ rotation: 0 }, 0);
            arm.set({ rotation: 10 }, 0.1);
            s.wait(3);
            """);

        Assert.Equal([0, 0, 1], new[] { 1, 1.99, 2 }.Select(time => Named(timeline, 0).Value(Node.Opacity, time)));
        Assert.Equal(5, Named(timeline, 1).Value(Node.Rotation, 0.05), 3);
    }

    [Fact]
    public void A_body_at_a_time_starts_its_animations_at_that_time_and_does_not_move_the_cursor()
    {
        var timeline = Record("const box = s.rect({ x: 0 }); s.wait(1); s.at(3, () => s.play(box.to({ x: 100 }, 1, 'linear'))); s.wait(4);");

        Assert.Equal(5, timeline.Duration);
        Assert.Equal([0, 50, 100], new[] { 3, 3.5, 4 }.Select(time => Named(timeline, 0).Value(Node.X, time)));
    }

    [Fact]
    public void A_script_reads_the_loudness_and_the_sentences_of_the_speech()
    {
        var timeline = Record("""
            s.wait(1);
            s.say("One two three.");
            const spoken = s.spoken();
            let loud = 0;
            for (let t = 1; t < spoken[0].end; t += 0.1) loud = Math.max(loud, s.loudness(t));
            s.text([spoken.length, spoken[0].text, spoken[0].start, spoken[0].words.map(w => w.text).join("|"), spoken[0].words[0].start, s.loudness(0.5), loud > 0.9].join(";"), { rich: false });
            """);

        Assert.Equal("1;One two three.;1;One|two|three.;1;0;true", Named(timeline, 0).Text);
    }

    [Fact]
    public void A_path_in_an_imported_file_is_relative_to_that_file()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "pack"));
        using (var bitmap = new SKBitmap(new SKImageInfo(10, 10)))
        using (var data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
            File.WriteAllBytes(Path.Combine(_folder, "pack", "face.png"), data.ToArray());
        File.WriteAllText(Path.Combine(_folder, "pack", "index.js"), "export const face = s => s.image('face.png', { x: 100, y: 100 });");

        var timeline = Record("face(s); s.wait(1);", "import { face } from './pack/index.js';");

        Assert.Equal(Path.Combine(_folder, "pack", "face.png"), Named(timeline, 0).Source);
        // The script itself still finds its assets beside the script.
        Assert.Contains("The asset \"face.png\" does not exist.", Assert.Throws<ScriptException>(() => Record("s.image('face.png');")).Message);
    }

    private const string Pack = """
        import { character } from "limelight/parts";
        const robot = character({
          name: "the robot",
          build: c => { c.state.log = []; return { head: c.group.rect({ width: 100, height: 100 }) }; },
          on: {
            costume: (c, name, time) => c.state.log.push("costume " + name + " at " + time.toFixed(1)),
            dance: { seconds: 2, run: (c, data, time) => c.state.log.push("dance " + data.style + " at " + time.toFixed(1)) },
            sentenceStart: (c, sentence, time) => c.state.log.push("sentence at " + time.toFixed(1)),
            word: (c, word) => c.state.log.push("word " + word),
          },
          tick: (c, time, step) => {
            c.state.ticks = (c.state.ticks ?? 0) + 1;
            c.parts.head.set({ rotation: c.state.ticks }, time);
            if (Math.abs(time - 4.9) < 1e-6) c.s.text(c.state.log.join(", ") + ", " + c.state.ticks + " ticks", { x: 400, y: 300, rich: false });
          },
        });
        """;

    [Fact]
    public void A_character_gets_its_events_in_the_sequence_of_their_times_and_a_tick_for_each_frame()
    {
        var timeline = Record("""
            const bot = robot(s, { x: 400, y: 200 });
            s.wait(1);
            s.play(bot.costume("winter"));
            s.play(bot.send("dance", { style: "slow" }));
            s.say("Hi there.");
            s.wait(5 - s.now);
            """, Pack);
        var log = timeline.Scenes[0].Nodes.Last().Text;

        // The dance takes two seconds, thus the sentence starts at three seconds. The tick at 4.9 seconds is tick 50, and it writes the log.
        Assert.Equal("costume winter at 1.0, dance slow at 1.0, sentence at 3.0, word Hi, word there., 50 ticks", log);
        Assert.Equal(3, timeline.Captions.Single().Start);
        // The tick wrote a value for each frame.
        Assert.Equal(21, Named(timeline, 1).Value(Node.Rotation, 2));
    }

    [Fact]
    public void A_character_ignores_a_verb_that_it_has_no_handler_for_and_an_event_that_it_does_not_know_is_an_error()
    {
        var timeline = Record("const bot = robot(s); s.play(bot.wave(), bot.lookAt(bot.group), bot.hop()); s.wait(1);", Pack);
        var error = Assert.Throws<ScriptException>(() => Record("robot(s).send('fly');", Pack));

        Assert.Equal(1, timeline.Duration);
        Assert.Contains("The character the robot has no event \"fly\". Its events are costume, dance, sentenceStart, word.", error.Message);
    }

    [Fact]
    public void The_mascot_looks_at_a_node_and_points_at_it_and_changes_its_costume()
    {
        var timeline = Record("""
            const guide = avatar(s, { x: 200, y: 200, height: 200 });
            const target = s.rect({ x: 700, y: 60, width: 20, height: 20 });
            s.wait(1);
            s.play(guide.lookAt(target), guide.pointAt(target), guide.costume("hat"));
            s.wait(2);
            s.play(guide.costume("none"));
            s.wait(1);
            """, "import { avatar } from 'limelight/parts';");
        var nodes = timeline.Scenes[0].Nodes;
        // The pupils are the two dark ellipses with a width of 30. The right arm is the group at the right of the body.
        var pupil = nodes.First(n => n.Kind == NodeKind.Ellipse && n.Width == 30);
        var arm = nodes.First(n => n.Kind == NodeKind.Group && n.Parent == nodes[0] && n.Tracks[Node.X].Initial == 132);
        var hat = nodes.First(n => n.Kind == NodeKind.Group && n.Parent == nodes[0] && n.Tracks[Node.Y].Initial == -150);

        // The target is to the right and above. The pupil goes to the right and up, and the arm turns up to that side.
        Assert.True(pupil.Value(Node.X, 2.5) > pupil.Value(Node.X, 0.5) + 8);
        Assert.True(pupil.Value(Node.Y, 2.5) < pupil.Value(Node.Y, 0.5));
        Assert.InRange(arm.Value(Node.Rotation, 2.5), -120, -90);
        Assert.Equal(-18, arm.Value(Node.Rotation, 0.5), 3);
        Assert.Equal([0, 1, 0], new[] { 0.5, 2.5, 3.8 }.Select(time => hat.Value(Node.Opacity, time)));
    }
}
