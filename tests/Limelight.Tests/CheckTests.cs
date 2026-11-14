using Limelight.Core;

namespace Limelight.Tests;

// One test sets the SVG reader to nothing for a moment. The classes that use the reader are in one collection, thus they do not run at the same time.
[Collection("SVG reader")]
public class CheckTests(MediaFolder media) : IClassFixture<MediaFolder>, IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-check").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private IReadOnlyList<Finding> Check(string body, CheckOptions? options = null) => Checker.Check(ScriptHost.Record(
        "presentation({ width: 1920, height: 1080, fps: 10, background: '#101010' });\nscene('one', s => {\n" + body + "\n});", media.Path), options);

    [Fact]
    public void A_scene_with_no_fault_gives_no_finding()
    {
        var findings = Check("""
            s.rect({ x: 960, y: 540, width: 800, height: 300, fill: '#203040' });
            s.text('A title in its box', { x: 960, y: 500, size: 64 });
            s.text('A line below the title', { x: 960, y: 600, size: 40 });
            s.caption('A caption of a good length.');
            s.wait(3);
            """);

        Assert.Empty(findings);
    }

    [Fact]
    public void A_text_that_leaves_the_frame_is_a_finding_with_its_scene_and_its_time()
    {
        var findings = Check("""
            const title = s.text('A long title that goes to the right edge', { x: 960, y: 540, size: 80 });
            s.wait(2);
            s.play(title.to({ x: 1500 }, 1));
            s.wait(3);
            """);

        var finding = Assert.Single(findings);
        Assert.Equal(("outside", "one", 0), (finding.Kind, finding.Scene, finding.Node));
        Assert.InRange(finding.Start, 2.2, 2.8);
        Assert.InRange(finding.End, 5.9, 6.1);
        Assert.Contains("outside the frame by", finding.Message);
        Assert.Contains("A long title", finding.Message);
    }

    [Fact]
    public void A_text_that_is_outside_the_frame_only_on_its_way_in_is_not_a_finding()
    {
        var findings = Check("""
            const title = s.text('A title', { x: -300, y: 540, size: 80 });
            s.play(title.to({ x: 960 }, 0.6));
            s.wait(2);
            """);

        Assert.Empty(findings);
    }

    [Fact]
    public void A_text_that_is_not_visible_is_not_a_finding()
    {
        Assert.Empty(Check("s.text('A title that no one sees', { x: 1900, y: 540, size: 80, opacity: 0 }); s.wait(2);"));
        Assert.Empty(Check("const g = s.group({ opacity: 0 }); g.text('A title in a group that no one sees', { x: 1900, y: 540, size: 80 }); s.wait(2);"));
    }

    [Fact]
    public void Two_texts_that_cover_each_other_are_a_finding()
    {
        var findings = Check("""
            s.text('The first label', { x: 960, y: 540, size: 60 });
            s.text('The second label', { x: 1000, y: 560, size: 60 });
            s.wait(2);
            """);

        var finding = Assert.Single(findings);
        Assert.Equal("overlap", finding.Kind);
        Assert.Contains("The first label", finding.Message);
        Assert.Contains("The second label", finding.Message);
    }

    [Fact]
    public void A_text_that_fades_out_while_a_different_text_fades_in_at_the_same_place_is_not_a_finding()
    {
        var findings = Check("""
            const a = s.text('The first note', { x: 960, y: 540, size: 60 });
            const b = s.text('The second note', { x: 960, y: 540, size: 60, opacity: 0 });
            s.wait(1);
            s.play(a.to({ opacity: 0 }, 0.3), b.to({ opacity: 1 }, 0.3));
            s.wait(1);
            """);

        Assert.Empty(findings);
    }

    [Fact]
    public void A_text_that_is_wider_than_the_box_below_it_is_a_finding()
    {
        var findings = Check("""
            s.rect({ x: 960, y: 540, width: 300, height: 120, radius: 12, fill: '#203040' });
            s.text('Live presentation', { x: 960, y: 540, size: 56, bold: true });
            s.wait(2);
            """);

        var finding = Assert.Single(findings);
        Assert.Equal(("overflow", 1), (finding.Kind, finding.Node));
        Assert.Contains("wider than the box below it", finding.Message);
    }

    [Fact]
    public void A_text_in_a_group_that_is_wider_than_the_box_of_the_group_is_a_finding()
    {
        var findings = Check("""
            const card = s.group({ x: 600, y: 400, scale: 1.2 });
            card.rect({ width: 200, height: 100, fill: 'none', stroke: '#ffffff' });
            card.text('A label that is too long', { size: 40 });
            s.wait(2);
            """);

        Assert.Equal("overflow", Assert.Single(findings).Kind);
    }

    [Fact]
    public void A_small_text_is_a_finding_and_the_scale_counts()
    {
        var small = Assert.Single(Check("s.text('A note', { x: 960, y: 540, size: 18 }); s.wait(2);"));
        Assert.Equal("small", small.Kind);
        Assert.Contains("18 pixels", small.Message);

        var scaled = Assert.Single(Check("s.text('A note', { x: 960, y: 540, size: 40, scale: 0.5 }); s.wait(2);"));
        Assert.Contains("20 pixels", scaled.Message);

        Assert.Empty(Check("s.text('A note', { x: 960, y: 540, size: 18 }); s.wait(2);", new CheckOptions { MinTextSize = 16.0 / 1080 }));
    }

    [Fact]
    public void A_text_with_low_contrast_against_the_background_or_against_its_box_is_a_finding()
    {
        var onBackground = Assert.Single(Check("s.text('A dim line', { x: 960, y: 540, size: 60, fill: '#2a2a2a' }); s.wait(2);"));
        Assert.Equal("contrast", onBackground.Kind);

        var onBox = Assert.Single(Check("""
            s.rect({ x: 960, y: 540, width: 900, height: 200, fill: '#e8e8e8' });
            s.text('A light line on a light box', { x: 960, y: 540, size: 60, fill: '#ffffff' });
            s.wait(2);
            """));
        Assert.Equal("contrast", onBox.Kind);
        Assert.Contains("to 1", onBox.Message);
    }

    [Fact]
    public void A_text_above_an_image_gets_no_contrast_finding()
    {
        var findings = Check("""
            s.image('green.png', { x: 960, y: 540, width: 1920, height: 1080 });
            s.text('A dark line', { x: 960, y: 540, size: 60, fill: '#101010' });
            s.wait(2);
            """);

        Assert.Empty(findings);
    }

    [Fact]
    public void A_caption_that_shows_for_too_short_a_time_is_a_finding()
    {
        var findings = Check("s.caption('This caption has more words than an audience can read in one second.', 1); s.wait(3);");

        var finding = Assert.Single(findings);
        Assert.Equal("caption", finding.Kind);
        Assert.Contains("shows for 1 seconds", finding.Message);
    }

    [Fact]
    public void A_caption_that_covers_a_text_is_a_finding()
    {
        var covered = Check("""
            s.text('A label near the bottom', { x: 960, y: 980, size: 48 });
            s.caption('A caption at the bottom of the frame.');
            s.wait(3);
            """);
        var finding = Assert.Single(covered);
        Assert.Equal("caption-overlap", finding.Kind);
        Assert.Contains("A label near the bottom", finding.Message);

        Assert.Empty(Check("""
            s.text('A label above the caption', { x: 960, y: 800, size: 48 });
            s.caption('A caption at the bottom of the frame.');
            s.wait(3);
            """));
    }

    [Fact]
    public void The_contrast_of_black_and_white_is_21_to_1()
    {
        Assert.Equal(21, Checker.Contrast(SkiaSharp.SKColors.Black, SkiaSharp.SKColors.White), 1);
        Assert.Equal(1, Checker.Contrast(SkiaSharp.SKColors.Red, SkiaSharp.SKColors.Red), 3);
    }

    [Fact]
    public void The_check_command_prints_each_finding_and_exits_with_1()
    {
        var script = Path.Combine(_folder, "deck.js");
        File.WriteAllText(script, "presentation({ width: 1920, height: 1080 }); scene('intro', s => { s.text('A title at the edge of the frame', { x: 1800, y: 540, size: 80 }); s.wait(2); });");
        var output = new StringWriter();

        var exit = Cli.Run(["check", script], output, new StringWriter());

        Assert.Equal(1, exit);
        Assert.Contains("[outside] scene \"intro\", 0.00 to 2.00 s, node 0, line 1:", output.ToString());
        Assert.Contains("The check found 1 fault.", output.ToString());
    }

    [Fact]
    public void The_check_command_exits_with_0_for_a_script_with_no_fault()
    {
        var script = Path.Combine(_folder, "deck.js");
        File.WriteAllText(script, "scene('intro', s => { s.text('A title', { x: 960, y: 540, size: 80 }); s.wait(2); });");
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["check", script], output, new StringWriter()));
        Assert.Contains("no fault", output.ToString());
    }

    [Theory]
    [InlineData("hello.js")]
    [InlineData("media.js")]
    [InlineData("space.js")]
    [InlineData("menu.js")]
    [InlineData("cube.js")]
    [InlineData("templated.js")]
    [InlineData("explainer.js")]
    [InlineData("camera.js")]
    [InlineData("look.js")]
    [InlineData("narrated.js")]
    [InlineData("layout.js")]
    [InlineData("code.js")]
    [InlineData("change.js")]
    [InlineData("parts.js")]
    [InlineData("outline.js")]
    [InlineData("moves.js")]
    [InlineData("layers.js")]
    [InlineData("avatar.js")]
    [InlineData("character.js")]
    [InlineData("typed.ts")]
    [InlineData("shader.js")]
    [InlineData("terminal.js")]
    [InlineData("quiz.js")]
    [InlineData("formula.js")]
    public void Each_example_has_no_fault(string name)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples");
        Limelight.Svg.SvgImages.Register();
        var timeline = ScriptHost.Record(File.ReadAllText(Path.Combine(folder, name)), folder, typeScript: TypeScript.IsTypeScript(name));

        Assert.Empty(Checker.Check(timeline));
    }
}
