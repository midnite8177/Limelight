using System.Diagnostics;
using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class CaptionTests(MediaFolder media) : IClassFixture<MediaFolder>, IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-caption").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Deck = """
        presentation({ width: 400, height: 200, fps: 10 });
        scene("one", s => {
          s.caption("The first line.", 1.5);
          s.wait(2);
          s.caption("The second line\nhas two rows.");
          s.wait(1);
        });
        scene("two", s => { s.wait(0.5); s.caption("The last line."); s.wait(1.5); });
        """;

    private static Timeline Record(string body) => ScriptHost.Record("scene('one', s => { " + body + " });");

    private static string Run(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return text;
    }

    [Fact]
    public void A_caption_with_a_duration_shows_for_that_duration_and_does_not_move_the_cursor()
    {
        var timeline = Record("s.wait(1); s.caption('Hello', 2); s.wait(5);");

        Assert.Equal([new Caption("Hello", 1, 3)], timeline.Captions);
        Assert.Equal(6, timeline.Duration);
        Assert.Null(timeline.CaptionAt(0.9));
        Assert.Equal("Hello", timeline.CaptionAt(1)!.Text);
        Assert.Null(timeline.CaptionAt(3));
    }

    [Fact]
    public void A_caption_with_no_duration_shows_until_the_subsequent_caption_or_the_end_of_the_scene()
    {
        var timeline = ScriptHost.Record(Deck);

        Assert.Equal(
            [new Caption("The first line.", 0, 1.5), new Caption("The second line\nhas two rows.", 2, 3), new Caption("The last line.", 3.5, 5)],
            timeline.Captions);
    }

    [Fact]
    public void A_caption_stops_where_the_subsequent_caption_starts()
    {
        var timeline = Record("s.caption('One', 5); s.wait(1); s.caption('Two', 1); s.wait(3);");

        Assert.Equal([new Caption("One", 0, 1), new Caption("Two", 1, 2)], timeline.Captions);
    }

    [Fact]
    public void An_empty_caption_stops_the_current_caption()
    {
        var timeline = Record("s.caption('One'); s.wait(1); s.caption(''); s.wait(1);");

        Assert.Equal([new Caption("One", 0, 1)], timeline.Captions);
    }

    [Fact]
    public void A_caption_with_no_duration_shows_until_the_end_of_the_fade_out_of_its_scene()
    {
        var timeline = ScriptHost.Record("scene('one', { fadeOut: 0.5 }, s => { s.caption('Hello'); s.wait(1); });");

        Assert.Equal([new Caption("Hello", 0, 1.5)], timeline.Captions);
    }

    [Fact]
    public void A_caption_that_needs_two_lines_gets_two_lines_of_about_the_same_width()
    {
        using var font = new SkiaSharp.SKFont(Fonts.Default(), 40);
        var text = "The package command writes a player for Windows, for macOS or for Linux.";
        var oneLine = font.MeasureText(text);

        // The wrap width is a little less than the text, thus a plain wrap leaves one word on the second line.
        var plain = TextLayout.Of(text, font, oneLine - 20, 50);
        var balanced = TextLayout.Balanced(text, font, oneLine - 20, 50);

        Assert.Equal(2, plain.Lines.Count);
        Assert.Equal("Linux.", plain.Lines[1]);
        Assert.Equal(2, balanced.Lines.Count);
        var widths = balanced.Lines.Select(line => font.MeasureText(line)).ToArray();
        Assert.InRange(widths[1] / widths[0], 0.6, 1.6);
        Assert.Equal(text, string.Join(" ", balanced.Lines));
    }

    [Fact]
    public void A_caption_that_fits_on_one_line_stays_on_one_line()
    {
        using var font = new SkiaSharp.SKFont(Fonts.Default(), 40);

        var block = TextLayout.Balanced("A short caption.", font, 1000, 50);

        Assert.Equal(["A short caption."], block.Lines);
    }

    [Fact]
    public void A_caption_with_a_duration_of_zero_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.caption('One', 0); s.wait(1);"));

        Assert.Contains("caption()", error.Message);
    }

    [Fact]
    public void The_captions_command_prints_the_srt_format()
    {
        var script = Path.Combine(_folder, "deck.js");
        File.WriteAllText(script, Deck);
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["captions", script], output, new StringWriter()));

        Assert.Equal("""
            1
            00:00:00,000 --> 00:00:01,500
            The first line.

            2
            00:00:02,000 --> 00:00:03,000
            The second line
            has two rows.

            3
            00:00:03,500 --> 00:00:05,000
            The last line.


            """.ReplaceLineEndings("\n"), output.ToString());
    }

    [Fact]
    public void The_captions_command_writes_a_webvtt_file()
    {
        var script = Path.Combine(_folder, "deck.js");
        File.WriteAllText(script, Deck);
        var file = Path.Combine(_folder, "deck.vtt");

        Assert.Equal(0, Cli.Run(["captions", script, "-o", file], new StringWriter(), new StringWriter()));

        var text = File.ReadAllText(file);
        Assert.StartsWith("WEBVTT\n\n00:00:00.000 --> 00:00:01.500\nThe first line.\n\n", text);
        Assert.Contains("00:00:03.500 --> 00:00:05.000\nThe last line.", text);
    }

    [Fact]
    public void Render_writes_the_captions_as_a_subtitle_stream_that_a_video_player_can_read()
    {
        var script = Path.Combine(media.Path, "captions.js");
        File.WriteAllText(script, Deck.Replace("s.wait(2);", "s.audio('beep.wav'); s.wait(2);"));
        var video = Path.Combine(_folder, "out.mp4");

        Assert.Equal(0, Cli.Run(["render", script, "-o", video], new StringWriter(), new StringWriter()));

        using var streams = JsonDocument.Parse(Run("ffprobe", "-v", "error", "-show_entries", "stream=codec_type,codec_name", "-of", "json", video));
        var kinds = streams.RootElement.GetProperty("streams").EnumerateArray()
            .Select(s => s.GetProperty("codec_type").GetString() + ":" + s.GetProperty("codec_name").GetString()).ToArray();
        // An MP4 keeps its chapters in a text track, which ffprobe shows as a data stream.
        Assert.Equal(["video:h264", "audio:aac", "subtitle:mov_text", "data:bin_data"], kinds);

        var subtitles = Run("ffmpeg", "-v", "error", "-i", video, "-map", "0:s", "-f", "srt", "-");
        Assert.Contains("00:00:00,000 --> 00:00:01,500\nThe first line.", subtitles.ReplaceLineEndings("\n"));
        Assert.Contains("00:00:02,000 --> 00:00:03,000\nThe second line\nhas two rows.", subtitles.ReplaceLineEndings("\n"));
        Assert.Contains("00:00:03,500 --> 00:00:05,000\nThe last line.", subtitles.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Render_with_the_captions_option_draws_the_captions_and_writes_no_subtitle_stream()
    {
        var script = Path.Combine(_folder, "deck.js");
        File.WriteAllText(script, Deck);
        var video = Path.Combine(_folder, "out.mp4");

        Assert.Equal(0, Cli.Run(["render", script, "-o", video, "--captions"], new StringWriter(), new StringWriter()));

        Assert.DoesNotContain("subtitle", Run("ffprobe", "-v", "error", "-show_entries", "stream=codec_type", "-of", "csv=p=0", video));
        var frame = Path.Combine(_folder, "frame.png");
        Run("ffmpeg", "-v", "error", "-ss", "0.5", "-i", video, "-frames:v", "1", frame);
        using var bitmap = SkiaSharp.SKBitmap.Decode(File.ReadAllBytes(frame));
        var white = 0;
        for (var y = 150; y < 200; y++)
            for (var x = 0; x < 400; x++)
                if (bitmap.GetPixel(x, y).Red > 200) white++;
        Assert.InRange(white, 40, 4000);
    }

    [Fact]
    public void A_frame_shows_a_caption_only_when_the_captions_are_on_and_only_in_its_time()
    {
        var timeline = ScriptHost.Record(Deck);
        using var renderer = new FrameRenderer(timeline);

        // The count of bright pixels in the bottom part of the frame, where a caption shows.
        int Bright(double time)
        {
            var pixels = renderer.Render(time);
            var count = 0;
            for (var y = 140; y < 200; y++)
                for (var x = 0; x < 400; x++)
                    if (pixels[(y * 400 + x) * 4] > 200) count++;
            return count;
        }

        Assert.Equal(0, Bright(0.5));

        renderer.ShowCaptions = true;
        var oneRow = Bright(0.5);
        Assert.InRange(oneRow, 40, 4000);
        Assert.Equal(0, Bright(1.7));
        Assert.True(Bright(2.5) > oneRow * 1.3, "A caption with two rows has more text than a caption with one row.");
    }

    [Fact]
    public void A_bundle_and_the_manifest_keep_the_captions()
    {
        var script = ScriptHost.Record(Deck);
        Bundle.Write(script, _folder);

        Assert.Equal(script.Captions, Bundle.Read(_folder).Captions);
        Assert.Contains("{\"text\":\"The first line.\",\"start\":0,\"end\":1.5}", Manifest.ToJson(script));
    }
}
