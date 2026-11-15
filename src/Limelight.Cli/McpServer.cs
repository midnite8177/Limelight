using System.Text.Json;
using System.Text.Json.Nodes;
using Limelight.Core;

/// <summary>
/// A Model Context Protocol server on the standard input and the standard output. It gives the commands of Limelight
/// to an LLM as tools. Each message is one line of JSON-RPC 2.0. A tool runs the same code as the command with its
/// name, thus a tool and a command give the same result.
/// </summary>
public static class McpServer
{
    private static readonly string[] Versions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    private sealed record Tool(string Name, string Description, (string Name, string Type, string Description, bool Required)[] Inputs, Func<JsonObject, string, string[]> Arguments, bool Image = false);

    private static readonly Tool[] Tools =
    [
        new("guide", "Read this first. How to write a Limelight script: the procedure, the rules for a good result, and the usual faults.", [], (_, _) => ["guide"]),
        new("types", "The TypeScript declarations of the script API: each function and each option.", [], (_, _) => ["types"]),
        new("review", "One report of a presentation: each scene with its line, its duration and its marks, the pace, and the result of the check. Also gives a picture with one frame for each scene and each wait. Run it after you write or change a script.",
            [("script", "string", "The path of the script file.", true)],
            (a, image) => ["review", Text(a, "script"), "-o", image], Image: true),
        new("check", "Find layout faults with no picture: text outside the frame, text that covers other text, small text, low contrast. Each fault has the line of the script.",
            [("script", "string", "The path of the script file.", true)],
            (a, _) => ["check", Text(a, "script")]),
        new("diff", "Compare a script with an earlier version, scene by scene. Gives the scenes that changed, and a picture with the old frame and the new frame of each one. Run it after each change.",
            [("script", "string", "The path of the script file.", true), ("base", "string", "A git commit or a different script file. The default is HEAD.", false)],
            (a, image) => ["diff", Text(a, "script"), "--base", Text(a, "base", "HEAD"), "-o", image], Image: true),
        new("frame", "The picture of the presentation at one time, at full size.",
            [("script", "string", "The path of the script file.", true), ("at", "number", "The time in seconds.", true)],
            (a, image) => ["frame", Text(a, "script"), "--at", Text(a, "at"), "-o", image], Image: true),
        new("inspect", "With a time: the values of each node at that time, with the line of the script that made the node. With no time: the scenes, the marks and the duration.",
            [("script", "string", "The path of the script file.", true), ("at", "number", "The time in seconds.", false)],
            (a, _) => a["at"] is null ? ["inspect", Text(a, "script")] : ["inspect", Text(a, "script"), "--at", Text(a, "at")]),
        new("outline", "Write a first script from a Markdown outline. A heading becomes a scene, and a list, a code block and an image each become the content of a scene.",
            [("outline", "string", "The path of the Markdown file.", true), ("script", "string", "The path of the script file to write. The default is the outline path with the extension .js.", false), ("force", "boolean", "True to replace a script that exists.", false)],
            (a, _) => ["outline", Text(a, "outline"), .. a["script"] is null ? (string[])[] : ["-o", Text(a, "script")], .. a["force"]?.GetValue<bool>() == true ? (string[])["--force"] : []]),
        new("show", "Show a presentation to one person and get the answers. The tool plays the script with no window and returns at once with JSON: \"html\" is a small page for a chat that shows HTML (show that page to the person exactly as it is), \"url\" is the address for a browser, and \"address\" and \"next\" are the arguments of show_events. Ask with s.ask() or s.choice() in the script. For a presentation that grows, end the script with more(); and change the script file while the show plays. One show plays at a time: a new show stops the show before it.",
            [("script", "string", "The path of the script file.", true), ("minutes", "number", "The show stops by itself after this time. The default is 30.", false)],
            (_, _) => []),
        new("show_events", "Wait for the next event of the viewer of a show, and return it: an answer, a question of the viewer, waiting (the viewer is at the end of a script with more();), reloaded or error (the result of a change of the script), done or timeout (the show ended), or quiet (no event in the time of the wait: call the tool again). The last line is {\"next\": count}: give that count as \"after\" in the next call.",
            [("address", "string", "The address from the show tool.", true), ("after", "number", "The count of events that you have. The default is 0.", false), ("seconds", "number", "The longest wait. The default is 45.", false)],
            (a, _) => ["events", Text(a, "address"), "--after", Text(a, "after", "0"), "--timeout", (Seconds(a) / 60).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)]),
        new("show_stop", "Stop the show that plays.", [], (_, _) => []),
        new("render", "Render the presentation to an MP4 file.",
            [("script", "string", "The path of the script file.", true), ("output", "string", "The path of the MP4 file. The default is the script path with the extension .mp4.", false)],
            (a, _) => ["render", Text(a, "script"), .. a["output"] is null ? (string[])[] : ["-o", Text(a, "output")]]),
    ];

    private static double Seconds(JsonObject arguments) =>
        arguments["seconds"] is JsonValue value && value.TryGetValue<double>(out var seconds) && seconds > 0 ? Math.Min(seconds, 600) : 45;

    private static readonly JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // The show that plays, and the signal that stops it. The server process plays it on a thread of its own.
    private static Show? _show;
    private static CancellationTokenSource? _stop;
    private static readonly object ShowGate = new();

    /// <summary>Stops the show that plays, if there is one.</summary>
    private static bool StopShow()
    {
        lock (ShowGate)
        {
            if (_show is null) return false;
            _stop?.Cancel();
            _show.Dispose();
            (_show, _stop) = (null, null);
            return true;
        }
    }

    /// <summary>Starts a show on a thread and returns the page for a chat and the address for the events, as JSON.</summary>
    private static string StartShow(JsonObject arguments)
    {
        var script = Text(arguments, "script");
        if (!Bundle.IsBundle(script) && !File.Exists(script)) throw new ScriptException($"\"{script}\" is not a script file and not a bundle.");
        var minutes = arguments["minutes"] is JsonValue value && value.TryGetValue<double>(out var given) && given > 0 ? given : 30;
        StopShow();
        Timeline Load() => Bundle.IsBundle(script)
            ? Bundle.Read(script)
            : ScriptHost.Record(File.ReadAllText(script), Path.GetDirectoryName(Path.GetFullPath(script)), typeScript: TypeScript.IsTypeScript(script));
        // Port 0 lets the system select a port, thus a show of a different program does not stop this show.
        var show = new Show(Load, TextWriter.Null, port: 0, script: Bundle.IsBundle(script) ? null : script) { WaitForViewer = true };
        var stop = new CancellationTokenSource();
        lock (ShowGate) (_show, _stop) = (show, stop);
        show.Ready(null);
        new Thread(() =>
        {
            try
            {
                show.Run(TimeSpan.FromMinutes(minutes), stop.Token);
                // A program that asks for the events gets the last event before the server stops.
                if (!stop.IsCancellationRequested) Thread.Sleep(1500);
            }
            catch (Exception e) when (e is ObjectDisposedException or IOException or InvalidOperationException)
            {
                // The stop tool closed the show while it played.
            }
            finally
            {
                lock (ShowGate)
                    if (ReferenceEquals(_show, show))
                    {
                        show.Dispose();
                        (_show, _stop) = (null, null);
                    }
            }
        }) { IsBackground = true, Name = "Limelight show" }.Start();
        // The page is HTML for a reader that is an LLM, thus its characters stay as they are and do not become codes.
        return JsonSerializer.Serialize(new { url = show.Server.Url, address = show.Server.LocalUrl, next = 1, html = show.Page }, Plain);
    }

    /// <summary>Reads requests until the input ends, and writes one line for each response.</summary>
    public static int Run(TextReader input, TextWriter output)
    {
        try
        {
            return Serve(input, output);
        }
        finally
        {
            StopShow();
        }
    }

    private static int Serve(TextReader input, TextWriter output)
    {
        while (input.ReadLine() is { } line)
        {
            if (line.Trim().Length == 0) continue;
            JsonObject? response;
            try
            {
                response = Handle(JsonNode.Parse(line)!.AsObject());
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException or NullReferenceException)
            {
                response = Error(null, -32700, $"The message is not a valid request: {e.Message}");
            }
            if (response is null) continue;
            output.WriteLine(response.ToJsonString());
            output.Flush();
        }
        return 0;
    }

    /// <summary>The response to one request, or null for a notification, which gets no response.</summary>
    private static JsonObject? Handle(JsonObject request)
    {
        var id = request["id"]?.DeepClone();
        var method = request["method"]?.GetValue<string>() ?? "";
        if (id is null) return null;

        switch (method)
        {
            case "initialize":
                var asked = request["params"]?["protocolVersion"]?.GetValue<string>();
                return Result(id, new JsonObject
                {
                    ["protocolVersion"] = asked is not null && Versions.Contains(asked) ? asked : Versions[0],
                    ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                    ["serverInfo"] = new JsonObject { ["name"] = "limelight", ["version"] = typeof(McpServer).Assembly.GetName().Version?.ToString() ?? "1.0" },
                    ["instructions"] = "Limelight makes a presentation from a JavaScript script. Call the guide tool first. After you write or change a script, call review, look at its picture, and correct each fault. To show a thing to a person and get an answer, call show, show its page in the chat, and call show_events.",
                });
            case "ping":
                return Result(id, new JsonObject());
            case "tools/list":
                return Result(id, new JsonObject { ["tools"] = new JsonArray([.. Tools.Select(Describe)]) });
            case "tools/call":
                var name = request["params"]?["name"]?.GetValue<string>();
                if (Tools.FirstOrDefault(t => t.Name == name) is not { } tool) return Error(id, -32602, $"The tool \"{name}\" does not exist.");
                return Result(id, Call(tool, request["params"]?["arguments"] as JsonObject ?? []));
            default:
                return Error(id, -32601, $"The method \"{method}\" does not exist.");
        }
    }

    private static JsonNode Describe(Tool tool) => new JsonObject
    {
        ["name"] = tool.Name,
        ["description"] = tool.Description,
        ["inputSchema"] = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject(tool.Inputs.Select(i => KeyValuePair.Create<string, JsonNode?>(i.Name, new JsonObject { ["type"] = i.Type, ["description"] = i.Description }))),
            ["required"] = new JsonArray([.. tool.Inputs.Where(i => i.Required).Select(i => (JsonNode)i.Name)]),
        },
    };

    /// <summary>Runs the command of a tool. The result has the text of the command, and the picture if the tool makes one.</summary>
    private static JsonObject Call(Tool tool, JsonObject arguments)
    {
        var image = Path.Combine(Path.GetTempPath(), $"limelight-mcp-{Guid.NewGuid():N}.png");
        var output = new StringWriter();
        var error = new StringWriter();
        try
        {
            if (tool.Inputs.FirstOrDefault(i => i.Required && arguments[i.Name] is null) is { Name: { } missing })
                return Content($"The tool {tool.Name} needs the argument \"{missing}\".", null, failed: true);
            if (tool.Name == "show") return Content(StartShow(arguments), null, failed: false);
            if (tool.Name == "show_stop") return Content(StopShow() ? "The show stopped." : "No show plays.", null, failed: false);
            var exit = tool.Name == "guide" ? Guide(output) : Cli.Run(tool.Arguments(arguments, image), output, error);
            var text = (output.ToString().Trim() + "\n" + error.ToString().Trim()).Trim();
            // The exit code of the check command is 1 for a finding, which is a result and not a failure of the tool.
            var failed = exit != 0 && error.ToString().Trim().Length > 0;
            return Content(text.Replace(image, "the picture in this result"), tool.Image && File.Exists(image) ? File.ReadAllBytes(image) : null, failed);
        }
        catch (Exception e) when (e is ScriptException or InvalidOperationException or IOException or FormatException)
        {
            return Content(e.Message, null, failed: true);
        }
        finally
        {
            File.Delete(image);
        }
    }

    private static int Guide(TextWriter output)
    {
        output.Write(ScriptHost.Guide());
        return 0;
    }

    private static JsonObject Content(string text, byte[]? png, bool failed)
    {
        var content = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = text } };
        if (png is not null) content.Add(new JsonObject { ["type"] = "image", ["data"] = Convert.ToBase64String(png), ["mimeType"] = "image/png" });
        return new JsonObject { ["content"] = content, ["isError"] = failed };
    }

    private static string Text(JsonObject arguments, string name, string fallback = "") => arguments[name] switch
    {
        null => fallback,
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        var other => other.ToJsonString(),
    };

    private static JsonObject Result(JsonNode id, JsonNode result) => new() { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };

    private static JsonObject Error(JsonNode? id, int code, string message) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = message } };
}
