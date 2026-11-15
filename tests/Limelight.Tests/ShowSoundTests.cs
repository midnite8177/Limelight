using System.Diagnostics;
using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class ShowSoundTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-sound").FullName;
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(20) };

    public ShowSoundTests()
    {
        var start = new ProcessStartInfo("ffmpeg") { UseShellExecute = false };
        foreach (var argument in (string[])["-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=440:duration=6", Path.Combine(_folder, "tone.wav")]) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        process.WaitForExit();
    }

    public void Dispose()
    {
        _client.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    // Port 0 lets the system select a port, thus two tests do not use the same port.
    private Show Start(string audio) => new(ScriptHost.Record(
        $$"""
        presentation({ width: 400, height: 200, fps: 10 });
        scene("one", s => { {{audio}} s.wait(3); });
        """, _folder), new StringWriter(), port: 0);

    private JsonElement State(Show show) => JsonDocument.Parse(_client.GetStringAsync(show.Server.LocalUrl + "state").GetAwaiter().GetResult()).RootElement;

    [Fact]
    public void The_state_tells_the_page_if_the_presentation_has_audio()
    {
        using var sound = Start("""s.audio("tone.wav");""");
        using var silent = Start("");
        sound.Step(0.1);
        silent.Step(0.1);

        Assert.True(State(sound).GetProperty("sound").GetBoolean());
        Assert.False(State(silent).GetProperty("sound").GetBoolean());
    }

    [Fact]
    public async Task A_page_that_asks_for_the_audio_gets_the_samples_of_the_mix_at_half_of_its_rate()
    {
        using var show = Start("""s.audio("tone.wav");""");
        show.Step(0.1);
        Assert.False(show.Server.Listening);

        using var response = await _client.GetAsync(show.Server.LocalUrl + "audio", HttpCompletionOption.ResponseHeadersRead);
        await using var stream = await response.Content.ReadAsStreamAsync();
        for (var i = 0; i < 100 && !show.Server.Listening; i++) await Task.Delay(20);
        Assert.True(show.Server.Listening);

        // One second of the presentation is one second of audio: two channels of 16 bits at the rate of the page.
        for (var i = 0; i < 10; i++) show.Step(0.1);
        var wanted = RemoteServer.PageSampleRate * 4 * 9 / 10;
        var data = new byte[wanted];
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await stream.ReadExactlyAsync(data, limit.Token);

        var loudest = Enumerable.Range(0, data.Length / 2).Max(i => Math.Abs((int)BitConverter.ToInt16(data, i * 2)));
        Assert.True(loudest > 1000, $"{loudest}");
        Assert.Equal(24000, RemoteServer.PageSampleRate);
    }

    [Fact]
    public async Task A_show_with_audio_that_waits_for_its_viewer_starts_at_the_start_command()
    {
        using var show = new Show(ScriptHost.Record("""
            presentation({ width: 400, height: 200, fps: 10 });
            scene("one", s => { s.audio("tone.wav"); s.wait(1); });
            """, _folder), new StringWriter(), port: 0) { WaitForViewer = true };

        // A request of the page does not start a presentation with audio.
        show.Step(0.1);
        Assert.True(State(show).GetProperty("sound").GetBoolean());
        for (var i = 0; i < 20; i++) show.Step(0.1);
        Assert.False(show.Started);
        Assert.False(show.Ended);
        Assert.True(State(show).GetProperty("ready").GetBoolean());

        (await _client.PostAsync(show.Server.LocalUrl + "start", null)).EnsureSuccessStatusCode();
        for (var i = 0; i < 20; i++) show.Step(0.1);

        Assert.True(show.Started);
        Assert.True(show.Ended);
        Assert.False(State(show).GetProperty("ready").GetBoolean());
    }

    [Fact]
    public async Task The_show_mixes_no_audio_after_the_page_closes_the_connection()
    {
        using var show = Start("""s.audio("tone.wav");""");
        using (var response = await _client.GetAsync(show.Server.LocalUrl + "audio", HttpCompletionOption.ResponseHeadersRead))
        {
            for (var i = 0; i < 100 && !show.Server.Listening; i++) await Task.Delay(20);
            Assert.True(show.Server.Listening);
        }

        for (var i = 0; i < 300 && show.Server.Listening; i++)
        {
            show.Step(0.01);
            await Task.Delay(20);
        }

        Assert.False(show.Server.Listening);
    }
}
