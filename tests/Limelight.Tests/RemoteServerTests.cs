using System.Net;
using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class RemoteServerTests : IDisposable
{
    // Port 0 lets the system select a port, thus two tests do not use the same port.
    private readonly RemoteServer _server = new(port: 0);
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(10) };

    public void Dispose()
    {
        _client.Dispose();
        _server.Dispose();
    }

    private static PreviewSession Session() => new(() => ScriptHost.Record("""
        presentation({ width: 400, height: 200, fps: 10 });
        scene("one", s => { s.note("The note of scene one."); s.text("One", { x: 200, y: 100 }); s.wait(1); s.choice({ a: "two", b: "one" }); });
        scene("two", s => { s.text("Two", { x: 200, y: 100 }); s.wait(1); });
        """));

    private HttpResponseMessage Get(string path) => _client.GetAsync(_server.LocalUrl + path).GetAwaiter().GetResult();

    private HttpResponseMessage Post(string path) => _client.PostAsync(_server.LocalUrl + path, null).GetAwaiter().GetResult();

    private static string Text(HttpResponseMessage response) => response.Content.ReadAsStringAsync().GetAwaiter().GetResult();

    [Fact]
    public void The_address_has_a_code_and_a_request_with_a_different_code_gets_no_content()
    {
        Assert.Matches(@"^http://[\d.]+:\d+/[0-9a-f]{12}/$", _server.Url);
        Assert.False(_server.Used);

        var wrong = _client.GetAsync(_server.LocalUrl.Replace(_server.LocalUrl.Split('/')[3], "000000000000")).GetAwaiter().GetResult();
        var none = _client.GetAsync($"http://127.0.0.1:{_server.Port}/").GetAwaiter().GetResult();

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (wrong.StatusCode, none.StatusCode));
        Assert.False(_server.Used);
    }

    [Fact]
    public void The_page_is_for_a_phone_and_asks_for_the_state()
    {
        var response = Get("");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("name=\"viewport\"", Text(response));
        Assert.Contains("fetch(\"state\")", Text(response));
        Assert.True(_server.Used);
    }

    [Fact]
    public void The_state_has_the_note_the_scenes_and_the_keys_of_a_choice()
    {
        var session = Session();
        session.Continue();
        session.Advance(2);
        _server.Publish(RemoteState.From(session, TimeSpan.FromSeconds(75), new DateTime(2026, 1, 2, 14, 5, 0)));

        var state = JsonDocument.Parse(Text(Get("state"))).RootElement;

        Assert.Equal((0, "The note of scene one.", true, 75, "14:05"),
            (state.GetProperty("scene").GetInt32(), state.GetProperty("note").GetString(), state.GetProperty("waits").GetBoolean(), state.GetProperty("seconds").GetInt32(), state.GetProperty("clock").GetString()));
        Assert.Equal(["one", "two"], state.GetProperty("scenes").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal("two", state.GetProperty("choices").GetProperty("a").GetString());
    }

    [Fact]
    public void The_frame_is_a_small_jpeg_and_a_new_frame_has_a_new_number()
    {
        Assert.Equal(HttpStatusCode.NotFound, Get("frame").StatusCode);
        var session = Session();
        using var frames = new FrameRenderer(session.Timeline);

        _server.PublishFrame(frames.Render(0.5), 400, 200);
        _server.Publish(RemoteState.From(session, TimeSpan.Zero, DateTime.Now));

        var response = Get("frame");
        var bytes = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        using var picture = SkiaSharp.SKBitmap.Decode(bytes);
        Assert.Equal((640, 320), (picture.Width, picture.Height));
        Assert.Equal(1, JsonDocument.Parse(Text(Get("state"))).RootElement.GetProperty("frame").GetInt32());
    }

    [Fact]
    public void A_command_from_the_phone_waits_for_the_window()
    {
        Assert.False(_server.TryRead(out _));

        Assert.Equal("ok", Text(Post("next")));
        Post("back");
        Post("scene/1");
        Post("choose/a");
        Post("clock");

        var commands = new List<RemoteCommand>();
        while (_server.TryRead(out var command)) commands.Add(command);
        Assert.Equal([new("next"), new("back"), new("scene", "1"), new("choose", "a"), new("clock")], commands);
    }

    [Fact]
    public void A_command_that_the_server_does_not_know_and_an_argument_with_other_characters_are_not_commands()
    {
        Assert.Equal(HttpStatusCode.NotFound, Post("quit").StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, Post("scene/..%2F..").StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, Post("scene").StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, Get("next").StatusCode);
        Assert.False(_server.TryRead(out _));
    }

    [Fact]
    public void The_commands_of_the_remote_move_the_session_as_the_keys_do()
    {
        var session = Session();
        session.Continue();
        session.Advance(2);
        Assert.NotNull(session.Choice);

        Assert.True(session.Choose(new RemoteCommand("choose", "a").Argument));

        Assert.Equal("two", session.Scene?.Name);
    }

    [Fact]
    public void The_picture_of_the_code_is_a_white_square_with_the_address_below_it()
    {
        var (pixels, width, height) = _server.Overlay();

        Assert.Equal(width * height * 4, pixels.Length);
        Assert.Equal(height, width + 110);
        // The corner is white, and the code has black modules.
        Assert.Equal((255, 255, 255), (pixels[0], pixels[1], pixels[2]));
        Assert.Contains(Enumerable.Range(0, width * width).Select(i => pixels[i * 4]), value => value == 0);
    }
}
