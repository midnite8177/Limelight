using Limelight.Core;
using SkiaSharp;

namespace Limelight.Tests;

public class AvatarTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-avatar").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private Timeline Record(string body, string imports = "") => ScriptHost.Record(
        $"{imports}\npresentation({{ width: 800, height: 400, fps: 10, background: '#000000', speech: 'none' }});\nscene('a', s => {{ {body} }});", _folder);

    /// <summary>Writes a picture of 100 by 100 pixels in one color.</summary>
    private void Picture(string name, SKColor color)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(100, 100, SKColorType.Rgba8888, SKAlphaType.Premul));
        bitmap.Erase(color);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(_folder, name), data.ToArray());
    }

    private static (byte, byte, byte) Pixel(Timeline timeline, double time, int x = 400, int y = 200)
    {
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(time);
        var i = (y * timeline.Width + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    [Fact]
    public void A_property_that_follows_the_voice_opens_for_each_word_and_closes_after_the_sentence()
    {
        var timeline = Record("""
            const mouth = s.ellipse({ x: 400, y: 200, width: 80, height: 10 });
            s.voice(mouth, { height: [10, 60], width: [80, 70] });
            s.wait(1);
            s.say("One two three four five six.");
            s.wait(1);
            """);
        var mouth = timeline.Scenes[0].Nodes[0];
        var caption = timeline.Captions.Single();
        var heights = Enumerable.Range(0, (int)(timeline.Duration * 10)).Select(frame => mouth.Value(Node.HeightTrack, frame / 10.0)).ToArray();

        // The mouth is closed before the sentence and after it, and it opens in the sentence.
        Assert.All(heights.Take(10), height => Assert.Equal(10, height));
        Assert.Equal(10, mouth.Value(Node.HeightTrack, caption.End + 0.3));
        Assert.Contains(heights, height => height > 50);
        Assert.All(heights, height => Assert.InRange(height, 10, 60));
        // The width follows the same loudness: the mouth is less wide when it is open.
        var open = Array.FindIndex(heights, height => height > 50) / 10.0;
        Assert.InRange(mouth.Value(Node.WidthTrack, open), 70, 73);
        // The mouth closes between words, thus it opens more than one time.
        var openings = Enumerable.Range(1, heights.Length - 1).Count(i => heights[i] > 30 && heights[i - 1] <= 30);
        Assert.InRange(openings, 3, 6);
    }

    [Fact]
    public void A_sentence_before_the_voice_call_does_not_move_the_property()
    {
        var timeline = Record("const mouth = s.ellipse({ height: 10 }); s.say('One two three.'); s.voice(mouth, { height: [10, 60] }); s.wait(1);");

        Assert.Empty(timeline.Scenes[0].Nodes[0].Tracks[Node.HeightTrack].Segments);
    }

    [Fact]
    public void The_levels_of_audio_are_zero_in_silence_and_one_in_the_loud_part()
    {
        // One second of audio at 1000 samples for each second: silence, a loud tone, silence.
        var samples = new short[1000];
        for (var i = 300; i < 600; i++) samples[i] = (short)(i % 2 == 0 ? 12000 : -12000);

        var levels = SpeechLevels.Of(samples, 1000, 1, 10);

        Assert.Equal(10, levels.Length);
        Assert.Equal([0, 0, 0, 1, 1, 1], levels.Take(6));
        // The mouth closes in two frames or three, not in one.
        Assert.InRange(levels[6], 0.5, 0.8);
        Assert.Equal(0, levels[9]);
    }

    [Fact]
    public void The_shape_of_the_mouth_follows_the_letters_of_each_word()
    {
        // Two words at 10 frames for each second: "Oh" for half a second, then "me". The voice is loud all the time.
        var loud = Enumerable.Repeat(1.0, 10).ToArray();

        var (open, round) = SpeechLevels.Shapes("Oh me.", [0, 0.5], loud, 10);

        // The o is open and round. The lips are together for the m, and the e is open and not round.
        Assert.True(open[1] > 0.7 && round[1] > 0.6, $"The o is {open[1]} open and {round[1]} round.");
        Assert.Equal(0, open[5]);
        Assert.True(open[7] > 0.45 && round[7] < 0.35, $"The e is {open[7]} open and {round[7]} round.");
    }

    [Fact]
    public void The_mouth_is_closed_in_a_silence_and_a_script_reads_its_shape()
    {
        var (open, _) = SpeechLevels.Shapes("Oh me.", [0, 0.5], new double[10], 10);
        var timeline = Record("""
            s.wait(1);
            s.say("Oh no.");
            let most = 0;
            for (let t = 1; t < s.spoken()[0].end; t += 0.1) most = Math.max(most, s.mouth(t).open * s.mouth(t).round);
            s.text([s.mouth(0.5).open, most > 0.3].join(" "), { rich: false });
            """);

        Assert.All(open, value => Assert.Equal(0, value));
        Assert.Equal("0 true", timeline.Scenes[0].Nodes[0].Text);
    }

    [Fact]
    public void A_pulse_makes_a_short_change_again_and_again_to_the_end_of_the_scene()
    {
        Timeline Blink(string options) => Record($"const eye = s.ellipse({{ x: 400, y: 200, width: 60, height: 70 }}); s.pulse(eye, {{ height: 4 }}, {options}); s.wait(30);");
        static double[] Starts(Timeline timeline) => [.. timeline.Scenes[0].Nodes[0].Tracks[Node.HeightTrack].Segments.Where(s => s.From == 70).Select(s => s.Start)];
        var first = Blink("{ every: [2, 6], seconds: 0.2 }");
        var eye = first.Scenes[0].Nodes[0];
        var starts = Starts(first);

        Assert.InRange(starts.Length, 4, 14);
        // The time between two blinks is from 2 to 6 seconds, after the 0.2 seconds of the blink before.
        Assert.All(starts.Zip(starts.Skip(1), (a, b) => b - a), gap => Assert.InRange(gap, 2.2 - 1e-6, 6.2 + 1e-6));
        Assert.Equal((70, 4, 70), (eye.Value(Node.HeightTrack, starts[0]), eye.Value(Node.HeightTrack, starts[0] + 0.1), eye.Value(Node.HeightTrack, starts[0] + 0.2)));
        // The last blink ends before the scene ends, and the same seed gives the same times.
        Assert.True(starts[^1] + 0.2 <= 30);
        Assert.Equal(starts, Starts(Blink("{ every: [2, 6], seconds: 0.2 }")));
        Assert.NotEqual(starts, Starts(Blink("{ every: [2, 6], seconds: 0.2, seed: 5 }")));
        // One number gives the same time between each two changes.
        Assert.Equal([3, 6.2, 9.4], Starts(Blink("{ every: 3, seconds: 0.2 }")).Take(3).Select(start => Math.Round(start, 3)));
    }

    [Fact]
    public void A_sprite_shows_the_picture_of_its_frame_and_a_bundle_keeps_it()
    {
        Picture("red.png", SKColors.Red);
        Picture("blue.png", SKColors.Blue);
        var timeline = Record("const mouth = s.sprite(['red.png', 'blue.png'], { x: 400, y: 200 }); s.wait(1); s.play(mouth.to({ frame: 1 }, 0)); s.wait(1);");
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(timeline, file);

        foreach (var deck in (Timeline[])[timeline, Bundle.Read(file)])
        {
            Assert.True(deck.Scenes[0].Nodes[0].Sprite);
            Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(deck, 0.5));
            Assert.Equal(((byte)0, (byte)0, (byte)255), Pixel(deck, 1.5));
        }
    }

    [Fact]
    public void A_sprite_with_no_picture_and_a_property_that_cannot_follow_the_voice_are_errors()
    {
        Assert.Contains("sprite() needs a list of picture files", Assert.Throws<ScriptException>(() => Record("s.sprite([]);")).Message);
        Assert.Contains("The property \"color\" of this node cannot follow the voice.", Assert.Throws<ScriptException>(() => Record("s.voice(s.rect(), { color: [0, 1] });")).Message);
        Assert.Contains("is a list of two numbers", Assert.Throws<ScriptException>(() => Record("s.voice(s.rect(), { height: 5 });")).Message);
        Assert.Contains("pulse() needs a node or a list of nodes", Assert.Throws<ScriptException>(() => Record("s.pulse(5, { height: 4 });")).Message);
    }

    private const string Import = "import { avatar } from 'limelight/parts';";

    [Fact]
    public void The_mascot_of_the_avatar_part_opens_its_mouth_in_a_sentence_and_blinks()
    {
        var timeline = Record("""
            const guide = avatar(s, { x: 400, y: 200, height: 300 });
            s.play(guide.wave(), guide.look(1, 0));
            s.say("One two three four five six seven eight nine ten.");
            s.play(guide.hop());
            s.wait(12);
            """, Import);
        var nodes = timeline.Scenes[0].Nodes;

        Assert.Equal((NodeKind.Group, 0.75), (nodes[0].Kind, nodes[0].Value(Node.Scale, 0)));
        var caption = timeline.Captions.Single();
        var times = Enumerable.Range(0, (int)(timeline.Duration * 10)).Select(frame => frame / 10.0).ToArray();
        // The mouth is the ellipse whose width changes. It is closed before the sentence and after it, and it opens in the sentence.
        var mouth = Assert.Single(nodes, n => n.Kind == NodeKind.Ellipse && n.Tracks[Node.WidthTrack].Segments.Count > 0);
        Assert.Equal((10, 10), (mouth.Value(Node.HeightTrack, caption.Start - 0.2), mouth.Value(Node.HeightTrack, caption.End + 0.6)));
        Assert.Contains(times.Where(time => time > caption.Start && time < caption.End), time => mouth.Value(Node.HeightTrack, time) > 50);
        // The two eyes are the ellipses with a height of 80. They close and open again at some time.
        var eyes = nodes.Where(n => n.Kind == NodeKind.Ellipse && n.Tracks[Node.HeightTrack].Initial == 80).ToArray();
        Assert.Equal(2, eyes.Length);
        Assert.All(eyes, eye => Assert.True(eye.Tracks[Node.HeightTrack].Segments.Min(s => s.To) < 20));
        Assert.All(eyes, eye => Assert.Equal(80, eye.Value(Node.HeightTrack, 0)));
        // The check finds no fault in the mascot.
        Assert.Empty(Checker.Check(timeline));
    }

    [Fact]
    public void An_avatar_from_pictures_shows_the_mouth_picture_for_the_loudness()
    {
        Picture("body.png", SKColors.Green);
        Picture("closed.png", SKColors.Red);
        Picture("open.png", SKColors.Blue);
        var timeline = Record("""
            const guide = avatar(s, { x: 400, y: 200, height: 200, body: "body.png", mouth: ["closed.png", "open.png"] });
            s.wait(1);
            s.say("One two three four five six.");
            s.wait(1);
            s.play(guide.hop());
            """, Import);
        var caption = timeline.Captions.Single();
        var colors = Enumerable.Range(0, (int)((caption.End - caption.Start) * 10)).Select(frame => Pixel(timeline, caption.Start + frame / 10.0)).ToArray();

        // The mouth layer covers the body. It is the closed picture before the sentence, and the open picture in the sentence.
        Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(timeline, 0.5));
        Assert.Contains(((byte)0, (byte)0, (byte)255), colors);
        Assert.Equal(((byte)255, (byte)0, (byte)0), Pixel(timeline, caption.End + 0.5));
    }

    [Fact]
    public void An_avatar_from_pictures_is_a_character_with_a_costume_a_blink_and_a_life_in_a_wait()
    {
        Picture("body.png", SKColors.Green);
        Picture("open.png", new SKColor(0, 0, 0, 0));
        Picture("closed.png", SKColors.Yellow);
        Picture("hat.png", SKColors.White);
        var timeline = Record("""
            const guide = avatar(s, { x: 400, y: 200, height: 200, body: "body.png", eyes: ["open.png", "closed.png"], costumes: { hat: "hat.png" } });
            s.wait(1);
            s.play(guide.costume("hat"), guide.lookAt(guide.group), guide.wave());
            s.wait(1);
            s.play(guide.costume("none"));
            s.wait(12);
            s.waitForInput();
            """, Import);
        var eyes = timeline.Scenes[0].Nodes.Single(n => n.Sprite);
        var times = Enumerable.Range(0, (int)(timeline.Duration * 10)).Select(frame => frame / 10.0).ToArray();

        // The hat covers the body while the costume is on. A verb that the avatar has no handler for does nothing.
        Assert.Equal(((byte)0, (byte)128, (byte)0), Pixel(timeline, 0.5));
        Assert.Equal(((byte)255, (byte)255, (byte)255), Pixel(timeline, 1.8));
        Assert.Equal(((byte)0, (byte)128, (byte)0), Pixel(timeline, 3));
        // The eyes show their closed picture at some time, and the open picture at most times.
        Assert.Contains(times, time => Math.Round(eyes.Value(Node.Frame, time)) == 1);
        Assert.True(times.Count(time => Math.Round(eyes.Value(Node.Frame, time)) == 0) > times.Length * 0.8);
        // The avatar has a loop for the wait at the end of the scene.
        Assert.Single(timeline.Waits);
    }
}
