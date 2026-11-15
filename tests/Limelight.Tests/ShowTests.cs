using System.Net;
using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class ShowTests : IDisposable
{
    private readonly StringWriter _output = new();
    private readonly Show _show;
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(10) };

    public ShowTests()
    {
        // Port 0 lets the system select a port, thus two tests do not use the same port.
        _show = new Show(ScriptHost.Record("""
            presentation({ width: 400, height: 200, fps: 10, background: "#000000", state: { score: 0 } });
            scene("ask", s => { s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#0000ff" }); s.wait(1); s.choice({ a: "red", b: "green" }); });
            scene("red", s => { s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#ff0000" }); s.wait(1); s.goTo("end"); });
            scene("green", s => { s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#00ff00" }); s.wait(1); });
            scene("end", s => { s.wait(1); });
            """), _output, port: 0);
    }

    public void Dispose()
    {
        _client.Dispose();
        _show.Dispose();
    }

    private HttpResponseMessage Get(string path) => _client.GetAsync(_show.Server.LocalUrl + path).GetAwaiter().GetResult();

    private void Post(string path) => Assert.Equal(HttpStatusCode.OK, _client.PostAsync(_show.Server.LocalUrl + path, null).GetAwaiter().GetResult().StatusCode);

    private HttpResponseMessage Fetch(string address) => _client.GetAsync(address).GetAwaiter().GetResult();

    private static byte[] Bytes(HttpResponseMessage response) => response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();

    private static string Text(HttpResponseMessage response) => response.Content.ReadAsStringAsync().GetAwaiter().GetResult();

    private JsonElement[] Events() => [.. _output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonDocument.Parse(line).RootElement)];

    private void Play(double seconds)
    {
        for (var i = 0; i < Math.Round(seconds * 10); i++) Assert.True(_show.Step(0.1));
    }

    [Fact]
    public void The_playback_starts_with_no_command_and_waits_at_the_choice()
    {
        Play(2);

        var state = JsonDocument.Parse(Text(Get("state"))).RootElement;
        Assert.Equal(0, state.GetProperty("scene").GetInt32());
        Assert.Equal(["a", "b"], state.GetProperty("choices").EnumerateObject().Select(c => c.Name));
        Assert.False(state.GetProperty("ended").GetBoolean());
        var first = Assert.Single(Events());
        Assert.Equal(("scene", "ask"), (first.GetProperty("event").GetString(), first.GetProperty("name").GetString()));
    }

    [Fact]
    public void An_answer_of_the_viewer_is_a_line_with_the_scene_the_key_and_the_scene_that_follows()
    {
        Play(2);
        Post("choose/b");
        Play(0.1);

        var answer = Events().Single(e => e.GetProperty("event").GetString() == "answer");
        Assert.Equal(("ask", "b", "green"), (answer.GetProperty("scene").GetString(), answer.GetProperty("key").GetString(), answer.GetProperty("goes").GetString()));
        Assert.Equal(2, answer.GetProperty("line").GetInt32());
        Assert.Equal(0, answer.GetProperty("state").GetProperty("score").GetDouble());
        Assert.Equal(new ShowAnswer("ask", 2, "b", "green"), Assert.Single(_show.Answers));
        Assert.Contains(Events(), e => e.GetProperty("event").GetString() == "scene" && e.GetProperty("name").GetString() == "green");
    }

    [Fact]
    public void A_key_that_the_choice_does_not_have_is_not_an_answer()
    {
        Play(2);
        Post("choose/z");
        Play(0.2);

        Assert.Empty(_show.Answers);
    }

    [Fact]
    public void The_frame_of_the_viewer_is_a_jpeg_of_the_scene()
    {
        Play(0.5);

        var response = Get("frame");

        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        using var picture = SkiaSharp.SKBitmap.Decode(Bytes(response));
        Assert.Equal((400, 200), (picture.Width, picture.Height));
        Assert.True(picture.GetPixel(200, 100).Blue > 200 && picture.GetPixel(200, 100).Red < 60);
    }

    [Fact]
    public async Task The_stream_sends_each_new_frame_on_one_connection()
    {
        Play(0.2);
        using var response = await _client.GetAsync(_show.Server.LocalUrl + "stream", HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal("multipart/x-mixed-replace", response.Content.Headers.ContentType?.MediaType);
        await using var stream = await response.Content.ReadAsStreamAsync();
        var data = new List<byte>();
        var buffer = new byte[65536];

        // The count of the pictures in the data: each JPEG starts with the same three bytes.
        int Pictures() => Enumerable.Range(0, Math.Max(0, data.Count - 2)).Count(i => data[i] == 0xff && data[i + 1] == 0xd8 && data[i + 2] == 0xff);
        async Task Read(int pictures)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (Pictures() < pictures) data.AddRange(buffer.AsSpan(0, await stream.ReadAsync(buffer, limit.Token)).ToArray());
        }

        await Read(1);
        // The scene that follows the choice has a different picture.
        Play(2);
        Post("choose/a");
        Thread.Sleep(50);
        Play(0.3);
        await Read(2);

        Assert.True(Pictures() >= 2);
    }

    [Fact]
    public void A_show_that_waits_for_its_viewer_starts_the_playback_at_the_first_request()
    {
        using var show = new Show(ScriptHost.Record("""
            presentation({ width: 400, height: 200, fps: 10 });
            scene("one", s => { s.wait(1); });
            scene("two", s => { s.wait(1); });
            """), new StringWriter(), port: 0) { WaitForViewer = true };

        for (var i = 0; i < 30; i++) show.Step(0.1);
        Assert.False(show.Ended);

        Fetch(show.Server.LocalUrl + "state");
        for (var i = 0; i < 30; i++) show.Step(0.1);
        Assert.True(show.Ended);
    }

    [Fact]
    public async Task The_next_frame_has_its_number_and_a_request_for_a_later_frame_waits_for_it()
    {
        Play(0.2);
        var first = await _client.GetAsync(_show.Server.LocalUrl + "next?after=-1");
        Assert.Equal("image/jpeg", first.Content.Headers.ContentType?.MediaType);
        var number = int.Parse(Assert.Single(first.Headers.GetValues("X-Frame")));
        Assert.Contains("X-Frame", Assert.Single(first.Headers.GetValues("Access-Control-Expose-Headers")));
        using (var picture = SkiaSharp.SKBitmap.Decode(await first.Content.ReadAsByteArrayAsync())) Assert.Equal(400, picture.Width);

        // The scene that follows the choice has a different picture, which is the next frame.
        var waits = _client.GetAsync(_show.Server.LocalUrl + $"next?after={number}");
        await Task.Delay(300);
        Assert.False(waits.IsCompleted);
        Play(2);
        Post("choose/a");
        await Task.Delay(60);
        Play(0.3);
        var second = await waits.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(int.Parse(Assert.Single(second.Headers.GetValues("X-Frame"))) > number);
        Assert.True((await second.Content.ReadAsByteArrayAsync()).Length > 100);
    }

    [Fact]
    public void The_state_tells_the_page_that_the_presentation_is_at_its_end()
    {
        Play(2);
        Post("choose/a");
        Play(4);

        Assert.True(_show.Ended);
        Assert.True(JsonDocument.Parse(Text(Get("state"))).RootElement.GetProperty("ended").GetBoolean());
    }

    [Fact]
    public void The_done_command_ends_the_show_with_a_line_that_has_all_the_answers()
    {
        Play(2);
        Post("choose/a");
        Play(0.3);
        Post("done");

        Assert.False(_show.Step(0.1));

        var done = Events()[^1];
        Assert.Equal("done", done.GetProperty("event").GetString());
        Assert.Equal("a", Assert.Single(done.GetProperty("answers").EnumerateArray()).GetProperty("key").GetString());
    }

    [Fact]
    public void A_page_with_no_origin_can_use_the_server_of_a_viewer()
    {
        var ping = Get("ping");

        Assert.Equal("limelight", Text(ping));
        Assert.Equal("*", Assert.Single(ping.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("*", Assert.Single(Get("state").Headers.GetValues("Access-Control-Allow-Origin")));
        using var remote = new RemoteServer(port: 0);
        Assert.Equal(HttpStatusCode.NotFound, Fetch(remote.LocalUrl + "ping").StatusCode);
    }

    [Fact]
    public void The_page_has_the_port_and_the_code_of_the_server_and_the_shape_of_the_frame()
    {
        var page = _show.Page;

        // The page for a chat is small: it finds the server and loads the page of the viewer into a frame.
        Assert.Contains($":{_show.Server.Port}/{_show.Server.Code}/", page);
        Assert.Contains("100vw * 200 / 400", page);
        Assert.Contains("<iframe", page);
        Assert.DoesNotContain("__", page);
        Assert.True(page.Length < 3000, $"{page.Length}");
        var viewer = Text(Get(""));
        Assert.Contains("aspect-ratio: 400 / 200", viewer);
        Assert.Contains("id=\"next\"", viewer);
        // A browser that opens the page directly gets a dark page, because no chat gives it colors.
        Assert.Contains("background: var(--background, #0e1116)", viewer);
        Assert.Contains("color-scheme: dark", viewer);
        Assert.DoesNotContain("__", viewer);
    }

    [Fact]
    public void The_ready_line_gives_the_address_and_the_file_of_the_page()
    {
        _show.Ready("/tmp/page.html");

        var ready = Events()[0];
        Assert.Equal(("ready", "/tmp/page.html"), (ready.GetProperty("event").GetString(), ready.GetProperty("page").GetString()));
        Assert.Equal(_show.Server.LocalUrl, ready.GetProperty("localUrl").GetString());
        Assert.Equal(["ask", "red", "green", "end"], ready.GetProperty("scenes").EnumerateArray().Select(s => s.GetString()));
    }

    [Fact]
    public void The_run_function_stops_at_its_time_limit_with_a_timeout_line()
    {
        _show.Run(TimeSpan.FromSeconds(0.3));

        Assert.Equal("timeout", Events()[^1].GetProperty("event").GetString());
    }
}
