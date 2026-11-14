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
        // The scene pushes the scene before it out of the frame, to the top, to the bottom or to the right.
        ["slideUp"] = Head + """
            half4 main(float2 p) {
              float2 q = p + float2(0.0, progress * iResolution.y);
              return q.y < iResolution.y ? from.eval(q) : to.eval(q - float2(0.0, iResolution.y));
            }
            """,
        ["slideDown"] = Head + """
            half4 main(float2 p) {
              float2 q = p - float2(0.0, progress * iResolution.y);
              return q.y >= 0.0 ? from.eval(q) : to.eval(q + float2(0.0, iResolution.y));
            }
            """,
        ["slideRight"] = Head + """
            half4 main(float2 p) {
              float2 q = p - float2(progress * iResolution.x, 0.0);
              return q.x >= 0.0 ? from.eval(q) : to.eval(q + float2(iResolution.x, 0.0));
            }
            """,
        // A circle opens from the center of the frame, and the scene shows in it.
        ["iris"] = Head + """
            half4 main(float2 p) {
              float radius = progress * (length(iResolution) * 0.5 + 8.0);
              // The soft edge is inside the circle, thus the circle has no size at the start.
              float edge = smoothstep(radius - 6.0, radius, distance(p, iResolution * 0.5));
              return mix(to.eval(p), from.eval(p), edge);
            }
            """,
        // The two scenes go out of focus while one changes into the other.
        ["blur"] = Head + """
            half4 main(float2 p) {
              float radius = sin(progress * 3.14159265) * iResolution.y * 0.035;
              half4 a = half4(0.0);
              half4 b = half4(0.0);
              for (int i = 0; i < 12; i++) {
                float angle = float(i) * 0.5235988;
                float2 offset = float2(cos(angle), sin(angle)) * radius * (0.5 + 0.5 * fract(float(i) * 0.618));
                a += from.eval(p + offset);
                b += to.eval(p + offset);
              }
              return mix(a, b, progress) / 12.0;
            }
            """,
        // The picture becomes large blocks, changes, and becomes sharp again.
        ["pixelate"] = Head + """
            half4 main(float2 p) {
              float size = 1.0 + sin(progress * 3.14159265) * iResolution.y * 0.06;
              float2 q = (floor(p / size) + 0.5) * size;
              return progress < 0.5 ? from.eval(q) : to.eval(q);
            }
            """,
        // Rows of the picture jump to the side and the colors divide, as a fault of a video signal.
        ["glitch"] = Head + """
            float hash(float n) { return fract(sin(n * 91.3458) * 47453.5453); }
            half4 main(float2 p) {
              float strength = sin(progress * 3.14159265);
              float row = floor(p.y / (iResolution.y * 0.045));
              float tick = floor(progress * 12.0);
              float shift = (hash(row + tick * 17.0) - 0.5) * iResolution.x * 0.18 * strength * step(0.55, hash(row * 3.0 + tick));
              float2 q = p + float2(shift, 0.0);
              float2 split = float2(iResolution.x * 0.012 * strength, 0.0);
              half4 a = half4(from.eval(q + split).r, from.eval(q).g, from.eval(q - split).b, 1.0);
              half4 b = half4(to.eval(q + split).r, to.eval(q).g, to.eval(q - split).b, 1.0);
              return progress < 0.5 ? a : b;
            }
            """,
        // The scene before goes to black, then the scene comes out of the black.
        ["fadeBlack"] = Head + """
            half4 main(float2 p) {
              half4 color = progress < 0.5 ? from.eval(p) : to.eval(p);
              float light = abs(progress * 2.0 - 1.0);
              return half4(color.rgb * light, 1.0);
            }
            """,
    };

    /// <summary>The names of the transitions that a shader of Limelight draws.</summary>
    public static IReadOnlyCollection<string> Names => Built.Keys;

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
