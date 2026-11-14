using System.Text.RegularExpressions;
using Limelight.Core;

namespace Limelight.Tests;

public class DeclarationTests
{
    /// <summary>The names of the functions that an interface in the declarations has.</summary>
    private static string[] Members(string name)
    {
        var body = Regex.Match(ScriptHost.Declarations(), $@"interface {name}(?: extends \w+)? \{{(.*?)\n\}}", RegexOptions.Singleline).Groups[1].Value;
        return [.. Regex.Matches(body, @"^\s+(\w+)\(", RegexOptions.Multiline).Select(m => m.Groups[1].Value)];
    }

    [Fact]
    public void Each_scene_function_in_the_declarations_exists_in_a_script()
    {
        var members = Members("Scene");
        Assert.Contains("loopUntilInput", members);

        foreach (var member in members)
            ScriptHost.Record($"scene('one', s => {{ if (typeof s.{member} !== 'function') throw new Error('{member} is missing'); }});");
    }

    [Fact]
    public void Each_node_function_in_the_declarations_exists_in_a_script()
    {
        var members = Members("SceneNode");
        Assert.Contains("to", members);

        foreach (var member in members)
            ScriptHost.Record($"scene('one', s => {{ if (typeof s.rect().{member} !== 'function') throw new Error('{member} is missing'); }});");
    }

    [Fact]
    public void Each_group_function_in_the_declarations_exists_in_a_script()
    {
        var members = Members("Group");
        Assert.Contains("video", members);

        foreach (var member in members.Append("to"))
            ScriptHost.Record($"scene('one', s => {{ if (typeof s.group().{member} !== 'function') throw new Error('{member} is missing'); }});");
    }

    [Fact]
    public void Each_text_function_in_the_declarations_exists_in_a_script()
    {
        var members = Members("TextNode");
        Assert.Contains("lineBox", members);

        foreach (var member in members)
            ScriptHost.Record($"scene('one', s => {{ if (typeof s.text('x').{member} !== 'function') throw new Error('{member} is missing'); }});");
    }

    [Fact]
    public void Each_easing_name_in_the_declarations_is_valid_in_a_script()
    {
        var names = Regex.Match(ScriptHost.Declarations(), @"type EasingName = (.*);").Groups[1].Value
            .Split('|').Select(n => n.Trim().Trim('"')).ToArray();
        Assert.Equal(Easing.Names, names);

        foreach (var name in names)
            ScriptHost.Record($"scene('one', s => {{ s.play(s.rect().to({{ x: 1 }}, 1, '{name}')); }});");
    }

    [Fact]
    public void Each_animated_property_in_the_declarations_is_valid_in_a_script()
    {
        var body = Regex.Match(ScriptHost.Declarations(), @"interface Animated \{(.*?)\n\}", RegexOptions.Singleline).Groups[1].Value;
        var names = Regex.Matches(body, @"^\s+(\w+)\?:", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(20, names.Length);

        // The progress is a property of a line, the reveal of a text, and the clip of a group with a clip. A rectangle has all the others.
        foreach (var name in names)
        {
            var node = name switch
            {
                "progress" => "s.line()",
                "reveal" => "s.text('x')",
                "effect" => "s.rect({ effect: 'glow' })",
                "frame" => $"s.sprite(['{Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples", "assets", "title.png")).Replace("\\", "/")}'])",
                _ when name.StartsWith("clip", StringComparison.Ordinal) => "s.group({ clip: { width: 10, height: 10 } })",
                _ => "s.rect()",
            };
            ScriptHost.Record($"scene('one', s => {{ s.play({node}.to({{ {name}: 1 }}, 1)); }});");
        }
    }

    [Fact]
    public void The_types_command_prints_the_declarations()
    {
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["types"], output, new StringWriter()));
        Assert.Contains("declare function scene", output.ToString());
    }
}
