using Limelight.Core;
using SkiaSharp;

namespace Limelight.Tests;

public class OutlineTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-outline").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private Timeline Record(string markdown) => ScriptHost.Record(Outline.ToScript(markdown).Text, _folder);

    private static string[] Texts(Scene scene) => [.. scene.Nodes.Where(n => n.Kind == NodeKind.Text).Select(n => n.Text)];

    private void WriteImage(string name)
    {
        using var bitmap = new SKBitmap(400, 200);
        bitmap.Erase(SKColors.Teal);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 90);
        File.WriteAllBytes(Path.Combine(_folder, name), data.ToArray());
    }

    [Fact]
    public void A_heading_of_the_first_level_and_its_paragraph_become_a_title_scene()
    {
        var timeline = Record("# Limelight\n\nPresentations from a script.\n");

        var scene = Assert.Single(timeline.Scenes);
        Assert.Equal("limelight", scene.Name);
        Assert.Equal(["Limelight", "Presentations from a script."], Texts(scene));
    }

    [Fact]
    public void A_list_below_a_heading_becomes_a_list_scene_with_no_markdown_marks()
    {
        var timeline = Record("## Why a script\n\n- A script is **text**.\n- An `LLM` can [write](https://example.com) it.\n* The snake_case_name stays.\n");

        var scene = Assert.Single(timeline.Scenes);
        Assert.Equal("why-a-script", scene.Name);
        Assert.Equal(["Why a script", "A script is text.", "An LLM can write it.", "The snake_case_name stays."], Texts(scene));
        Assert.Contains(timeline.Marks, m => m.Kind == MarkKind.Hold);
    }

    [Fact]
    public void A_long_list_continues_in_a_second_scene()
    {
        var timeline = Record("## Points\n\n" + string.Concat(Enumerable.Range(1, 8).Select(i => $"{i}. Point {i}.\n")));

        Assert.Equal(["points", "points-2"], timeline.Scenes.Select(s => s.Name));
        Assert.Equal(["Points", .. Enumerable.Range(1, 6).Select(i => $"Point {i}.")], Texts(timeline.Scenes[0]));
        Assert.Equal(["Points (2)", "Point 7.", "Point 8."], Texts(timeline.Scenes[1]));
    }

    [Fact]
    public void A_code_block_becomes_a_code_scene_and_the_paragraph_beside_it_is_its_note()
    {
        var timeline = Record("## Install\n\nRun these two commands.\n\n```bash\n  brew install ffmpeg\n  dotnet build\n```\n");

        var scene = Assert.Single(timeline.Scenes);
        Assert.Equal(["Install", "brew install ffmpeg\ndotnet build", "Run these two commands."], Texts(scene));
        Assert.True(scene.Nodes.Single(n => n.Text.StartsWith("brew")).Mono);
    }

    [Fact]
    public void An_image_becomes_an_image_scene_with_the_path_for_the_script()
    {
        WriteImage("picture.png");

        var script = Outline.ToScript("## The result\n\n![A picture](docs/picture.png)\n\nThe note is after the image.\n", imagePath: path => Path.GetFileName(path));
        var timeline = ScriptHost.Record(script.Text, _folder);

        var scene = Assert.Single(timeline.Scenes);
        Assert.Equal(["The result", "The note is after the image."], Texts(scene));
        Assert.Contains(scene.Nodes, n => n.Kind == NodeKind.Image && n.Value(Node.Opacity, 3) == 1 && n.Source.EndsWith("picture.png"));
    }

    [Fact]
    public void A_paragraph_beside_a_list_stays_in_the_script_as_a_comment()
    {
        var script = Outline.ToScript("## Points\n\nThis paragraph has no place.\n\n- The one point.\n");

        Assert.Equal(["This paragraph has no place."], script.Left);
        Assert.Contains("// The outline has this text, which is in no scene: This paragraph has no place.", script.Text);
        Assert.Equal(1, script.Scenes);
    }

    [Fact]
    public void A_section_with_only_paragraphs_becomes_a_list_scene_and_a_heading_with_no_content_becomes_a_title_scene()
    {
        var timeline = Record("## Two thoughts\n\nThe first thought.\n\nThe second\nthought.\n\n<!-- A comment. -->\n\n---\n\n## The end\n");

        Assert.Equal(["Two thoughts", "The first thought.", "The second thought."], Texts(timeline.Scenes[0]));
        Assert.Equal(["The end"], Texts(timeline.Scenes[1]));
    }

    [Fact]
    public void The_script_of_a_full_outline_has_no_layout_fault()
    {
        WriteImage("picture.png");
        var timeline = ScriptHost.Record(Outline.ToScript("""
            ---
            title: data about the file
            ---
            # A title

            A line below the title.

            ## A list

            - The first point.
            - The second point is longer than the first point, and it has a second clause.

            ## Code

            ```cs
            var total = Add(40, 2);
            return total;
            ```

            ## An image

            ![A picture](picture.png)
            """).Text, _folder);

        Assert.Equal(4, timeline.Scenes.Count);
        Assert.Empty(Checker.Check(timeline));
    }

    [Fact]
    public void A_comment_becomes_a_note_for_the_presenter_in_the_scene_of_its_section()
    {
        var timeline = Record("""
            <!-- Welcome the audience. -->
            # A talk

            <!-- This comment is below the title. -->

            ## Points

            <!-- The comment before the list. -->

            - The one point.

            <!-- The comment
                 after the list. -->

            ## Code

            ```js
            const a = 1;
            ```

            ## The end

            <!-- The last note. -->
            """);

        Assert.Equal(["a-talk", "points", "code", "the-end"], timeline.Scenes.Select(s => s.Name));
        Assert.Equal(
            ["Welcome the audience. This comment is below the title.", "The comment before the list. The comment after the list.", "The last note."],
            timeline.Notes.Select(n => n.Text));
        Assert.Equal([0, 1, 3], timeline.Notes.Select(n => timeline.Scenes.Index().First(s => s.Item.Start <= n.Start && n.Start < s.Item.End).Index));
        Assert.Equal(["A talk"], Texts(timeline.Scenes[0]));
    }

    [Fact]
    public void A_table_becomes_a_table_scene_and_a_long_table_continues_with_its_header()
    {
        var rows = string.Concat(Enumerable.Range(1, 8).Select(i => $"| Row {i} | **Value** {i} |\n"));
        var timeline = Record($"## Numbers\n\n| Name | Value |\n|------|:-----:|\n{rows}");

        Assert.Equal(["numbers", "numbers-2"], timeline.Scenes.Select(s => s.Name));
        Assert.Equal(["Numbers", "Name", "Value", "Row 1", "Value 1"], Texts(timeline.Scenes[0]).Take(5));
        Assert.Equal(["Numbers (2)", "Name", "Value", "Row 7", "Value 7", "Row 8", "Value 8"], Texts(timeline.Scenes[1]));
        Assert.Empty(Checker.Check(timeline));
    }

    [Fact]
    public void An_outline_with_no_content_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Outline.ToScript("<!-- Only a comment. -->\n"));

        Assert.Contains("no content for a scene", error.Message);
    }

    [Fact]
    public void The_outline_command_writes_a_script_and_does_not_replace_a_script_that_exists()
    {
        var outline = Path.Combine(_folder, "talk.md");
        var script = Path.Combine(_folder, "talk.js");
        File.WriteAllText(outline, "# A talk\n\n## Points\n\n- The one point.\n");
        var output = new StringWriter();
        var error = new StringWriter();

        Assert.Equal(0, Cli.Run(["outline", outline], output, error));
        Assert.Contains("2 scenes.", output.ToString());
        Assert.Contains("The check found no fault.", output.ToString());
        Assert.Equal(2, ScriptHost.Record(File.ReadAllText(script), _folder).Scenes.Count);

        Assert.Equal(1, Cli.Run(["outline", outline], output, error));
        Assert.Contains("Use --force to replace it", error.ToString());
        Assert.Equal(0, Cli.Run(["outline", outline, "--force"], output, error));
    }
}
