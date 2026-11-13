using Limelight.Core;
using SkiaSharp;

namespace Limelight.Tests;

public class NoteTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-notes").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Deck = """
        presentation({ width: 400, height: 200, fps: 10 });
        scene("one", s => {
          s.note("The first note.");
          s.text("One", { x: 200, y: 100 });
          s.wait(1);
          s.waitForInput();
          s.note("The second note.");
          s.wait(1);
          s.note("");
          s.wait(1);
        });
        scene("two", s => {
          s.text("Two", { x: 200, y: 100 });
          s.wait(1);
          s.note("  The note of scene two.  ");
          s.wait(1);
          s.waitForInput();
        });
        scene("three", s => { s.text("Three", { x: 200, y: 100 }); s.wait(1); });
        """;

    private static PresenterState State(PreviewSession session, int seconds = 0) =>
        PresenterState.From(session, TimeSpan.FromSeconds(seconds), new DateTime(2026, 1, 2, 14, 5, 0));

    [Fact]
    public void A_note_shows_until_the_subsequent_note_or_the_end_of_its_scene()
    {
        var timeline = ScriptHost.Record(Deck);

        Assert.Equal([("The first note.", 0.0, 1.0), ("The second note.", 1.0, 2.0), ("The note of scene two.", 4.0, 5.0)],
            timeline.Notes.Select(n => (n.Text, n.Start, n.End)));
        Assert.Equal("The first note.", timeline.NoteAt(0.5)?.Text);
        Assert.Null(timeline.NoteAt(2.5));
        Assert.Null(timeline.NoteAt(3.5));
    }

    [Fact]
    public void The_note_before_a_hold_mark_stays_while_the_playback_waits_at_the_mark()
    {
        var session = new PreviewSession(() => ScriptHost.Record(Deck));
        session.Continue();
        session.Advance(1.5);

        Assert.True(session.Holding);
        Assert.Equal("The first note.", State(session).Note);
        Assert.Equal(("Wait: press Space to continue", true), (State(session).Status, State(session).Waits));

        session.Continue();
        session.Advance(0.1);

        Assert.Equal("The second note.", State(session).Note);
        Assert.Equal(("Play", false), (State(session).Status, State(session).Waits));
    }

    [Fact]
    public void A_note_stays_at_a_hold_mark_at_the_end_of_its_scene()
    {
        var session = new PreviewSession(() => ScriptHost.Record(Deck));
        session.Seek(5);

        Assert.True(session.Holding);
        Assert.Equal((1, "The note of scene two."), (State(session).Scene, State(session).Note));
    }

    [Fact]
    public void The_state_has_the_time_since_the_start_and_the_time_of_day()
    {
        var state = State(new PreviewSession(() => ScriptHost.Record(Deck)), 754);

        Assert.Equal((0, 754, "14:05", "Pause"), (state.Scene, state.Seconds, state.Clock, state.Status));
    }

    [Fact]
    public void A_bundle_holds_the_notes_and_the_manifest_shows_them()
    {
        var timeline = ScriptHost.Record(Deck);
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(timeline, file);

        var read = Bundle.Read(file);

        Assert.Equal(timeline.Notes, read.Notes);
        Assert.Equal("The first note.", read.NoteAt(1, waiting: true)?.Text);
        Assert.Contains("\"notes\":[{\"text\":\"The first note.\"", Manifest.ToJson(timeline));
        Assert.Contains("\"note\": \"The second note.\"", Manifest.StateJson(timeline, 1.5));
    }

    [Fact]
    public void A_note_does_not_change_the_frames()
    {
        var with = ScriptHost.Record(Deck);
        var without = ScriptHost.Record(string.Join("\n", Deck.Split('\n').Where(line => !line.Contains("s.note("))));
        using var first = new FrameRenderer(with);
        using var second = new FrameRenderer(without);

        Assert.Equal(without.Duration, with.Duration);
        foreach (var time in (double[])[0.5, 1, 4.5])
            Assert.True(first.Render(time).SequenceEqual(second.Render(time)));
    }

    [Fact]
    public void The_presenter_view_draws_the_note_and_draws_a_different_picture_for_a_different_note()
    {
        using var view = new PresenterView(ScriptHost.Record(Deck));
        var empty = view.Draw(new PresenterState(0, "", "Play", false, 0, "14:05")).ToArray();
        var first = view.Draw(new PresenterState(0, "The first note.", "Play", false, 0, "14:05")).ToArray();
        var again = view.Draw(new PresenterState(0, "The first note.", "Play", false, 0, "14:05")).ToArray();
        var last = view.Draw(new PresenterState(2, "The first note.", "Play", false, 0, "14:05")).ToArray();

        Assert.Equal(PresenterView.Width * PresenterView.Height * 4, first.Length);
        Assert.False(first.SequenceEqual(empty));
        Assert.True(first.SequenceEqual(again));
        Assert.False(first.SequenceEqual(last));
    }

    [Fact]
    public void The_box_of_the_current_frame_has_the_shape_of_the_frame()
    {
        using var wide = new PresenterView(ScriptHost.Record(Deck));
        using var square = new PresenterView(ScriptHost.Record("presentation({ width: 300, height: 300, fps: 10 }); scene('one', s => { s.wait(1); });"));

        Assert.Equal(2, wide.FrameBox.Width / wide.FrameBox.Height, 3);
        Assert.Equal(1, square.FrameBox.Width / square.FrameBox.Height, 3);
        Assert.True(square.FrameBox.Bottom <= 580 && wide.FrameBox.Right <= 920);
    }

    [Fact]
    public void The_picture_of_a_scene_is_its_frame_at_the_first_wait()
    {
        var timeline = ScriptHost.Record(Deck);

        Assert.Equal(1, PresenterView.PictureTime(timeline, timeline.Scenes[0]));
        Assert.Equal(4.9, PresenterView.PictureTime(timeline, timeline.Scenes[1]), 6);
        Assert.Equal(5.9, PresenterView.PictureTime(timeline, timeline.Scenes[2]), 6);
    }

    [Fact]
    public void The_frame_command_writes_the_presenter_view()
    {
        var script = Path.Combine(_folder, "deck.js");
        var image = Path.Combine(_folder, "view.png");
        File.WriteAllText(script, Deck);

        Assert.Equal(0, Cli.Run(["frame", script, "--at", "0.5", "--presenter", "-o", image], new StringWriter(), new StringWriter()));

        using var bitmap = SKBitmap.Decode(image);
        Assert.Equal((PresenterView.Width, PresenterView.Height), (bitmap.Width, bitmap.Height));
    }
}
