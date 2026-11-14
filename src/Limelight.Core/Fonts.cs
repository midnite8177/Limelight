using System.Collections.Concurrent;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>
/// Gives the typeface of a text node. The default typeface is Inter, and the typeface for code is JetBrains Mono.
/// The two are inside Limelight, thus text has the same shapes and the same layout on each platform. A node can
/// also name a font file.
/// </summary>
public static class Fonts
{
    private static readonly ConcurrentDictionary<string, SKTypeface> Files = new();
    private static readonly Lazy<SKTypeface> Regular = new(() => Embedded("Inter-Regular.ttf"));
    private static readonly Lazy<SKTypeface> Bold = new(() => Embedded("Inter-Bold.ttf"));
    private static readonly Lazy<SKTypeface> MonoRegular = new(() => Embedded("JetBrainsMono-Regular.ttf"));
    private static readonly Lazy<SKTypeface> MonoBold = new(() => Embedded("JetBrainsMono-Bold.ttf"));

    /// <summary>The default typeface.</summary>
    public static SKTypeface Default(bool bold = false) => bold ? Bold.Value : Regular.Value;

    /// <summary>The monospace typeface, for code. Each of its characters has the same width.</summary>
    public static SKTypeface Mono(bool bold = false) => bold ? MonoBold.Value : MonoRegular.Value;

    /// <summary>Makes the font of a text node at its size.</summary>
    public static SKFont For(Node node) => For(node, node.Bold);

    /// <summary>Makes the font of a text node at its size, in the regular weight or in the bold weight.</summary>
    public static SKFont For(Node node, bool bold) => For(node, bold, node.Mono);

    /// <summary>Makes the font of a text node at its size, with a weight, and in the usual typeface or the monospace typeface.</summary>
    public static SKFont For(Node node, bool bold, bool mono)
    {
        // The typeface of code is a little larger than the text typeface at the same size, thus code in a line of text is smaller.
        if (mono && !node.Mono) return new SKFont(Mono(bold), (float)node.Size * 0.92f);
        if (node.Font.Length == 0) return new SKFont(node.Mono ? Mono(bold) : Default(bold), (float)node.Size);

        var typeface = Files.GetOrAdd(node.Font, path => SKTypeface.FromFile(path)
            ?? throw new ScriptException($"Limelight cannot read the font \"{path}\"."));
        // A font file holds one weight, thus Skia makes the bold form of its shapes.
        return new SKFont(typeface, (float)node.Size) { Embolden = bold };
    }

    private static SKTypeface Embedded(string name)
    {
        using var stream = typeof(Fonts).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The font {name} is not in the Limelight assembly.");
        return SKTypeface.FromStream(stream);
    }
}
