using System.Diagnostics;
using System.Text.Json;
using Limelight.Core;
using SkiaSharp;

namespace Limelight.Tests;

public class SmallFeatureTests(MediaFolder media) : IClassFixture<MediaFolder>, IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-small").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Header = "presentation({ width: 200, height: 100, fps: 10 });\n";

    private const string OnlyDeck = Header + """
        scene('one', s => {
          s.rect({ x: 50, y: 50, width: 40, height: 40, fill: '#ff0000', only: 'live' });
          s.rect({ x: 150, y: 50, width: 40, height: 40, fill: '#0000ff', only: 'video' });
          s.rect({ x: 100, y: 50, width: 20, height: 20, fill: '#00ff00' });
          s.wait(1);
        });
        """;

    private static (int R, int G, int B) Pixel(ReadOnlySpan<byte> pixels, int x, int y) =>
        (pixels[(y * 200 + x) * 4], pixels[(y * 200 + x) * 4 + 1], pixels[(y * 200 + x) * 4 + 2]);

    private string Script(string text)
    {
        var path = Path.Combine(_folder, "deck.js");
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void The_manifest_gives_the_fades_of_an_audio_clip()
    {
        var timeline = ScriptHost.Record(Header + "scene('one', s => { s.audio('beep.wav', { fadeIn: 0.25, fadeOut: 0.5 }); s.audio('beep.wav'); s.wait(1); });", media.Path);

        var audio = JsonDocument.Parse(Manifest.ToJson(timeline)).RootElement.GetProperty("audio");

        Assert.Equal(0.25, audio[0].GetProperty("fadeIn").GetDouble());
        Assert.Equal(0.5, audio[0].GetProperty("fadeOut").GetDouble());
        Assert.False(audio[1].TryGetProperty("fadeIn", out _));
    }

    [Theory]
    [InlineData(new string[0], 4 * 488 + 8, 3)]
    [InlineData(new[] { "--columns", "6" }, 6 * 488 + 8, 2)]
    [InlineData(new[] { "--columns", "6", "--cell", "320" }, 6 * 328 + 8, 2)]
    [InlineData(new[] { "--columns", "2", "--cell", "100" }, 2 * 108 + 8, 6)]
    public void The_sheet_command_sets_the_columns_and_the_cell_width(string[] options, int width, int rows)
    {
        var image = Path.Combine(_folder, "sheet.png");

        Assert.Equal(0, Cli.Run(["sheet", Script(Header + "scene('one', s => { s.wait(6); });"), "--count", "12", "-o", image, .. options], new StringWriter(), new StringWriter()));

        using var bitmap = SKBitmap.Decode(File.ReadAllBytes(image));
        var cell = options.Contains("--cell") ? int.Parse(options[^1]) : 480;
        Assert.Equal(width, bitmap.Width);
        Assert.Equal(8 + rows * (cell / 2 + 28 + 8), bitmap.Height);
    }

    [Fact]
    public void A_sheet_option_that_is_not_a_number_gives_an_error()
    {
        var error = new StringWriter();

        Assert.Equal(1, Cli.Run(["sheet", Script(Header + "scene('one', s => { s.wait(1); });"), "--columns", "many"], new StringWriter(), error));
        Assert.Contains("many", error.ToString());
    }

    [Fact]
    public void A_node_for_one_output_shows_only_in_that_output()
    {
        var timeline = ScriptHost.Record(OnlyDeck);
        using var video = new FrameRenderer(timeline);
        using var live = new FrameRenderer(timeline) { Live = true };

        var videoFrame = video.Render(0);
        Assert.Equal((0, 0, 0), Pixel(videoFrame, 50, 50));
        Assert.Equal((0, 0, 255), Pixel(videoFrame, 150, 50));
        Assert.Equal((0, 255, 0), Pixel(videoFrame, 100, 50));

        var liveFrame = live.Render(0);
        Assert.Equal((255, 0, 0), Pixel(liveFrame, 50, 50));
        Assert.Equal((0, 0, 0), Pixel(liveFrame, 150, 50));
        Assert.Equal((0, 255, 0), Pixel(liveFrame, 100, 50));
    }

    [Fact]
    public void A_group_for_one_output_hides_its_nodes_in_the_other_output()
    {
        var timeline = ScriptHost.Record(Header + "scene('one', s => { const g = s.group({ x: 100, y: 50, only: 'live' }); g.rect({ fill: '#ff0000' }); s.wait(1); });");
        using var video = new FrameRenderer(timeline);
        using var live = new FrameRenderer(timeline) { Live = true };

        Assert.Equal((0, 0, 0), Pixel(video.Render(0), 100, 50));
        Assert.Equal((255, 0, 0), Pixel(live.Render(0), 100, 50));
    }

    [Fact]
    public void The_rendered_mp4_does_not_show_a_node_for_the_live_presentation()
    {
        var video = Path.Combine(_folder, "out.mp4");
        var frame = Path.Combine(_folder, "frame.png");

        Assert.Equal(0, Cli.Run(["render", Script(OnlyDeck), "-o", video], new StringWriter(), new StringWriter()));

        var start = new ProcessStartInfo("ffmpeg") { UseShellExecute = false };
        foreach (var argument in (string[])["-v", "error", "-i", video, "-frames:v", "1", frame]) start.ArgumentList.Add(argument);
        using (var process = Process.Start(start)!) process.WaitForExit();
        using var bitmap = SKBitmap.Decode(File.ReadAllBytes(frame));
        Assert.True(bitmap.GetPixel(50, 50).Red < 40);
        Assert.True(bitmap.GetPixel(150, 50).Blue > 200);
    }

    [Fact]
    public void The_frame_command_shows_the_mp4_view_and_the_live_option_shows_the_live_view()
    {
        var script = Script(OnlyDeck);
        var image = Path.Combine(_folder, "frame.png");

        Cli.Run(["frame", script, "--at", "0", "-o", image], new StringWriter(), new StringWriter());
        using (var bitmap = SKBitmap.Decode(File.ReadAllBytes(image))) Assert.True(bitmap.GetPixel(50, 50).Red < 40);

        Cli.Run(["frame", script, "--at", "0", "--live", "-o", image], new StringWriter(), new StringWriter());
        using (var bitmap = SKBitmap.Decode(File.ReadAllBytes(image))) Assert.True(bitmap.GetPixel(50, 50).Red > 200);
    }

    [Fact]
    public void A_bundle_and_the_inspect_output_keep_the_output_of_a_node()
    {
        var script = ScriptHost.Record(OnlyDeck);
        Bundle.Write(script, _folder);

        Assert.Equal([NodeOnly.Live, NodeOnly.Video, NodeOnly.Both], Bundle.Read(_folder).Scenes[0].Nodes.Select(n => n.Only));
        var nodes = JsonDocument.Parse(Manifest.StateJson(script, 0)).RootElement.GetProperty("nodes");
        Assert.Equal("live", nodes[0].GetProperty("only").GetString());
        Assert.False(nodes[2].TryGetProperty("only", out _));
    }

    [Fact]
    public void An_output_name_that_does_not_exist_gives_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record("scene('one', s => { s.rect({ only: 'print' }); });"));

        Assert.Contains("print", error.Message);
    }
}
