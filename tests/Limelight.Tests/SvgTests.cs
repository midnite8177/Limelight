using Limelight.Core;
using Limelight.Svg;

namespace Limelight.Tests;

// One test sets the SVG reader to nothing for a moment. The classes that use the reader are in one collection, thus they do not run at the same time.
[Collection("SVG reader")]
public class SvgTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-svg").FullName;

    public SvgTests()
    {
        SvgImages.Register();
        // A red square of 100 units with a blue circle in its center.
        File.WriteAllText(Path.Combine(_folder, "mark.svg"), """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="100" height="100">
              <rect width="100" height="100" fill="#ff0000"/>
              <circle cx="50" cy="50" r="20" fill="#0000ff"/>
            </svg>
            """);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private Timeline Record(string body) => ScriptHost.Record($"presentation({{ width: 400, height: 200, fps: 10, background: '#000000' }});\nscene('one', s => {{\n{body}\n}});", _folder);

    private static (int R, int G, int B) Pixel(Timeline timeline, int x, int y)
    {
        using var frames = new FrameRenderer(timeline);
        var pixels = frames.Render(0);
        var i = (y * timeline.Width + x) * 4;
        return (pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    [Fact]
    public void An_svg_file_is_an_image_with_the_size_of_its_units()
    {
        var timeline = Record("s.image('mark.svg', { x: 100, y: 100 }); s.wait(1);");

        var node = Assert.Single(timeline.Scenes[0].Nodes);
        Assert.Equal((NodeKind.Image, 100.0, 100.0), (node.Kind, node.Value(Node.WidthTrack, 0), node.Value(Node.HeightTrack, 0)));
        Assert.Equal((255, 0, 0), Pixel(timeline, 60, 60));
        Assert.Equal((0, 0, 255), Pixel(timeline, 100, 100));
        Assert.Equal((0, 0, 0), Pixel(timeline, 160, 100));
    }

    [Fact]
    public void An_svg_file_at_a_larger_size_has_more_pixels_and_no_soft_edge()
    {
        var timeline = Record("s.image('mark.svg', { x: 200, y: 100, width: 180 }); s.wait(1);");

        var node = Assert.Single(timeline.Scenes[0].Nodes);
        using var picture = SkiaSharp.SKBitmap.Decode(File.ReadAllBytes(node.Source));
        // The PNG has two pixels for each pixel of the node.
        Assert.Equal((360, 360), (picture.Width, picture.Height));
        Assert.Equal(180, node.Value(Node.HeightTrack, 0));
        // The edge of the circle is 36 pixels from the center. One pixel inside it is blue, and one pixel outside it is red.
        Assert.Equal((0, 0, 255), Pixel(timeline, 200 + 34, 100));
        Assert.Equal((255, 0, 0), Pixel(timeline, 200 + 38, 100));
    }

    [Fact]
    public void A_bundle_holds_the_picture_of_an_svg_file_thus_the_player_needs_no_svg_code()
    {
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(Record("s.image('mark.svg', { x: 100, y: 100 }); s.wait(1);"), file);
        var service = ScriptHost.SvgImages;
        try
        {
            ScriptHost.SvgImages = null;
            var read = Bundle.Read(file);

            Assert.EndsWith(".png", read.Scenes[0].Nodes[0].Source);
            Assert.Equal((0, 0, 255), Pixel(read, 100, 100));
        }
        finally
        {
            ScriptHost.SvgImages = service;
        }
    }

    [Fact]
    public void A_file_that_is_not_svg_is_an_error()
    {
        File.WriteAllText(Path.Combine(_folder, "bad.svg"), "This file is not SVG.");

        var error = Assert.Throws<ScriptException>(() => Record("s.image('bad.svg');"));

        Assert.Contains("Limelight cannot read the SVG file", error.Message);
    }

    [Fact]
    public void The_image_scene_of_the_library_of_parts_accepts_an_svg_file()
    {
        var timeline = ScriptHost.Record("import { start, imageScene } from 'limelight/parts'; start(); imageScene('logo', 'A logo', 'mark.svg');", _folder);

        Assert.Contains(timeline.Scenes[0].Nodes, n => n.Kind == NodeKind.Image && n.Parent is not null && n.Value(Node.WidthTrack, 0) == 100);
        Assert.Empty(Checker.Check(timeline));
    }
}
