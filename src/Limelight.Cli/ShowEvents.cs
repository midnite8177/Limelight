using System.Globalization;
using System.Text.Json;

/// <summary>
/// The events command: it waits for the next event of the viewer of a show command and prints it. A program that
/// makes a presentation, such as an LLM, uses it to wait for an answer while the show command runs.
/// </summary>
internal static class ShowEvents
{
    /// <summary>The events that end the wait. An event that only tells the scene of the viewer does not end it.</summary>
    private static readonly string[] Wake = ["answer", "question", "waiting", "reloaded", "error", "done", "timeout"];

    public static int Run(string[] args, TextWriter output)
    {
        string? Option(string name) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        var address = args[1].TrimEnd('/') + "/";
        var after = int.TryParse(Option("--after"), out var count) && count >= 0 ? count : 0;
        var minutes = double.TryParse(Option("--timeout"), NumberStyles.Float, CultureInfo.InvariantCulture, out var given) && given > 0 ? given : 9;
        var end = DateTime.UtcNow + TimeSpan.FromMinutes(minutes);
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
        while (DateTime.UtcNow < end)
        {
            JsonElement answer;
            try
            {
                answer = JsonDocument.Parse(client.GetStringAsync($"{address}events?after={after}&wait=20").GetAwaiter().GetResult()).RootElement;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
            {
                output.WriteLine("{\"event\":\"closed\"}");
                output.WriteLine($"{{\"next\":{after}}}");
                return 0;
            }
            var events = answer.GetProperty("events").EnumerateArray().ToArray();
            after = answer.GetProperty("next").GetInt32();
            if (!events.Any(e => Wake.Contains(e.GetProperty("event").GetString()))) continue;
            foreach (var one in events) output.WriteLine(one.GetRawText());
            output.WriteLine($"{{\"next\":{after}}}");
            return 0;
        }
        output.WriteLine("{\"event\":\"quiet\"}");
        output.WriteLine($"{{\"next\":{after}}}");
        return 0;
    }
}
