using Limelight.Core;

namespace Limelight.Tests;

public class PreviewSessionTests
{
    private const string TwoScenes = """
        presentation({ width: 320, height: 180, fps: 10 });
        scene("one", s => { s.wait(1); s.waitForInput(); s.wait(1); });
        scene("two", s => { s.wait(2); });
        """;

    private static PreviewSession Session(string script) => new(() => script);

    [Fact]
    public void Playback_stops_at_a_hold_mark_and_continues_after_the_next_input()
    {
        var session = Session(TwoScenes);

        session.TogglePlay();
        session.Advance(0.6);
        Assert.Equal(0.6, session.Time, 6);
        Assert.False(session.Holding);

        session.Advance(0.6);
        Assert.Equal(1, session.Time);
        Assert.True(session.Holding);

        session.Advance(5);
        Assert.Equal(1, session.Time);

        session.TogglePlay();
        session.Advance(0.5);
        Assert.Equal(1.5, session.Time, 6);
        Assert.True(session.Playing);
    }

    [Fact]
    public void Playback_stops_at_the_end_and_the_next_input_starts_it_again_from_zero()
    {
        var session = Session("scene('one', s => { s.wait(1); });");

        session.TogglePlay();
        session.Advance(3);
        Assert.Equal(1, session.Time);
        Assert.False(session.Playing);

        session.TogglePlay();
        Assert.Equal(0, session.Time);
        Assert.True(session.Playing);
    }

    [Fact]
    public void Step_moves_by_frames_and_stays_in_the_timeline()
    {
        var session = Session(TwoScenes);

        session.Step(3);
        Assert.Equal(0.3, session.Time, 6);
        session.Step(-1);
        Assert.Equal(0.2, session.Time, 6);
        session.Step(-50);
        Assert.Equal(0, session.Time);
        session.Step(500);
        Assert.Equal(4, session.Time);
    }

    [Fact]
    public void StepScene_moves_to_the_scene_starts()
    {
        var session = Session(TwoScenes);

        session.StepScene(1);
        Assert.Equal("two", session.Scene!.Name);
        Assert.Equal(2, session.Time);
        session.Step(5);
        session.StepScene(-1);
        Assert.Equal(2, session.Time);
        session.StepScene(-1);
        Assert.Equal(0, session.Time);
    }

    [Fact]
    public void Reload_uses_the_changed_script_and_keeps_the_time_position()
    {
        var script = TwoScenes;
        var session = new PreviewSession(() => script);
        session.Seek(1.5);

        script = TwoScenes.Replace("\"two\"", "\"three\"");
        Assert.True(session.Reload());

        Assert.Equal(1.5, session.Time);
        Assert.Equal("three", session.Timeline.Scenes[1].Name);
    }

    [Fact]
    public void Reload_moves_the_time_position_back_when_the_timeline_becomes_shorter()
    {
        var script = TwoScenes;
        var session = new PreviewSession(() => script);
        session.Seek(3.5);

        script = "scene('one', s => { s.wait(1); });";
        session.Reload();

        Assert.Equal(1, session.Time);
    }

    [Fact]
    public void Reload_with_a_script_error_keeps_the_earlier_timeline_and_reports_the_error()
    {
        var script = TwoScenes;
        var session = new PreviewSession(() => script);

        script = "scene('one', s => { s.wait(-1); });";
        Assert.False(session.Reload());

        Assert.Contains("wait()", session.Error);
        Assert.Equal(4, session.Timeline.Duration);

        script = TwoScenes;
        Assert.True(session.Reload());
        Assert.Null(session.Error);
    }

    [Fact]
    public void A_session_that_starts_with_a_script_error_has_an_empty_timeline()
    {
        var session = Session("nothing();");

        Assert.NotNull(session.Error);
        Assert.Equal(0, session.Timeline.Duration);
        session.TogglePlay();
        Assert.False(session.Playing);
    }
}
