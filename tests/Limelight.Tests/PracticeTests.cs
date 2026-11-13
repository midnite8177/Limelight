using Limelight.Core;

namespace Limelight.Tests;

public class PracticeTests
{
    private const string Deck = """
        presentation({ width: 400, height: 200, fps: 10SETTINGS });
        scene("one", { target: 60 }, s => { s.text("One", { x: 200, y: 100 }); s.wait(1); s.waitForInput(); });
        scene("two", s => { s.text("Two", { x: 200, y: 100 }); s.wait(1); s.waitForInput(); });
        scene("three", s => { s.text("Three", { x: 200, y: 100 }); s.wait(1); });
        """;

    private static Timeline Record(string settings = "") => ScriptHost.Record(Deck.Replace("SETTINGS", settings));

    private static PresenterState State(Timeline timeline, int scene, double elapsed, double inScene)
    {
        var session = new PreviewSession(() => timeline);
        session.Seek(timeline.Scenes[scene].Start + 0.5);
        return PresenterState.From(session, TimeSpan.FromSeconds(elapsed), new DateTime(2026, 1, 2, 14, 5, 0), TimeSpan.FromSeconds(inScene));
    }

    [Fact]
    public void A_scene_has_a_target_and_the_talk_time_gives_an_equal_part_to_each_scene_with_no_target()
    {
        Assert.Equal([60, 0, 0], Record().Scenes.Select(s => s.Target));
        Assert.Equal([60, 120, 120], Record(", talkTime: 300").Scenes.Select(s => s.Target));
        // A talk time that the targets use up gives no part to the other scenes.
        Assert.Equal([60, 0, 0], Record(", talkTime: 50").Scenes.Select(s => s.Target));
    }

    [Fact]
    public void The_state_has_the_time_in_the_scene_and_its_target()
    {
        var state = State(Record(), 0, 42, 42);

        Assert.Equal((42, 60, 0), (state.SceneSeconds, state.Target, state.Late));
    }

    [Fact]
    public void A_presenter_who_uses_more_than_the_target_of_a_scene_is_behind_the_plan()
    {
        var timeline = Record(", talkTime: 300");

        Assert.Equal(15, State(timeline, 0, 75, 75).Late);
        // The presenter came to the second scene 15 seconds late and used 30 seconds of its 120 seconds.
        Assert.Equal(15, State(timeline, 1, 105, 30).Late);
        // The presenter left the first scene after 40 seconds, thus 20 seconds ahead of the plan.
        Assert.Equal(-20, State(timeline, 1, 50, 10).Late);
    }

    [Fact]
    public void A_presentation_with_no_target_has_no_plan()
    {
        var state = State(ScriptHost.Record(Deck.Replace("SETTINGS", "").Replace("{ target: 60 }, ", "")), 0, 42, 42);

        Assert.Equal((0, null), (state.Target, state.Late));
    }

    [Fact]
    public void The_presenter_view_draws_a_different_picture_when_the_presenter_is_behind()
    {
        using var view = new PresenterView(Record(", talkTime: 300"));

        var onTime = view.Draw(new PresenterState(0, "", "Play", false, 30, "14:05", 30, 60, 0)).ToArray();
        var behind = view.Draw(new PresenterState(0, "", "Play", false, 30, "14:05", 30, 60, 40)).ToArray();
        var none = view.Draw(new PresenterState(0, "", "Play", false, 30, "14:05")).ToArray();

        Assert.False(onTime.SequenceEqual(behind));
        Assert.False(onTime.SequenceEqual(none));
    }

    [Fact]
    public void The_report_of_a_practice_has_the_time_in_each_scene_against_its_target()
    {
        var report = Practice.Report(Record(", talkTime: 300"), new Dictionary<int, double> { [0] = 95.4, [1] = 61 });

        Assert.Equal(
            "The time in each scene:\n  1. one: 1:35 of 1:00, 0:35 more than the target\n  2. two: 1:01 of 2:00\n  Total: 2:36 of 5:00",
            report);
    }

    [Fact]
    public void A_bundle_and_the_remote_keep_the_target()
    {
        var folder = Directory.CreateTempSubdirectory("limelight-practice").FullName;
        try
        {
            var file = Path.Combine(folder, "deck" + Bundle.Extension);
            Bundle.WriteFile(Record(", talkTime: 300"), file);
            var read = Bundle.Read(file);
            using var server = new RemoteServer(port: 0);
            var session = new PreviewSession(() => read);

            server.Publish(RemoteState.From(session, TimeSpan.FromSeconds(75), DateTime.Now, TimeSpan.FromSeconds(75)));
            using var client = new HttpClient();
            var state = System.Text.Json.JsonDocument.Parse(client.GetStringAsync(server.LocalUrl + "state").GetAwaiter().GetResult()).RootElement;

            Assert.Equal([60, 120, 120], read.Scenes.Select(s => s.Target));
            Assert.Equal((75, 60, 15), (state.GetProperty("sceneSeconds").GetInt32(), state.GetProperty("target").GetInt32(), state.GetProperty("late").GetInt32()));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
