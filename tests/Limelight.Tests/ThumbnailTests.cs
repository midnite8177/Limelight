using System.Diagnostics;
using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class ThumbnailTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-thumbnail").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Scenes = """
        scene("one", s => { s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#0000ff" }); s.wait(1); s.waitForInput(); });
        scene("two", s => { const box = s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#00ff00", opacity: 0 }); s.play(box.to({ opacity: 1 }, 1)); s.wait(1); });
        """;

    private const string Red = """thumbnail(s => { s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#ff0000" }); });""";

    private static string Deck(string thumbnail, string settings = "") =>
        $"presentation({{ width: 400, height: 200, fps: 10, background: '#000000'{settings} }});\n{thumbnail}\n{Scenes}";

    private static Timeline Record(string thumbnail, string? folder = null) => ScriptHost.Record(Deck(thumbnail), folder);

    /// <summary>The color of the center of the thumbnail.</summary>
    private static (byte, byte, byte) Center(Timeline timeline)
    {
        var pixels = Thumbnails.Pixels(timeline)!;
        var i = (timeline.Height / 2 * timeline.Width + timeline.Width / 2) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    private string Script(string text)
    {
        var path = Path.Combine(_folder, "deck.js");
        File.WriteAllText(path, text);
        return path;
    }

    private static string Probe(string arguments)
    {
        var start = new ProcessStartInfo("ffprobe", arguments) { RedirectStandardOutput = true, UseShellExecute = false };
        using var process = Process.Start(start)!;
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return text;
    }

    [Fact]
    public void A_presentation_with_no_thumbnail_call_has_no_thumbnail()
    {
        var timeline = Record("");

        Assert.Null(timeline.Thumbnail);
        Assert.Null(Thumbnails.Pixels(timeline));
        Assert.Null(Thumbnails.Png(timeline));
    }

    [Fact]
    public void A_thumbnail_with_a_body_is_a_picture_and_not_a_scene()
    {
        var with = Record(Red);
        var without = Record("");

        Assert.Equal((255, 0, 0), Center(with));
        Assert.Equal(["one", "two"], with.Scenes.Select(s => s.Name));
        Assert.Equal(without.Duration, with.Duration);
        Assert.Equal(without.Scenes.Select(s => s.Start), with.Scenes.Select(s => s.Start));
    }

    [Fact]
    public void The_picture_is_the_state_at_the_end_of_the_body()
    {
        var timeline = Record("""thumbnail(s => { const box = s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#ff0000", opacity: 0 }); s.play(box.to({ opacity: 1 }, 2)); });""");

        Assert.Equal((255, 0, 0), Center(timeline));
    }

    [Fact]
    public void A_mark_and_an_audio_clip_of_the_thumbnail_do_not_go_into_the_presentation()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples");
        var with = Record("""thumbnail(s => { s.audio("assets/ding.m4a"); s.rect({ fill: "#ff0000" }); s.waitForInput(); });""", folder);
        var without = Record("", folder);

        Assert.Equal(without.Marks.Select(m => (m.Kind, m.Time)), with.Marks.Select(m => (m.Kind, m.Time)));
        Assert.Empty(with.Audio);
    }

    [Fact]
    public void A_thumbnail_can_be_a_frame_of_a_scene_that_the_script_makes_later()
    {
        var early = Record("""thumbnail({ scene: "two", at: 0 });""");
        var late = Record("""thumbnail({ scene: "two", at: 1.5 });""");
        var first = Record("""thumbnail({ scene: "one" });""");

        // The green rectangle of the second scene is not visible at its start.
        Assert.Equal((0, 0, 0), Center(early));
        Assert.Equal((0, 255, 0), Center(late));
        Assert.Equal((0, 0, 255), Center(first));
    }

    [Fact]
    public void A_time_after_the_end_of_the_scene_gives_the_last_frame_of_that_scene()
    {
        var timeline = Record("""thumbnail({ scene: "one", at: 99 });""");

        Assert.Equal((0, 0, 255), Center(timeline));
    }

    [Fact]
    public void A_thumbnail_of_a_scene_that_does_not_exist_is_an_error_that_names_the_scenes()
    {
        var error = Assert.Throws<ScriptException>(() => Record("""thumbnail({ scene: "three" });"""));

        Assert.Contains("The scene \"three\" of the thumbnail does not exist. The scenes are one, two.", error.Message);
    }

    [Fact]
    public void A_thumbnail_call_with_no_body_no_path_and_no_scene_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("thumbnail(5);"));

        Assert.Contains("thumbnail() needs a body, the path of a picture, or a scene", error.Message);
    }

    [Fact]
    public void A_thumbnail_from_a_picture_file_covers_the_frame()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples");
        var timeline = Record("""thumbnail("assets/title.png");""", folder);
        using var frames = new FrameRenderer(ScriptHost.Record(
            "presentation({ width: 400, height: 200, fps: 10, background: '#000000' });\nscene('a', s => { s.image('assets/title.png', { x: 200, y: 100, width: 400 }); s.wait(1); });", folder));

        // The picture has the shape 16 to 9 and the frame has the shape 2 to 1, thus the picture has the width of the frame.
        Assert.Equal(frames.Render(0).ToArray(), Thumbnails.Pixels(timeline));
        Assert.Contains(Thumbnails.Pixels(timeline)!, value => value is > 40 and < 255);
    }

    [Fact]
    public void The_png_of_a_wide_frame_is_1280_pixels_wide_and_the_png_of_a_tall_frame_is_1280_pixels_high()
    {
        static (int, int) Size(byte[] png)
        {
            using var picture = SkiaSharp.SKBitmap.Decode(png);
            return (picture.Width, picture.Height);
        }
        var wide = ScriptHost.Record($"presentation({{ width: 1920, height: 1080 }});\n{Red}\n{Scenes}");
        var tall = ScriptHost.Record($"presentation({{ width: 1080, height: 1920 }});\n{Red}\n{Scenes}");

        Assert.Equal((1280, 720), Size(Thumbnails.Png(wide)!));
        Assert.Equal((720, 1280), Size(Thumbnails.Png(tall)!));
    }

    [Fact]
    public void A_bundle_keeps_the_thumbnail_as_a_picture()
    {
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(Record(Red), file);
        var plain = Path.Combine(_folder, "plain" + Bundle.Extension);
        Bundle.WriteFile(Record(""), plain);

        var read = Bundle.Read(file);

        Assert.Equal((255, 0, 0), Center(read));
        Assert.Equal(400 * 200 * 4, Thumbnails.Pixels(read)!.Length);
        Assert.Null(Bundle.Read(plain).Thumbnail);
    }

    [Fact]
    public void A_live_presentation_shows_the_thumbnail_until_the_presenter_continues()
    {
        var session = new PreviewSession(() => Record(Red));
        session.Continue();
        session.ShowThumbnail();

        session.Advance(5);
        Assert.True(session.Poster);
        Assert.Equal(0, session.Time);
        session.Back();
        Assert.True(session.Poster);

        Assert.True(Talk.Apply(session, "continue"));
        session.Advance(0.5);

        Assert.False(session.Poster);
        Assert.Equal(0.5, session.Time, 3);
    }

    [Fact]
    public void A_presentation_with_no_thumbnail_starts_with_its_first_scene()
    {
        var session = new PreviewSession(() => Record(""));
        session.Continue();
        session.ShowThumbnail();

        session.Advance(0.5);

        Assert.False(session.Poster);
        Assert.Equal(0.5, session.Time, 3);
    }

    [Fact]
    public void A_jump_to_a_scene_removes_the_thumbnail()
    {
        var session = new PreviewSession(() => Record(Red));
        session.ShowThumbnail();

        session.GoToScene(1, play: false);

        Assert.False(session.Poster);
        Assert.Equal(session.Timeline.Scenes[1].Start, session.Time);
    }

    [Fact]
    public void The_check_has_a_larger_limit_for_the_text_of_a_thumbnail_than_for_the_text_of_a_scene()
    {
        // A text of 40 pixels in a frame of 1080 is large enough for a scene, and too small for a thumbnail.
        var timeline = ScriptHost.Record("""
            presentation({ width: 1920, height: 1080, background: "#000000" });
            thumbnail(s => {
              s.text("Small words", { x: 960, y: 540, size: 40 });
            });
            scene("one", s => { s.text("Small words", { x: 960, y: 540, size: 40 }); s.wait(2); });
            """);

        var finding = Assert.Single(Checker.Check(timeline));

        Assert.Equal(("small", Checker.ThumbnailScene, 3), (finding.Kind, finding.Scene, finding.Line));
        Assert.StartsWith("[small] the thumbnail, node 0, line 3: The text \"Small words\" has a size of 40 pixels. The limit is 48 pixels.", Checker.Format([finding]));
    }

    [Fact]
    public void The_review_tells_if_the_presentation_has_a_thumbnail()
    {
        var with = Record(Red);

        Assert.Contains("Thumbnail (line 2): 1 node.", Review.Text(with, []));
        Assert.Contains("No thumbnail. thumbnail() in the script makes one.", Review.Text(Record(""), []));
    }

    [Fact]
    public void The_thumbnail_command_writes_the_png_and_fails_for_a_script_with_no_thumbnail()
    {
        var script = Script(Deck(Red));
        var picture = Path.Combine(_folder, "cover.png");
        var error = new StringWriter();

        Assert.Equal(0, Cli.Run(["thumbnail", script, "-o", picture], new StringWriter(), new StringWriter()));
        using (var read = SkiaSharp.SKBitmap.Decode(picture)) Assert.Equal((1280, 640), (read.Width, read.Height));

        File.WriteAllText(script, Deck(""));
        Assert.Equal(1, Cli.Run(["thumbnail", script], new StringWriter(), error));
        Assert.Contains("The presentation has no thumbnail.", error.ToString());
    }

    [Fact]
    public void Render_puts_the_thumbnail_into_the_mp4_as_its_cover_and_writes_the_png_beside_the_mp4()
    {
        var script = Script(Deck(Red));
        var video = Path.Combine(_folder, "deck.mp4");
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["render", script], output, new StringWriter()));

        Assert.Contains("deck.png: the thumbnail.", output.ToString());
        using (var picture = SkiaSharp.SKBitmap.Decode(Path.Combine(_folder, "deck.png")))
            Assert.Equal((255, 0, 0), (picture.GetPixel(640, 320).Red, picture.GetPixel(640, 320).Green, picture.GetPixel(640, 320).Blue));

        using var probe = JsonDocument.Parse(Probe($"-v error -show_entries stream=codec_name,codec_type:stream_disposition=attached_pic:format_tags=comment -show_chapters -of json \"{video}\""));
        var streams = probe.RootElement.GetProperty("streams").EnumerateArray()
            .Where(s => s.GetProperty("codec_type").GetString() == "video")
            .Select(s => (s.GetProperty("codec_name").GetString(), s.GetProperty("disposition").GetProperty("attached_pic").GetInt32())).ToArray();
        Assert.Equal([("h264", 0), ("png", 1)], streams.Select(s => (s.Item1 == "mpeg4" ? "h264" : s.Item1, s.Item2)));
        // The MP4 keeps its chapters, and its manifest is in the comment tag.
        Assert.Equal(2, probe.RootElement.GetProperty("chapters").GetArrayLength());
        var manifest = JsonDocument.Parse(probe.RootElement.GetProperty("format").GetProperty("tags").GetProperty("comment").GetString()!);
        Assert.Equal(400, manifest.RootElement.GetProperty("width").GetInt32());
    }

    [Fact]
    public void Render_of_a_script_with_no_thumbnail_writes_no_png_and_no_cover()
    {
        var script = Script(Deck(""));

        Assert.Equal(0, Cli.Run(["render", script], new StringWriter(), new StringWriter()));

        Assert.False(File.Exists(Path.Combine(_folder, "deck.png")));
        Assert.DoesNotContain("png", Probe($"-v error -show_entries stream=codec_name -of csv=p=0 \"{Path.Combine(_folder, "deck.mp4")}\""));
    }
}
