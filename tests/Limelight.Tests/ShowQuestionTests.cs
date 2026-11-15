using System.Net;
using System.Text.Json;
using Limelight.Core;

namespace Limelight.Tests;

public class ShowQuestionTests : IDisposable
{
    private const string Deck = """
        presentation({ width: 400, height: 200, fps: 10, background: "#000000" });
        scene("form", s => {
          s.wait(0.5);
          s.ask("parts", { prompt: "Which parts?", options: ["Rows", "Grid", "Table"], many: true });
          s.wait(0.5);
          s.ask("sure", { scale: 5 });
          s.wait(0.5);
          s.ask("why", { text: true });
          s.wait(0.5);
          s.ask("one", { options: ["Yes", "No"] });
          s.wait(0.5);
        });
        """;

    private readonly StringWriter _output = new();
    private readonly Show _show;
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(10) };

    // Port 0 lets the system select a port, thus two tests do not use the same port.
    public ShowQuestionTests() => _show = new Show(ScriptHost.Record(Deck), _output, port: 0);

    public void Dispose()
    {
        _client.Dispose();
        _show.Dispose();
    }

    private JsonElement State() =>
        JsonDocument.Parse(_client.GetStringAsync(_show.Server.LocalUrl + "state").GetAwaiter().GetResult()).RootElement;

    private HttpStatusCode PostTo(string address) => _client.PostAsync(address, null).GetAwaiter().GetResult().StatusCode;

    private HttpStatusCode Post(string path) => PostTo(_show.Server.LocalUrl + path);

    private void Answer(string json) => Assert.Equal(HttpStatusCode.OK, Post("answer?v=" + Uri.EscapeDataString(json)));

    private JsonElement[] Answers() =>
    [
        .. _output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonDocument.Parse(line).RootElement)
            .Where(e => e.GetProperty("event").GetString() == "answer"),
    ];

    private void Play(double seconds = 1)
    {
        for (var i = 0; i < Math.Round(seconds * 10); i++) Assert.True(_show.Step(0.1));
    }

    [Fact]
    public void A_question_is_a_hold_mark_with_a_name_a_kind_and_the_line_of_the_script()
    {
        var timeline = ScriptHost.Record(Deck);

        Assert.Equal(["parts", "sure", "why", "one"], timeline.Questions.Select(q => q.Name));
        Assert.Equal(["options", "scale", "text", "options"], timeline.Questions.Select(q => q.Kind));
        Assert.Equal((4, true, "Which parts?"), (timeline.Questions[0].Line, timeline.Questions[0].Many, timeline.Questions[0].Prompt));
        Assert.All(timeline.Questions, q => Assert.Contains(timeline.Marks, m => m.Kind == MarkKind.Hold && m.Time == q.Time));
        Assert.Same(timeline.Questions[1], timeline.QuestionAt(timeline.Questions[1].Time));
    }

    [Fact]
    public void The_state_gives_the_page_the_question_that_the_playback_waits_at()
    {
        Assert.Equal(JsonValueKind.Null, State().TryGetProperty("question", out var none) ? none.ValueKind : JsonValueKind.Null);

        Play();

        var question = State().GetProperty("question");
        Assert.Equal(("parts", "options", true), (question.GetProperty("name").GetString(), question.GetProperty("kind").GetString(), question.GetProperty("many").GetBoolean()));
        Assert.Equal(["Rows", "Grid", "Table"], question.GetProperty("options").EnumerateArray().Select(o => o.GetString()));
    }

    [Fact]
    public void Each_kind_of_answer_is_a_line_with_the_name_and_the_value_and_the_playback_continues()
    {
        Play();
        Answer("""["Table","Rows"]""");
        Play();
        Answer("4");
        Play();
        Answer("\"Because a table is clear & short.\"");
        Play();
        Answer("\"No\"");
        Play();

        var answers = Answers();
        Assert.Equal(["parts", "sure", "why", "one"], answers.Select(a => a.GetProperty("name").GetString()));
        // The options of an answer have the sequence of the question.
        Assert.Equal(["Rows", "Table"], answers[0].GetProperty("value").EnumerateArray().Select(v => v.GetString()));
        Assert.Equal(4, answers[1].GetProperty("value").GetInt32());
        Assert.Equal("Because a table is clear & short.", answers[2].GetProperty("value").GetString());
        Assert.Equal("No", answers[3].GetProperty("value").GetString());
        Assert.Equal((6, "form"), (answers[1].GetProperty("line").GetInt32(), answers[1].GetProperty("scene").GetString()));
        Assert.False(answers[0].TryGetProperty("key", out _));
        Assert.True(_show.Ended);
        Assert.Equal(4, _show.Answers.Count);
    }

    [Theory]
    [InlineData("""["Rows","Other"]""")]
    [InlineData("[]")]
    [InlineData("\"Rows\"")]
    [InlineData("7")]
    [InlineData("not json")]
    public void An_answer_that_does_not_fit_the_question_is_not_an_answer_and_the_playback_waits(string json)
    {
        Play();
        Answer(json);
        Play(0.3);

        Assert.Empty(_show.Answers);
        Assert.Equal("parts", _show.Question?.Name);
    }

    [Fact]
    public void An_answer_while_the_playback_is_not_at_a_question_has_no_effect()
    {
        Answer("4");
        Play(0.2);

        Assert.Empty(_show.Answers);
    }

    [Fact]
    public void The_viewer_can_go_on_with_no_answer()
    {
        Play();
        Assert.Equal(HttpStatusCode.OK, Post("next"));
        Play();

        Assert.Empty(_show.Answers);
        Assert.Equal("sure", _show.Question?.Name);
    }

    [Fact]
    public void An_answer_that_is_too_long_and_an_answer_to_the_phone_remote_are_not_commands()
    {
        Assert.Equal(HttpStatusCode.NotFound, Post("answer?v=" + new string('a', 3200)));
        using var remote = new RemoteServer(port: 0);
        Assert.Equal(HttpStatusCode.NotFound, PostTo(remote.LocalUrl + "answer?v=4"));
    }

    [Theory]
    [InlineData("""s.ask("a", {});""", "one kind")]
    [InlineData("""s.ask("a", { options: ["x", "y"], scale: 5 });""", "one kind")]
    [InlineData("""s.ask("a", { options: ["x"] });""", "2 to 8")]
    [InlineData("""s.ask("a", { options: ["x", "x"] });""", "different")]
    [InlineData("""s.ask("a", { scale: 1 });""", "2 to 10")]
    [InlineData("""s.ask("a b", { text: true });""", "name")]
    [InlineData("""s.ask("a", { text: true, many: true });""", "many")]
    [InlineData("""s.ask("a", { text: true }); s.wait(1); s.ask("a", { scale: 3 });""", "two questions")]
    public void A_question_that_is_not_correct_is_an_error(string call, string message)
    {
        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record($"scene('s', s => {{ {call} s.wait(1); }});"));

        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void A_bundle_keeps_the_questions()
    {
        var folder = Directory.CreateTempSubdirectory("limelight-ask").FullName;
        try
        {
            var file = Path.Combine(folder, "deck.limelight");
            Bundle.Write(ScriptHost.Record(Deck), file);

            var read = Bundle.Read(file);

            Assert.Equal(["parts", "sure", "why", "one"], read.Questions.Select(q => q.Name));
            Assert.Equal((5, true), (read.Questions[1].Scale, read.Questions[0].Many));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
