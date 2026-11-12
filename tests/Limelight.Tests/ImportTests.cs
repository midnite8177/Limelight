using Limelight.Core;

namespace Limelight.Tests;

public class ImportTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-import").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(string name, string text)
    {
        var path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return Path.GetFullPath(path);
    }

    private const string Template = """
        export const duration = 2;
        export function titleScene(name, title) {
          scene(name, s => { s.text(title, { x: 100, y: 50 }); s.wait(duration); });
        }
        """;

    [Fact]
    public void A_script_imports_a_function_that_adds_a_scene()
    {
        Write("lib/slides.js", Template);

        var timeline = ScriptHost.Record("""
            import { titleScene, duration } from "./lib/slides.js";
            presentation({ width: 200, height: 100, fps: 10 });
            titleScene("one", "First");
            titleScene("two", "Second");
            scene("three", s => { s.wait(duration / 2); });
            """, _folder);

        Assert.Equal(["one", "two", "three"], timeline.Scenes.Select(s => s.Name));
        Assert.Equal("Second", timeline.Scenes[1].Nodes[0].Text);
        Assert.Equal(5, timeline.Duration);
    }

    [Fact]
    public void An_imported_file_imports_a_different_file_with_a_path_relative_to_itself()
    {
        Write("lib/theme.js", "export const accent = '#ff0000';");
        Write("lib/slides.js", "import { accent } from './theme.js'; export function box(s) { return s.rect({ fill: accent }); }");

        var timeline = ScriptHost.Record("""
            import { box } from "./lib/slides.js";
            scene("one", s => { box(s); s.wait(1); });
            """, _folder);

        Assert.Equal("#ff0000", timeline.Scenes[0].Nodes[0].Fill);
    }

    [Fact]
    public void The_record_gives_each_file_that_the_script_imports()
    {
        var theme = Write("lib/theme.js", "export const accent = '#ff0000';");
        var slides = Write("lib/slides.js", "import { accent } from './theme.js'; export const color = accent;");
        var imports = new List<string>();

        ScriptHost.Record("import { color } from './lib/slides.js'; scene('one', s => { s.wait(1); });", _folder, imports);

        Assert.Equal([slides, theme], imports.Order());
    }

    [Fact]
    public void An_error_in_an_imported_file_names_the_file_and_the_line()
    {
        Write("lib/slides.js", "export function broken(s) {\n  s.wait(1);\n  nothing();\n}");

        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record(
            "import { broken } from './lib/slides.js';\nscene('one', s => { broken(s); });", _folder));

        Assert.Contains("slides.js", error.Message);
        Assert.Contains("line 3", error.Message);
    }

    [Fact]
    public void An_error_in_the_script_itself_does_not_name_a_file()
    {
        Write("lib/slides.js", Template);

        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record(
            "import { titleScene } from './lib/slides.js';\n\nnothing();", _folder));

        Assert.Contains("line 3:", error.Message);
        Assert.DoesNotContain("slides.js", error.Message);
    }

    [Fact]
    public void An_import_of_a_file_that_does_not_exist_gives_an_error_that_names_the_file()
    {
        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record("import { a } from './lib/missing.js';", _folder));

        Assert.Contains("missing.js", error.Message);
    }

    [Fact]
    public void An_import_of_a_name_that_the_file_does_not_export_gives_an_error()
    {
        Write("lib/slides.js", Template);

        var error = Assert.Throws<ScriptException>(() => ScriptHost.Record("import { nothing } from './lib/slides.js';", _folder));

        Assert.Contains("nothing", error.Message);
    }

    [Fact]
    public void A_preview_session_knows_the_imported_files_also_when_the_imported_file_has_an_error()
    {
        var slides = Write("lib/slides.js", Template);
        var script = "import { titleScene } from './lib/slides.js'; titleScene('one', 'First');";
        var session = new PreviewSession(() => script, _folder);
        Assert.Equal([slides], session.Imports);
        Assert.Null(session.Error);

        // The template gets an error. The session keeps the earlier timeline and still knows the file.
        File.WriteAllText(slides, "export function titleScene( {");
        Assert.False(session.Reload());
        Assert.Equal([slides], session.Imports);
        Assert.Equal(2, session.Timeline.Duration);

        // The template changes, and the next reload uses the new template.
        File.WriteAllText(slides, Template.Replace("duration = 2", "duration = 3"));
        Assert.True(session.Reload());
        Assert.Equal(3, session.Timeline.Duration);
    }

    [Fact]
    public void An_asset_path_in_a_template_is_relative_to_the_script()
    {
        Write("lib/slides.js", "export function picture(s) { return s.image('art/dot.png'); }");
        using (var bitmap = new SkiaSharp.SKBitmap(8, 8))
        {
            bitmap.Erase(SkiaSharp.SKColors.Red);
            using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            Directory.CreateDirectory(Path.Combine(_folder, "art"));
            File.WriteAllBytes(Path.Combine(_folder, "art", "dot.png"), data.ToArray());
        }

        var timeline = ScriptHost.Record("import { picture } from './lib/slides.js'; scene('one', s => { picture(s); s.wait(1); });", _folder);

        Assert.Equal(Path.GetFullPath(Path.Combine(_folder, "art", "dot.png")), timeline.Scenes[0].Nodes[0].Source);
    }
}
