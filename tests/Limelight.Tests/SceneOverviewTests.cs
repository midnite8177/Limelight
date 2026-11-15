using Limelight.Core;

namespace Limelight.Tests;

public class SceneOverviewTests
{
    private static Timeline Deck(int scenes) => ScriptHost.Record(
        "presentation({ width: 400, height: 200, fps: 10 });\n"
        + string.Concat(Enumerable.Range(1, scenes).Select(i => $"scene('scene {i}', s => {{ s.text('{i}', {{ x: 200, y: 100 }}); s.wait(1); s.waitForInput(); }});\n")));

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(2, 2, 1)]
    [InlineData(5, 3, 2)]
    [InlineData(9, 3, 3)]
    [InlineData(10, 4, 3)]
    public void The_grid_has_a_cell_for_each_scene_and_all_cells_are_in_the_frame(int scenes, int columns, int rows)
    {
        using var overview = new SceneOverview(Deck(scenes));

        Assert.Equal((columns, rows), (overview.Columns, overview.Rows));
        for (var i = 0; i < scenes; i++)
        {
            var box = overview.Box(i);
            Assert.True(box.Left >= 0 && box.Top >= 0 && box.Right <= 400 && box.Bottom <= 200, $"The box of scene {i} is {box}.");
            Assert.Equal(2, box.Width / box.Height, 2);
        }
    }

    [Fact]
    public void A_point_on_a_picture_gives_its_scene_and_a_point_between_the_pictures_gives_no_scene()
    {
        using var overview = new SceneOverview(Deck(5));
        var fourth = overview.Box(3);

        Assert.Equal(3, overview.SceneAt(fourth.MidX, fourth.MidY));
        Assert.Equal(0, overview.SceneAt(overview.Box(0).Left + 1, overview.Box(0).Top + 1));
        Assert.Null(overview.SceneAt(1, 1));
        Assert.Null(overview.SceneAt(overview.Box(2).MidX, overview.Box(5).MidY));
    }

    [Fact]
    public void A_move_goes_to_the_adjacent_scene_and_stops_at_the_edge_of_the_grid()
    {
        using var overview = new SceneOverview(Deck(5));

        Assert.Equal(1, overview.Move(0, 1, 0));
        Assert.Equal(3, overview.Move(0, 0, 1));
        Assert.Equal(1, overview.Move(4, 0, -1));
        Assert.Equal(3, overview.Move(2, 1, 0));
        Assert.Equal(0, overview.Move(0, -1, 0));
        Assert.Equal(4, overview.Move(4, 1, 0));
        // The last row has two scenes, thus the third column has no scene below it.
        Assert.Equal(2, overview.Move(2, 0, 1));
    }

    [Fact]
    public void The_picture_changes_with_the_selected_scene_and_shows_each_scene()
    {
        using var overview = new SceneOverview(Deck(4));

        var first = overview.Draw(0, 0).ToArray();
        var second = overview.Draw(1, 0).ToArray();

        Assert.Equal(400 * 200 * 4, first.Length);
        Assert.False(first.SequenceEqual(second));
        Assert.True(first.SequenceEqual(overview.Draw(0, 0).ToArray()));
        // The text of each scene is white on the dark background, thus each picture has bright pixels.
        for (var i = 0; i < 4; i++)
        {
            var box = overview.Box(i);
            var bright = 0;
            for (var y = (int)box.Top + 2; y < (int)box.Bottom - 2; y++)
                for (var x = (int)box.Left + 2; x < (int)box.Right - 2; x++)
                    if (first[(y * 400 + x) * 4] > 200) bright++;
            Assert.True(bright > 5, $"The picture of scene {i} has {bright} bright pixels.");
        }
    }

    [Fact]
    public void The_session_goes_to_the_start_of_a_scene_and_plays_from_there()
    {
        var session = new PreviewSession(() => Deck(4));
        session.Continue();
        session.Advance(0.5);

        session.GoToScene(2, play: true);

        Assert.Equal((2.0, true, "scene 3"), (session.Time, session.Playing, session.Scene?.Name));

        session.GoToScene(1, play: false);
        session.GoToScene(9, play: true);

        Assert.Equal((1.0, false), (session.Time, session.Playing));
    }

    [Fact]
    public void The_frame_command_writes_the_overview()
    {
        var folder = Directory.CreateTempSubdirectory("limelight-overview").FullName;
        try
        {
            var script = Path.Combine(folder, "deck.js");
            var image = Path.Combine(folder, "overview.png");
            File.WriteAllText(script, "presentation({ width: 400, height: 200, fps: 10 }); scene('one', s => { s.wait(1); }); scene('two', s => { s.wait(1); });");
            var output = new StringWriter();

            Assert.Equal(0, Cli.Run(["frame", script, "--overview", "-o", image], output, new StringWriter()));

            Assert.Contains("the overview of 2 scenes", output.ToString());
            using var bitmap = SkiaSharp.SKBitmap.Decode(File.ReadAllBytes(image));
            Assert.Equal((400, 200), (bitmap.Width, bitmap.Height));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
