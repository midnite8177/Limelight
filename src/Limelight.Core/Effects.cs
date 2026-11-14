using SkiaSharp;

namespace Limelight.Core;

/// <summary>
/// The effects that a shader draws from the picture of a node, of a group or of a scene. A shader gets that
/// picture ("content"), the size of the frame ("iResolution"), the time ("iTime") and the strength of the effect
/// from 0 to 1 ("iValue"). A script can give its own shader code as an effect.
/// </summary>
public static class Effects
{
    public const string Content = "content", Resolution = "iResolution", Time = "iTime", Value = "iValue";

    /// <summary>The name of the track of a node that holds the strength of its effect.</summary>
    public const string Track = "effect";

    private const string Head = """
        uniform shader content;
        uniform float2 iResolution;
        uniform float iTime;
        uniform float iValue;

        """;

    private static readonly Dictionary<string, string> Built = new()
    {
        // Light around the bright parts of the picture.
        ["glow"] = Head + """
            half4 main(float2 p) {
              half4 own = content.eval(p);
              half4 around = half4(0.0);
              float radius = iResolution.y * 0.022;
              for (int i = 0; i < 16; i++) {
                float angle = float(i) * 0.3926991;
                float reach = radius * (0.35 + 0.65 * fract(float(i) * 0.618));
                around += content.eval(p + float2(cos(angle), sin(angle)) * reach);
              }
              // The light is strong around the shape and weak on the shape, thus the shape keeps its colors.
              return own + around / 16.0 * iValue * (1.0 - own.a * 0.8);
            }
            """,
        // The picture with no color.
        ["gray"] = Head + """
            half4 main(float2 p) {
              half4 own = content.eval(p);
              half3 gray = half3(dot(own.rgb, half3(0.299, 0.587, 0.114)));
              return half4(mix(own.rgb, gray, iValue), own.a);
            }
            """,
        // The red part and the blue part of the picture move away from each other.
        ["chromatic"] = Head + """
            half4 main(float2 p) {
              float2 shift = (p - iResolution * 0.5) * 0.012 * iValue;
              half4 red = content.eval(p + shift);
              half4 own = content.eval(p);
              half4 blue = content.eval(p - shift);
              return half4(red.r, own.g, blue.b, max(own.a, max(red.a, blue.a)));
            }
            """,
        // Rows of the picture jump to the side, and the jump changes with the time.
        ["glitch"] = Head + """
            float hash(float n) { return fract(sin(n * 91.3458) * 47453.5453); }
            half4 main(float2 p) {
              float tick = floor(iTime * 9.0);
              float row = floor(p.y / (iResolution.y * 0.04));
              float jump = step(0.72, hash(row * 3.0 + tick)) * iValue;
              float2 q = p + float2((hash(row + tick * 17.0) - 0.5) * iResolution.x * 0.08 * jump, 0.0);
              float2 split = float2(iResolution.x * 0.006 * jump, 0.0);
              half4 own = content.eval(q);
              return half4(content.eval(q + split).r, own.g, content.eval(q - split).b, own.a);
            }
            """,
        // Small light and dark points, as the grain of film. The points change with the time.
        ["grain"] = Head + """
            half4 main(float2 p) {
              half4 own = content.eval(p);
              float noise = fract(sin(dot(floor(p) + floor(iTime * 24.0) * 7.31, float2(12.9898, 78.233))) * 43758.5453) - 0.5;
              return half4(own.rgb + half3(noise * 0.22 * iValue) * own.a, own.a);
            }
            """,
    };

    /// <summary>The names of the effects of Limelight.</summary>
    public static IReadOnlyCollection<string> Names => Built.Keys;

    /// <summary>True if an effect is the code of a shader, and not a name.</summary>
    public static bool IsCode(string effect) => effect.Contains("main", StringComparison.Ordinal) && effect.Contains('{');

    /// <summary>Reads the effect option: an empty text for no effect, a name, or shader code. Code that is not correct is an error.</summary>
    public static string Read(string effect)
    {
        if (effect is "" or "none") return "";
        if (IsCode(effect))
        {
            Compile(effect);
            return effect;
        }
        return Built.ContainsKey(effect)
            ? effect
            : throw new ScriptException($"The effect \"{effect}\" does not exist. Use none, {string.Join(", ", Built.Keys)}, or the code of a shader.");
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SKRuntimeEffect> Compiled = new();

    /// <summary>Compiles the shader of an effect, from its name or its code.</summary>
    public static SKRuntimeEffect Compile(string effect) => Compiled.GetOrAdd(Built.GetValueOrDefault(effect, effect), text =>
    {
        var made = SKRuntimeEffect.CreateShader(text, out var errors)
            ?? throw new ScriptException($"The shader code of the effect is not correct: {errors.Trim()} An effect has the function half4 main(float2 position), and it reads uniform shader {Content}. It can read uniform float2 {Resolution}, uniform float {Time} and uniform float {Value}.");
        if (!made.Children.Contains(Content))
            throw new ScriptException($"The shader code of the effect must read the picture: uniform shader {Content};");
        return made;
    });
}
