using Limelight.Core;

namespace Limelight.Tests;

public class CheckScopeTests
{
    private static IReadOnlyList<Finding> Check(string body, string background = "#000000") => Checker.Check(ScriptHost.Record(
        $"presentation({{ width: 1920, height: 1080, fps: 10, background: '{background}' }});\nscene('main', s => {{\n{body}\ns.wait(3);\n}});"));

    private const string Inner = "inner => { inner.text('Small words', { x: 960, y: 540, size: 60 }); inner.wait(3); }";

    [Fact]
    public void A_text_of_an_embedded_scene_that_shows_too_small_is_a_finding_with_its_line()
    {
        // The embedded scene shows at a quarter of the frame, thus its text of 60 pixels shows at 15 pixels.
        var finding = Assert.Single(Check($"s.embed({Inner}, {{ x: 960, y: 540, width: 480 }});"));

        Assert.Equal(("small", "main", 3), (finding.Kind, finding.Scene, finding.Line));
        Assert.StartsWith("In an embedded scene: The text \"Small words\" has a size of 15 pixels.", finding.Message);
        Assert.Equal((0, 3), (finding.Start, finding.End));
    }

    [Fact]
    public void A_text_of_an_embedded_scene_that_shows_large_enough_has_no_finding()
    {
        Assert.Empty(Check($"s.embed({Inner}, {{ x: 960, y: 540, width: 1200 }});"));
        // A group around the node makes it smaller also.
        Assert.Single(Check($"const g = s.group({{ x: 960, y: 540, scale: 0.3 }}); g.embed({Inner}, {{ width: 1200 }});"));
    }

    [Fact]
    public void Two_texts_of_an_embedded_scene_that_cover_each_other_are_a_finding()
    {
        var findings = Check("s.embed(inner => { inner.text('First words', { x: 960, y: 540, size: 90 }); inner.text('Second words', { x: 980, y: 550, size: 90 }); inner.wait(2); }, { x: 960, y: 540 });");

        Assert.Contains(findings, f => f.Kind == "overlap" && f.Message.StartsWith("In an embedded scene: ", StringComparison.Ordinal));
    }

    private const string White = "const g = s.group({ x: 960, y: 540, clip: CLIP }); g.text('Hidden words', { x: 600, size: 80, fill: '#ffffff' });";

    [Fact]
    public void A_text_that_the_clip_of_its_group_hides_has_no_finding()
    {
        // The white text is on a white background. With no clip, the check finds the low contrast.
        Assert.Contains(Check("const g = s.group({ x: 960, y: 540 }); g.text('Hidden words', { x: 600, size: 80, fill: '#ffffff' });", "#ffffff"), f => f.Kind == "contrast");
        Assert.Empty(Check(White.Replace("CLIP", "{ width: 400, height: 300 }"), "#ffffff"));
    }

    [Fact]
    public void A_text_that_the_clip_of_its_group_cuts_is_a_finding()
    {
        var finding = Assert.Single(Check("const g = s.group({ x: 960, y: 540, clip: { width: 300, height: 300 } }); g.text('Long words here', { size: 80 });"));

        Assert.Equal(("cut", 3), (finding.Kind, finding.Line));
        Assert.StartsWith("The text \"Long words here\" is cut by the clip of its group by ", finding.Message);
    }

    [Fact]
    public void A_text_is_not_cut_while_an_animation_opens_its_clip()
    {
        var findings = Check("const g = s.group({ x: 960, y: 540, clip: { width: 0, height: 300 } }); g.text('Long words here', { size: 80 }); s.play(g.to({ clipWidth: 1200 }, 2));");

        Assert.Empty(findings);
    }

    [Fact]
    public void A_text_in_a_clip_that_stops_before_the_text_is_free_is_cut()
    {
        var finding = Assert.Single(Check("const g = s.group({ x: 960, y: 540, clip: { width: 0, height: 300 } }); g.text('Long words here', { size: 80 }); s.play(g.to({ clipWidth: 300 }, 1));"));

        Assert.Equal("cut", finding.Kind);
        Assert.True(finding.Start >= 1);
    }
}
