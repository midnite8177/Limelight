using Limelight.Core;

namespace Limelight.Tests;

public class TypeScriptTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-typescript").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Deck = """
        interface Point { x: number; y: number }

        enum Kind { Small = 30, Large = 60 }

        presentation({ width: 400, height: 200, fps: 10 });

        const place: Point = { x: 200, y: 100 };

        scene("one", (s: Scene) => {
          const title: TextNode = s.text("Typed" as string, { x: place.x, y: place.y!, size: Kind.Large });
          s.text("A text at the edge of the frame", { x: 390, y: 150, size: Kind.Small });
          s.wait(2);
        });
        """;

    private Timeline Record(string script = Deck) => ScriptHost.Record(script, _folder, typeScript: true);

    [Fact]
    public void A_script_in_typescript_runs_with_its_types_and_its_enum()
    {
        var timeline = Record();

        Assert.Equal((400, 200), (timeline.Width, timeline.Height));
        Assert.Equal([("Typed", 60.0), ("A text at the edge of the frame", 30.0)], timeline.Scenes[0].Nodes.Select(n => (n.Text, n.Size)));
    }

    [Fact]
    public void A_node_a_scene_and_a_check_finding_have_the_line_of_the_typescript_file()
    {
        var timeline = Record();

        Assert.Equal(9, timeline.Scenes[0].Line);
        Assert.Equal([10, 11], timeline.Scenes[0].Nodes.Select(n => n.Line));
        Assert.Equal(11, Assert.Single(Checker.Check(timeline), f => f.Kind == "outside").Line);
    }

    [Fact]
    public void Each_kind_of_fault_gives_the_line_of_the_typescript_file()
    {
        var syntax = Assert.Throws<ScriptException>(() => Record("interface A { x: number }\n\nconst a: number = ;\n"));
        var runtime = Assert.Throws<ScriptException>(() => Record("interface A { x: number }\ntype B = A;\n\nmissing();\n"));
        var host = Assert.Throws<ScriptException>(() => Record(Deck.Replace("s.wait(2);", "s.play(title.to({ x: 1 }, 1, 'jump'));")));

        Assert.StartsWith("The script failed at line 3:", syntax.Message);
        Assert.StartsWith("The script failed at line 4:", runtime.Message);
        Assert.EndsWith("The call is at line 12 of the script.", host.Message);
    }

    [Fact]
    public void A_script_imports_a_typescript_file_with_and_with_no_extension()
    {
        File.WriteAllText(Path.Combine(_folder, "slides.ts"), "interface Options { size?: number }\n\nexport function title(s: Scene, text: string, options: Options = {}): TextNode {\n  return s.text(text, { x: 200, y: 100, size: options.size ?? 40 });\n}\n");
        File.WriteAllText(Path.Combine(_folder, "plain.js"), "export const size = 50;\n");
        var imports = new List<string>();

        var timeline = ScriptHost.Record("""
            import { title } from "./slides";
            import { title as second } from "./slides.ts";
            import { size } from "./plain";

            presentation({ width: 400, height: 200, fps: 10 });
            scene("one", (s: Scene) => {
              title(s, "One", { size });
              second(s, "Two");
              s.wait(1);
            });
            """, _folder, imports, typeScript: true);

        Assert.Equal([("One", 50.0, 7, "slides.ts:4"), ("Two", 40.0, 8, "slides.ts:4")], timeline.Scenes[0].Nodes.Select(n => (n.Text, n.Size, n.Line, n.Origin)));
        Assert.Equal(["plain.js", "slides.ts"], imports.Select(Path.GetFileName).Distinct().Order());
    }

    [Fact]
    public void The_line_map_gives_the_source_line_of_each_line_of_the_result()
    {
        // The mappings of a compile where an interface of one line and an empty line went out, and an enum of one line became five lines.
        const string mappings = "AAGA,MAAM,CAAC,GAAU,EAAE,CAAC,EAAE,CAAC,EAAE,CAAC,EAAE,CAAC,EAAE,CAAC;AAChC,SAAS,GAAG,CAAmB,CAAI,EAAE,CAAS;IAC5C,OAAO,CAAC,GAAG,CAAC,CAAC;AACf,CAAC;AACD,IAAK,KAAoB;AAAzB,WAAK,KAAK;IAAG,+BAAG,CAAA;IAAE,mCAAK,CAAA;AAAC,CAAC,EAApB,KAAK,KAAL,KAAK,QAAe;AACzB,MAAM,CAAC,MAAM,KAAK,GAAG,GAAG,CAAC,CAAC,CAAC,CAAW,EAAE,CAAC,CAAC,CAAE,CAAC,GAAG,KAAK,CAAC,KAAK,CAAC";

        Assert.Equal([4, 5, 6, 7, 8, 8, 8, 8, 8, 9, 9], TypeScript.Lines(mappings, 11));
    }

    [Fact]
    public void The_commands_accept_a_typescript_file()
    {
        var script = Path.Combine(_folder, "deck.ts");
        File.WriteAllText(script, Deck);
        var output = new StringWriter();

        Assert.Equal(1, Cli.Run(["check", script], output, new StringWriter()));
        Assert.Equal(0, Cli.Run(["diff", script, "--base", script], output, new StringWriter()));

        Assert.Contains("node 1, line 11:", output.ToString());
        Assert.Contains("0 of 1 scenes changed.", output.ToString());
        Assert.True(TypeScript.IsTypeScript("talk.TS") && !TypeScript.IsTypeScript("talk.js"));
    }
}
