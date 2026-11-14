using Limelight.Core;

namespace Limelight.Tests;

public class EmbedTests
{
    /// <summary>An embedded scene with a red box that moves from the left to the right in two seconds.</summary>
    private const string Demo = """
        const demo = inner => {
          const box = inner.rect({ x: 100, y: 100, width: 200, height: 200, fill: "#ff0000" });
          inner.play(box.to({ x: 300 }, 2, "linear"));
        };
        """;

    private static Timeline Record(string body, string before = Demo) => ScriptHost.Record(
        $"presentation({{ width: 400, height: 200, fps: 10, background: '#0000ff' }});\n{before}\nscene('a', s => {{ {body} }});");

    private static (byte, byte, byte) Pixel(Timeline timeline, int x, int y, double time = 0, double drift = 0)
    {
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(time, drift);
        var i = (y * timeline.Width + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    private static readonly (byte, byte, byte) Red = (255, 0, 0), Blue = (0, 0, 255), Black = (0, 0, 0);

    [Fact]
    public void An_embed_node_plays_a_scene_with_its_own_time_and_does_not_move_the_cursor()
    {
        var timeline = Record("s.wait(1); s.embed(demo, { x: 200, y: 100 }); s.wait(3);");
        var node = timeline.Scenes[0].Nodes[0];

        Assert.Equal((NodeKind.Embed, 400.0, 200.0, 1.0, 2.0), (node.Kind, node.Width, node.Height, node.Start, node.SourceEnd));
        Assert.Equal(4, timeline.Duration);
        Assert.Equal(["a"], timeline.Scenes.Select(s => s.Name));
        // The box of the embedded scene starts its move when the node starts, one second after the start of the scene.
        Assert.Equal((Red, Blue), (Pixel(timeline, 100, 100, 1), Pixel(timeline, 350, 100, 1)));
        Assert.Equal((Blue, Red), (Pixel(timeline, 50, 100, 2), Pixel(timeline, 250, 100, 2)));
        // After its end, the last frame stays.
        Assert.Equal((Blue, Red), (Pixel(timeline, 150, 100, 3.5), Pixel(timeline, 350, 100, 3.5)));
    }

    [Fact]
    public void The_embedded_scene_is_clear_where_no_node_draws_and_a_background_fills_it()
    {
        var clear = Record("s.embed(demo, { x: 200, y: 100 }); s.wait(1);");
        var filled = Record("s.embed(demo, { x: 200, y: 100, background: '#000000' }); s.wait(1);");

        Assert.Equal(Blue, Pixel(clear, 350, 100));
        Assert.Equal(Black, Pixel(filled, 350, 100));
        Assert.Equal(Red, Pixel(filled, 100, 100));
    }

    [Fact]
    public void A_width_makes_the_embedded_scene_smaller_with_the_shape_of_the_frame()
    {
        var timeline = Record("s.embed(demo, { x: 300, y: 150, width: 200, background: '#000000' }); s.wait(1);");
        var node = timeline.Scenes[0].Nodes[0];

        Assert.Equal((200.0, 100.0), (node.Width, node.Height));
        // The box is in the left half of the small picture, which is the right bottom part of the frame.
        Assert.Equal((Red, Black, Blue), (Pixel(timeline, 250, 150), Pixel(timeline, 380, 150), Pixel(timeline, 100, 50)));
    }

    [Fact]
    public void A_part_a_loop_and_the_ambient_option_work_as_they_do_for_a_video()
    {
        var part = Record("s.embed(demo, { x: 200, y: 100, start: 1 }); s.wait(3);");
        var loop = Record("s.embed(demo, { x: 200, y: 100, loop: true, ambient: true }); s.wait(5);");

        // The part starts with the picture of the embedded scene at one second.
        Assert.Equal((Blue, Red), (Pixel(part, 50, 100, 0), Pixel(part, 250, 100, 0)));
        Assert.Equal(Pixel(loop, 100, 100, 0.5), Pixel(loop, 100, 100, 2.5));
        Assert.Equal(Pixel(loop, 250, 100, 1.5), Pixel(loop, 250, 100, 0.5, drift: 1));
    }

    [Fact]
    public void One_body_gives_two_embed_nodes_and_a_group_has_the_embed_function()
    {
        var timeline = Record("s.embed(demo, { x: 100, y: 50, width: 200 }); const g = s.group({ x: 300, y: 150 }); g.embed(demo, { width: 200, start: 2 }); s.wait(1);");

        Assert.Equal(Red, Pixel(timeline, 50, 50));
        Assert.Equal(Red, Pixel(timeline, 350, 150));
        Assert.Same(timeline.Scenes[0].Nodes[1], timeline.Scenes[0].Nodes[2].Parent);
    }

    [Fact]
    public void A_mark_and_an_audio_clip_of_the_body_do_not_go_into_the_presentation()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples");
        var timeline = ScriptHost.Record("""
            presentation({ width: 400, height: 200, fps: 10 });
            scene("a", s => {
              s.embed(inner => { inner.audio("assets/ding.m4a"); inner.rect(); inner.wait(1); inner.waitForInput(); }, { x: 200, y: 100 });
              s.wait(2);
            });
            """, folder);

        Assert.Empty(timeline.Marks);
        Assert.Empty(timeline.Audio);
    }

    [Fact]
    public void An_embedded_scene_can_hold_an_embedded_scene()
    {
        var timeline = Record("s.embed(inner => { inner.embed(demo, { x: 200, y: 100 }); inner.wait(1); }, { x: 200, y: 100 }); s.wait(1);");

        Assert.Equal((Red, Blue), (Pixel(timeline, 100, 100), Pixel(timeline, 350, 100)));
    }

    [Fact]
    public void An_embed_call_with_no_body_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.embed('demo');"));

        Assert.Contains("embed() needs a body", error.Message);
    }

    [Fact]
    public void A_bundle_keeps_the_embedded_scene_and_many_renderers_give_the_frames_of_one()
    {
        var timeline = Record("s.embed(demo, { x: 100, y: 50, width: 200, background: '#000000' }); s.embed(demo, { x: 300, y: 150, width: 200 }); s.wait(3);");
        var folder = Directory.CreateTempSubdirectory("limelight-embed").FullName;
        try
        {
            var file = Path.Combine(folder, "deck" + Bundle.Extension);
            Bundle.WriteFile(timeline, file);
            var read = Bundle.Read(file);
            static List<string> Hashes(Timeline timeline, int workers)
            {
                var hashes = new List<string>();
                ParallelFrames.Draw(timeline, Enumerable.Range(0, timeline.FrameCount).Select(frame => ((double)frame / timeline.Fps, 0.0)).ToArray(), captions: false, live: false,
                    pixels => hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels))), workers);
                return hashes;
            }

            Assert.Equal((false, true), (read.Scenes[0].Nodes[0].Inner!.Clear, read.Scenes[0].Nodes[1].Inner!.Clear));
            Assert.Equal(Hashes(timeline, 1), Hashes(read, 1));
            Assert.Equal(Hashes(timeline, 1), Hashes(timeline, 4));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
