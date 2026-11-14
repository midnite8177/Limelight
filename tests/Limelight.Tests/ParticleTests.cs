using Limelight.Core;

namespace Limelight.Tests;

public class ParticleTests
{
    private static Timeline Record(string options, string before = "", string after = "s.wait(4);") => ScriptHost.Record(
        $"presentation({{ width: 400, height: 400, fps: 10, background: '#000000' }});\nscene('a', s => {{ {before} s.particles({options}); {after} }});");

    private static byte[] Frame(Timeline timeline, double time, double drift = 0)
    {
        using var frames = new FrameRenderer(timeline);
        return frames.Render(time, drift).ToArray();
    }

    /// <summary>The number of pixels of a frame that are not black, in the rows from a top to a bottom.</summary>
    private static int Lit(byte[] frame, int top = 0, int bottom = 400) =>
        Enumerable.Range(top * 400, (bottom - top) * 400).Count(i => frame[i * 4] > 30 || frame[i * 4 + 1] > 30 || frame[i * 4 + 2] > 30);

    [Fact]
    public void Confetti_flies_up_from_its_place_falls_and_goes_out()
    {
        // The parts are slow, thus they stay in this small frame.
        var timeline = Record("{ x: 200, y: 300, speedMin: 200, speedMax: 500, gravity: 400 }");
        var node = timeline.Scenes[0].Nodes[0];

        Assert.Equal((NodeKind.Particles, false), (node.Kind, node.Loop));
        // A moment after the start, the parts are above their start place. Later some are below it. After their life, no part shows.
        Assert.True(Lit(Frame(timeline, 0.3), 0, 300) > 200);
        Assert.True(Lit(Frame(timeline, 0.3), 320, 400) < 20);
        Assert.True(Lit(Frame(timeline, 1.6), 320, 400) > 20);
        Assert.Equal(0, Lit(Frame(timeline, 3.5)));
    }

    [Fact]
    public void The_parts_start_at_the_cursor()
    {
        var timeline = Record("{ x: 200, y: 300 }", before: "s.wait(2);");

        Assert.Equal(0, Lit(Frame(timeline, 1.9)));
        Assert.True(Lit(Frame(timeline, 2.4)) > 200);
    }

    [Fact]
    public void A_frame_is_a_function_of_the_time_and_a_seed_selects_the_parts()
    {
        var first = Record("{ x: 200, y: 300 }");
        var same = Record("{ x: 200, y: 300 }");
        var other = Record("{ x: 200, y: 300, seed: 7 }");

        Assert.Equal(Frame(first, 0.8), Frame(same, 0.8));
        Assert.NotEqual(Frame(first, 0.8), Frame(other, 0.8));
    }

    [Fact]
    public void Snow_is_a_loop_from_the_top_of_the_frame_and_continues_while_the_playback_waits()
    {
        var timeline = Record("{ kind: 'snow' }", after: "s.wait(30);");
        var node = timeline.Scenes[0].Nodes[0];

        Assert.Equal((true, 400.0), (node.Loop, node.Width));
        Assert.True(Lit(Frame(timeline, 12)) > 100);
        Assert.True(Lit(Frame(timeline, 28)) > 100);
        Assert.Equal(Frame(timeline, 13), Frame(timeline, 12, drift: 1));
    }

    [Fact]
    public void The_options_replace_the_settings_of_the_kind()
    {
        // One large red circle that does not move.
        var timeline = Record("{ x: 200, y: 200, count: 1, shape: 'circle', colors: ['#ff0000'], speedMin: 0, speedMax: 0, gravity: 0, sizeMin: 100, sizeMax: 100, life: 10, emit: 0 }");
        var frame = Frame(timeline, 1);

        Assert.Equal((255, 0, 0), (frame[(200 * 400 + 200) * 4], frame[(200 * 400 + 200) * 4 + 1], frame[(200 * 400 + 200) * 4 + 2]));
        Assert.InRange(Lit(frame), 7000, 8200);
    }

    [Fact]
    public void Wrong_options_are_errors()
    {
        Assert.Contains("The kind \"rain\" of particles does not exist. Use confetti, sparks, snow.", Assert.Throws<ScriptException>(() => Record("{ kind: 'rain' }")).Message);
        Assert.Contains("The shape \"star\" of particles does not exist.", Assert.Throws<ScriptException>(() => Record("{ shape: 'star' }")).Message);
        Assert.Contains("particles() needs a count from 1 to 5000", Assert.Throws<ScriptException>(() => Record("{ count: 0 }")).Message);
    }

    [Fact]
    public void A_group_has_the_particles_function_and_a_bundle_keeps_the_particles()
    {
        var timeline = ScriptHost.Record(
            "presentation({ width: 400, height: 400, fps: 10, background: '#000000' });\nscene('a', s => { const g = s.group({ x: 200, y: 300 }); g.particles({ kind: 'sparks' }); s.wait(2); });");
        var folder = Directory.CreateTempSubdirectory("limelight-particles").FullName;
        try
        {
            var file = Path.Combine(folder, "deck" + Bundle.Extension);
            Bundle.WriteFile(timeline, file);
            var read = Bundle.Read(file);

            Assert.Same(timeline.Scenes[0].Nodes[0], timeline.Scenes[0].Nodes[1].Parent);
            Assert.True(Lit(Frame(timeline, 0.3)) > 100);
            Assert.Equal(Frame(timeline, 0.3), Frame(read, 0.3));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_live_player_does_not_go_to_a_mark_while_the_parts_show()
    {
        var timeline = Record("{ x: 200, y: 300 }", after: "s.wait(6); s.waitForInput();");
        var mark = timeline.Marks.Single();

        // The parts show for the emit time and the life: 0.15 and 2.6 seconds.
        Assert.Equal(2.75, timeline.StillTime(mark), 2);
    }
}
