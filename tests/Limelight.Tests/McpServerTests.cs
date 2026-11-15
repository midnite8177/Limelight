using System.Text.Json;
using System.Text.RegularExpressions;
using Limelight.Core;

namespace Limelight.Tests;

public class McpServerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-mcp").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Deck = "presentation({ width: 400, height: 200, fps: 10 });\nscene('one', s => {\n  s.text('A text at the edge', { x: 390, y: 100 });\n  s.wait(3);\n});\n";

    /// <summary>Sends requests to the server and returns the result of each response, by the id of its request.</summary>
    private static Dictionary<int, JsonElement> Send(params object[] requests)
    {
        var input = string.Join("\n", requests.Select(r => JsonSerializer.Serialize(r)));
        var output = new StringWriter();
        Assert.Equal(0, McpServer.Run(new StringReader(input), output));
        return output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonDocument.Parse(line).RootElement)
            .ToDictionary(response => response.GetProperty("id").GetInt32());
    }

    private static object Call(int id, string tool, object arguments) =>
        new { jsonrpc = "2.0", id, method = "tools/call", @params = new { name = tool, arguments } };

    private string Script()
    {
        var script = Path.Combine(_folder, "deck.js");
        File.WriteAllText(script, Deck);
        return script;
    }

    [Fact]
    public void The_server_answers_the_start_of_a_session_and_gives_no_answer_to_a_notification()
    {
        var responses = Send(
            new { jsonrpc = "2.0", id = 1, method = "initialize", @params = new { protocolVersion = "2024-11-05", capabilities = new { }, clientInfo = new { name = "test", version = "1" } } },
            new { jsonrpc = "2.0", method = "notifications/initialized" },
            new { jsonrpc = "2.0", id = 2, method = "ping" },
            new { jsonrpc = "2.0", id = 3, method = "no/such/method" });

        Assert.Equal([1, 2, 3], responses.Keys.Order());
        var result = responses[1].GetProperty("result");
        Assert.Equal("2024-11-05", result.GetProperty("protocolVersion").GetString());
        Assert.Equal("limelight", result.GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.True(result.GetProperty("capabilities").TryGetProperty("tools", out _));
        Assert.Equal(-32601, responses[3].GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public void The_server_lists_each_tool_with_its_arguments()
    {
        var tools = Send(new { jsonrpc = "2.0", id = 1, method = "tools/list" })[1].GetProperty("result").GetProperty("tools").EnumerateArray().ToArray();

        Assert.Equal(["guide", "types", "review", "check", "diff", "frame", "inspect", "outline", "show", "show_events", "show_stop", "render"], tools.Select(t => t.GetProperty("name").GetString()));
        var frame = tools.Single(t => t.GetProperty("name").GetString() == "frame").GetProperty("inputSchema");
        Assert.Equal("number", frame.GetProperty("properties").GetProperty("at").GetProperty("type").GetString());
        Assert.Equal(["script", "at"], frame.GetProperty("required").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public void The_list_of_tools_and_the_instructions_are_small_for_the_context_of_an_llm()
    {
        var answers = Send(
            new { jsonrpc = "2.0", id = 1, method = "initialize", @params = new { protocolVersion = "2025-06-18" } },
            new { jsonrpc = "2.0", id = 2, method = "tools/list" });

        // A client gives this text to the LLM in each session, also in a session that does not use Limelight.
        Assert.True(answers[2].GetProperty("result").GetProperty("tools").GetRawText().Length < 4600);
        Assert.True(answers[1].GetProperty("result").GetProperty("instructions").GetString()!.Length < 320);
    }

    [Fact]
    public void The_review_tool_gives_the_report_and_a_picture()
    {
        var content = Send(Call(1, "review", new { script = Script() }))[1].GetProperty("result").GetProperty("content").EnumerateArray().ToArray();

        Assert.Contains("1. \"one\" (line 2)", content[0].GetProperty("text").GetString());
        Assert.Contains("[outside] scene \"one\"", content[0].GetProperty("text").GetString());
        Assert.Equal(("image", "image/png"), (content[1].GetProperty("type").GetString(), content[1].GetProperty("mimeType").GetString()));
        // A PNG file starts with these bytes.
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], Convert.FromBase64String(content[1].GetProperty("data").GetString()!)[..4]);
    }

    [Fact]
    public void A_finding_of_the_check_tool_is_a_result_and_a_script_that_does_not_exist_is_an_error()
    {
        var responses = Send(Call(1, "check", new { script = Script() }), Call(2, "check", new { script = Path.Combine(_folder, "none.js") }), Call(3, "check", new { }), Call(4, "none", new { }));

        Assert.False(responses[1].GetProperty("result").GetProperty("isError").GetBoolean());
        Assert.Contains("line 3", responses[1].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
        Assert.True(responses[2].GetProperty("result").GetProperty("isError").GetBoolean());
        Assert.Contains("needs the argument \"script\"", responses[3].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Equal(-32602, responses[4].GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public void The_frame_tool_and_the_inspect_tool_accept_a_time_as_a_number()
    {
        var responses = Send(Call(1, "frame", new { script = Script(), at = 1.5 }), Call(2, "inspect", new { script = Script(), at = 1.5 }), Call(3, "inspect", new { script = Script() }));

        Assert.Equal("image", responses[1].GetProperty("result").GetProperty("content")[1].GetProperty("type").GetString());
        Assert.Contains("\"line\": 3", responses[2].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Contains("\"scenes\":", responses[3].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public void The_show_tool_plays_a_script_and_the_events_tool_gives_the_answer_of_the_viewer()
    {
        var script = Path.Combine(_folder, "ask.js");
        File.WriteAllText(script, "presentation({ width: 400, height: 200, fps: 10 });\nscene('ask', s => { s.wait(0.5); s.ask('sure', { scale: 5 }); s.wait(0.5); });\n");
        var output = new StringWriter();
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        // The requests come one after the other, as from a program that waits for each response.
        var pipe = new System.IO.Pipelines.Pipe();
        using var requests = new StreamWriter(pipe.Writer.AsStream()) { AutoFlush = true };
        var server = Task.Run(() => McpServer.Run(new StreamReader(pipe.Reader.AsStream()), output));
        JsonElement Answer(int id)
        {
            for (var i = 0; i < 400; i++)
            {
                var found = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonDocument.Parse(line).RootElement)
                    .Where(response => response.GetProperty("id").GetInt32() == id).ToArray();
                if (found.Length > 0) return found[0].GetProperty("result");
                Thread.Sleep(50);
            }
            throw new TimeoutException($"The server gave no response to the request {id}.");
        }

        requests.WriteLine(JsonSerializer.Serialize(Call(1, "show", new { script, minutes = 1 })));
        var shown = Answer(1).GetProperty("content")[0].GetProperty("text").GetString()!;
        // The page in the result is HTML that a reader can read: no character of it is a code.
        Assert.Contains("<iframe id=\\\"limelight\\\"", shown);
        Assert.DoesNotContain("\\u003C", shown);
        var show = JsonDocument.Parse(shown).RootElement;
        var address = show.GetProperty("address").GetString()!;
        Assert.Contains("<iframe", show.GetProperty("html").GetString());
        Assert.Matches(@"^http://127\.0\.0\.1:\d+/[0-9a-f]{12}/$", address);

        // The page of the viewer starts the playback, and the viewer gives the answer at the question.
        Assert.True(Wait(() => client.GetStringAsync(address + "state").GetAwaiter().GetResult().Contains("\"sure\"")));
        Post(client, address + "answer?v=4");
        requests.WriteLine(JsonSerializer.Serialize(Call(2, "show_events", new { address, after = 1, seconds = 20 })));
        var events = Answer(2).GetProperty("content")[0].GetProperty("text").GetString()!;
        Assert.Contains("\"event\":\"answer\"", events);
        Assert.Contains("\"value\":4", events);
        Assert.Matches(@"\{""next"":\d+\}$", events);

        requests.WriteLine(JsonSerializer.Serialize(Call(3, "show_stop", new { })));
        Assert.Equal("The show stopped.", Answer(3).GetProperty("content")[0].GetProperty("text").GetString());
        requests.WriteLine(JsonSerializer.Serialize(Call(4, "show_stop", new { })));
        Assert.Equal("No show plays.", Answer(4).GetProperty("content")[0].GetProperty("text").GetString());
        requests.Close();
        Assert.True(Ended(server));
    }

    private static void Post(HttpClient client, string address) => client.PostAsync(address, null).GetAwaiter().GetResult().EnsureSuccessStatusCode();

    private static bool Ended(Task task) => task.Wait(TimeSpan.FromSeconds(10));

    private static bool Wait(Func<bool> test)
    {
        for (var i = 0; i < 200; i++)
        {
            try
            {
                if (test()) return true;
            }
            catch (HttpRequestException)
            {
                // The server of the show is not ready.
            }
            Thread.Sleep(50);
        }
        return false;
    }

    [Fact]
    public void A_show_of_a_script_that_does_not_exist_is_an_error_of_the_tool()
    {
        var result = Send(Call(1, "show", new { script = Path.Combine(_folder, "none.js") }))[1].GetProperty("result");

        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Contains("is not a script file", result.GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public void The_guide_tool_and_the_guide_command_give_the_guide()
    {
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["guide"], output, new StringWriter()));

        Assert.StartsWith("# How to write a Limelight script", output.ToString());
        Assert.Equal(output.ToString().Trim(), Send(Call(1, "guide", new { }))[1].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public void The_script_for_a_show_in_the_guide_runs_and_has_a_question_and_no_fault()
    {
        var script = Regex.Matches(ScriptHost.Guide(), "```js\n(.*?)```", RegexOptions.Singleline)[1].Groups[1].Value;

        var timeline = ScriptHost.Record(script);

        Assert.Equal(["title", "designs", "question"], timeline.Scenes.Select(s => s.Name));
        Assert.Equal(("design", "options"), (timeline.Questions[0].Name, timeline.Questions[0].Kind));
        Assert.True(timeline.More);
        Assert.Empty(Checker.Check(timeline));
    }

    [Fact]
    public void The_agents_command_gives_the_text_that_points_an_llm_to_the_guide_and_to_the_show()
    {
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["agents"], output, new StringWriter()));

        Assert.Contains("limelight guide", output.ToString());
        Assert.Contains("limelight show", output.ToString());
        Assert.Contains("Show a presentation to a person", ScriptHost.Guide());
    }

    [Fact]
    public void The_script_in_the_guide_runs_and_has_no_fault()
    {
        var script = Regex.Match(ScriptHost.Guide(), "```js\n(.*?)```", RegexOptions.Singleline).Groups[1].Value;

        var timeline = ScriptHost.Record(script);

        Assert.Equal(["title", "why", "custom"], timeline.Scenes.Select(s => s.Name));
        Assert.Empty(Checker.Check(timeline));
        Assert.DoesNotContain("shows", Review.Text(timeline, []).Split("Pace:")[1].Split("Check:")[0]);
    }
}
