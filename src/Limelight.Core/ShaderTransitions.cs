using SkiaSharp;

namespace Limelight.Core;

/// <summary>
/// The transitions that a shader draws. A shader gets the picture of the scene before ("from"), the picture of
/// the scene ("to"), the part of the transition that is complete ("progress", from 0 to 1) and the size of the
/// frame ("iResolution"). A script can give its own shader code as the transition of a scene.
/// </summary>
public static class ShaderTransitions
{
    public const string From = "from", To = "to", Progress = "progress", Resolution = "iResolution";

    private const string Head = """
        uniform shader from;
        uniform shader to;
        uniform float progress;
        uniform float2 iResolution;

        """;

    private static readonly Dictionary<string, string> Built = new()
    {
    };

    /// <summary>
    /// The transitions that Skia draws with its own functions, which are much faster than a shader on the
    /// processor: a move of the two scenes, a circle, a blur, large blocks, rows that jump, and a fade through
    /// black. Only the shader code of a script runs as a shader.
    /// </summary>
    public static readonly IReadOnlyList<string> Native = ["slideUp", "slideDown", "slideRight", "iris", "blur", "pixelate", "glitch", "fadeBlack"];

    /// <summary>The names of the transitions of this class, in the sequence of the documents.</summary>
    public static IReadOnlyCollection<string> Names => ["slideUp", "slideDown", "slideRight", "iris", "blur", "pixelate", "glitch", "fadeBlack"];

    /// <summary>True if the transition of a scene is the code of a shader, and not a name.</summary>
    public static bool IsCode(string transition) => transition.Contains("main", StringComparison.Ordinal) && transition.Contains('{');

    /// <summary>The shader code of a transition, or null for a transition that no shader draws.</summary>
    public static string? CodeOf(string transition) => Built.TryGetValue(transition, out var code) ? code : IsCode(transition) ? transition : null;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SKRuntimeEffect> Effects = new();

    /// <summary>Compiles the shader of a transition. Code that is not correct is an error with the message of the compiler.</summary>
    public static SKRuntimeEffect Compile(string code) => Effects.GetOrAdd(code, text =>
    {
        var effect = SKRuntimeEffect.CreateShader(text, out var errors)
            ?? throw new ScriptException($"The shader code of the transition is not correct: {errors.Trim()} A transition has the function half4 main(float2 position), and it reads uniform shader {From}, uniform shader {To} and uniform float {Progress}.");
        if (!effect.Children.Contains(From) || !effect.Children.Contains(To))
            throw new ScriptException($"The shader code of the transition must read the two scenes: uniform shader {From}; uniform shader {To};");
        return effect;
    });
}
