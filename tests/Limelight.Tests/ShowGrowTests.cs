using System.Net;
using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class ShowGrowTests : IDisposable
{
    private const string Head = """presentation({ width: 400, height: 200, fps: 10, background: "#000000", state: { score: 0 } });""" + "\n";
    private const string One = """scene("one", s => { s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#0000ff" }); s.wait(1); s.addState({ score: 2 }); s.waitForInput(); });""" + "\n";
    private const string Two = """scene("two", s => { s.rect({ x: 200, y: 100, width: 400, height: 200, fill: "#ff0000" }); s.wait(1); s.waitForInput(); });""" + "\n";
    private const string Three = """scene("three", s => { s.wait(1); });""" + "\n";

    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-grow").FullName;
    private readonly StringWriter _output = new();
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(40) };
    private string _script = Head + One + "more();";
    private Show? _show;

    public void Dispose()
    {
        _client.Dispose();
        _show?.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    // Port 0 lets the system select a port, thus two tests do not use the same port.
    private Show Start() => _show = new Show(() => ScriptHost.Record(_script), _output, port: 0);

    private JsonElement[] Events(string name) =>
    [
        .. _output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonDocument.Parse(line).RootElement)
            .Where(e => e.GetProperty("event").GetString() == name),
    ];

    private static void Play(Show show, double seconds = 1.5)
    {
        for (var i = 0; i < Math.Round(seconds * 10); i++) Assert.True(show.Step(0.1));
    }

    private byte[] Bytes(string path) => _client.GetByteArrayAsync(_show!.Server.LocalUrl + path).GetAwaiter().GetResult();

    private static bool Done(Task task, double seconds) => task.Wait(TimeSpan.FromSeconds(seconds));

    private static string Result(Task<string> task) => task.GetAwaiter().GetResult();

    private string Get(string path) => _client.GetStringAsync(_show!.Server.LocalUrl + path).GetAwaiter().GetResult();

    private void Post(string path) => Assert.Equal(HttpStatusCode.OK, _client.PostAsync(_show!.Server.LocalUrl + path, null).GetAwaiter().GetResult().StatusCode);

    [Fact]
    public void A_session_that_runs_a_longer_script_keeps_the_place_the_wait_and_the_state_of_the_viewer()
    {
        var script = Head + One;
        var session = new PreviewSession(() => ScriptHost.Record(script)) { SkipStill = true };
        session.Continue();
        for (var i = 0; i < 20; i++) session.Advance(0.1);
        Assert.True(session.Holding);
        Assert.Equal(2, session.State["score"]);
        var time = session.Time;

        // The new scene is before the scene of the viewer, thus that scene has a later time.
        script = Head + Three + One + Two;
        Assert.True(session.Extend());

        Assert.Equal(time + 1, session.Time, 6);
        Assert.True(session.Holding);
        Assert.Equal(2, session.State["score"]);
        session.Continue();
        for (var i = 0; i < 5; i++) session.Advance(0.1);
        Assert.Equal("two", session.Scene?.Name);
    }

    [Fact]
    public void A_script_with_an_error_does_not_change_the_session()
    {
        var script = Head + One;
        var session = new PreviewSession(() => ScriptHost.Record(script));
        var timeline = session.Timeline;

        script = Head + One + "scene(";

        Assert.False(session.Extend());
        Assert.Same(timeline, session.Timeline);
        Assert.NotNull(session.Error);
    }

    [Fact]
    public void A_viewer_at_the_end_of_a_script_with_more_waits_for_the_next_scene()
    {
        var show = Start();
        Play(show);

        // The wait at the end of the last scene is the end, because nothing follows it.
        Assert.True(show.Pending);
        Assert.True(JsonDocument.Parse(Get("state")).RootElement.GetProperty("pending").GetBoolean());
        Play(show, 0.5);
        Assert.Equal("one", Assert.Single(Events("waiting")).GetProperty("scene").GetString());
        Assert.False(ScriptHost.Record(Head + One).More);
    }

    [Fact]
    public void A_new_scene_plays_for_a_viewer_who_waited_and_the_end_is_the_end_with_no_more_call()
    {
        var show = Start();
        Play(show);
        Assert.True(show.Pending);

        _script = Head + One + Two;
        Assert.True(show.Reload());
        Play(show, 0.3);
        // The server takes a new frame only after some time.
        Thread.Sleep(60);
        Play(show, 0.1);

        var reloaded = Assert.Single(Events("reloaded"));
        Assert.Equal(["one", "two"], reloaded.GetProperty("scenes").EnumerateArray().Select(s => s.GetString()));
        Assert.False(reloaded.GetProperty("more").GetBoolean());
        Assert.False(show.Pending);
        Assert.Contains(Events("scene"), e => e.GetProperty("name").GetString() == "two");
        using var picture = SkiaSharp.SKBitmap.Decode(Bytes("frame"));
        Assert.True(picture.GetPixel(200, 100).Red > 200 && picture.GetPixel(200, 100).Blue < 60);

        Play(show);
        Assert.True(show.Ended);
        Assert.False(show.Pending);
    }

    [Fact]
    public void A_question_at_the_end_of_a_script_with_more_closes_after_its_answer()
    {
        _script = Head + """scene("ask", s => { s.wait(1); s.ask("next", { options: ["a", "b"] }); });""" + "\nmore();";
        var show = Start();
        Play(show);
        Assert.Equal("next", show.Question?.Name);

        Post("answer?v=" + Uri.EscapeDataString("\"b\""));
        Play(show, 0.3);

        Assert.Null(show.Question);
        Assert.True(show.Pending);
        Assert.Equal("b", Assert.Single(show.Answers).Value);
    }

    [Fact]
    public void The_page_offers_new_scenes_to_a_viewer_who_waits_and_a_command_goes_to_the_first_of_them()
    {
        // The viewer waits at a question in the last scene. The new scenes are before that scene, thus the
        // viewer comes back to the question after them.
        const string ask = """scene("ask", s => { s.wait(1); s.ask("next", { options: ["a", "b"] }); s.wait(1); });""" + "\n";
        _script = Head + One + ask;
        var show = Start();
        Play(show);
        Post("next");
        Play(show);
        Assert.Equal("next", show.Question?.Name);
        Assert.Null(show.Added);

        _script = Head + One + Two + Three + ask;
        Assert.True(show.Reload());
        Play(show, 0.2);

        Assert.Equal((2, 1), show.Added);
        Assert.Equal("next", show.Question?.Name);
        var added = JsonDocument.Parse(Get("state")).RootElement.GetProperty("added");
        Assert.Equal((2, 1), (added.GetProperty("count").GetInt32(), added.GetProperty("first").GetInt32()));
        Assert.Equal(["two", "three"], Events("reloaded")[0].GetProperty("added").EnumerateArray().Select(s => s.GetString()));

        Post("scene/1");
        Play(show, 0.3);

        Assert.Null(show.Added);
        Assert.Null(show.Question);
        Assert.Equal("two", Events("scene")[^1].GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(Get("state")).RootElement.GetProperty("added").ValueKind);
    }

    [Fact]
    public void A_viewer_who_goes_into_the_new_scene_by_the_playback_gets_no_offer()
    {
        var show = Start();
        Play(show);
        Assert.True(show.Pending);

        _script = Head + One + Two;
        Assert.True(show.Reload());

        Assert.Null(show.Added);
    }

    [Fact]
    public void A_script_with_an_error_gives_an_error_line_and_the_presentation_does_not_change()
    {
        var show = Start();
        Play(show, 0.3);

        _script = Head + One + "scene(";
        Assert.False(show.Reload());
        Play(show, 0.3);

        Assert.Contains("line", Assert.Single(Events("error")).GetProperty("message").GetString());
        Assert.Empty(Events("reloaded"));
    }

    [Fact]
    public void A_question_of_the_viewer_is_a_line_with_the_scene_and_the_text()
    {
        var show = Start();
        Play(show, 0.5);
        Post("question?v=" + Uri.EscapeDataString("\"Why is it blue?\""));
        Play(show, 0.2);

        var question = Assert.Single(Events("question"));
        Assert.Equal(("one", "Why is it blue?", 2), (question.GetProperty("scene").GetString(), question.GetProperty("text").GetString(), question.GetProperty("line").GetInt32()));
    }

    [Fact]
    public void The_events_address_gives_the_events_after_a_count_and_waits_for_a_new_event()
    {
        var show = Start();
        Play(show, 0.3);

        var first = JsonDocument.Parse(Get("events?after=0")).RootElement;
        var count = first.GetProperty("next").GetInt32();
        Assert.Equal(count, first.GetProperty("events").GetArrayLength());
        Assert.Equal("scene", first.GetProperty("events")[0].GetProperty("event").GetString());
        Assert.Equal(0, JsonDocument.Parse(Get($"events?after={count}")).RootElement.GetProperty("events").GetArrayLength());
        Assert.Equal(1, JsonDocument.Parse(Get($"events?after={count - 1}")).RootElement.GetProperty("events").GetArrayLength());

        // A request that waits gets the event at the moment that the show has it.
        var waits = Task.Run(() => Get($"events?after={count}&wait=20"));
        Thread.Sleep(300);
        Assert.False(waits.IsCompleted);
        Post("question?v=" + Uri.EscapeDataString("\"Now?\""));
        Play(show, 0.2);
        Assert.True(Done(waits, 10));
        Assert.Equal("question", JsonDocument.Parse(Result(waits)).RootElement.GetProperty("events")[0].GetProperty("event").GetString());
    }

    [Fact]
    public void The_events_command_prints_the_event_that_ends_the_wait_and_the_next_count()
    {
        var show = Start();
        Play(show, 0.3);
        Post("question?v=" + Uri.EscapeDataString("\"Why?\""));
        Play(show, 0.2);
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["events", show.Server.LocalUrl], output, new StringWriter()));

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Contains(lines, line => line.Contains("\"event\":\"question\"") && line.Contains("Why?"));
        Assert.Equal($"{{\"next\":{JsonDocument.Parse(Get("events?after=0")).RootElement.GetProperty("next").GetInt32()}}}", lines[^1]);
    }

    [Fact]
    public void The_events_command_tells_that_the_show_is_closed()
    {
        var show = Start();
        var address = show.Server.LocalUrl;
        show.Dispose();
        _show = null;
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["events", address, "--after", "3"], output, new StringWriter()));

        Assert.Equal(["{\"event\":\"closed\"}", "{\"next\":3}"], output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    [Fact]
    public void A_show_that_runs_loads_the_script_again_when_the_file_changes()
    {
        var file = Path.Combine(_folder, "deck.js");
        File.WriteAllText(file, Head + One + "more();");
        using var show = new Show(() => ScriptHost.Record(File.ReadAllText(file)), _output, port: 0, script: file);
        using var stop = new CancellationTokenSource();
        var runs = Task.Run(() => show.Run(TimeSpan.FromSeconds(30), stop.Token));

        File.WriteAllText(file, Head + One + Two + "more();");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(5));
        var end = DateTime.UtcNow.AddSeconds(15);
        while (Events("reloaded").Length == 0 && DateTime.UtcNow < end) Thread.Sleep(50);
        stop.Cancel();
        Done(runs, 10);

        Assert.True(Assert.Single(Events("reloaded")).GetProperty("more").GetBoolean());
    }
}
