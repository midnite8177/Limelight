using System.Security.Cryptography;
using Limelight.Core;
using SkiaSharp;
using Svg.Skia;

namespace Limelight.Svg;

/// <summary>
/// Changes an SVG file into a PNG file, which all other parts of Limelight use as an image. Only the program that
/// records a script needs this. The live player gets the PNG from the bundle, thus it does not hold the SVG library.
/// </summary>
public sealed class SvgImages : ISvgImages
{
    /// <summary>Makes SVG files available to the image function of a script.</summary>
    public static void Register() => ScriptHost.SvgImages ??= new SvgImages();

    public (double Width, double Height) Size(string path)
    {
        using var svg = Load(path);
        var box = svg.Picture!.CullRect;
        return (box.Width, box.Height);
    }

    public string ToPng(string path, double scale)
    {
        // The PNG of a file that did not change comes from a cache.
        var key = Convert.ToHexString(SHA256.HashData([.. File.ReadAllBytes(path), .. BitConverter.GetBytes(Math.Round(scale, 3))]))[..24];
        var folder = Path.Combine(Path.GetTempPath(), "limelight", "svg");
        var png = Path.Combine(folder, key + ".png");
        if (File.Exists(png)) return png;

        using var svg = Load(path);
        var box = svg.Picture!.CullRect;
        using var bitmap = new SKBitmap(new SKImageInfo(Math.Max(1, (int)Math.Ceiling(box.Width * scale)), Math.Max(1, (int)Math.Ceiling(box.Height * scale)), SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale((float)scale);
            canvas.Translate(-box.Left, -box.Top);
            canvas.DrawPicture(svg.Picture);
        }
        Directory.CreateDirectory(folder);
        var partial = $"{png}.{Environment.ProcessId}";
        using (var data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
        using (var file = File.Create(partial))
            data.SaveTo(file);
        File.Move(partial, png, overwrite: true);
        return png;
    }

    private static SKSvg Load(string path)
    {
        var svg = new SKSvg();
        try
        {
            if (svg.Load(path) is null || svg.Picture is null || svg.Picture.CullRect.IsEmpty)
                throw new ScriptException($"Limelight cannot read the SVG file \"{path}\", or the file has no size.");
        }
        catch (Exception e) when (e is System.Xml.XmlException or IOException)
        {
            svg.Dispose();
            throw new ScriptException($"Limelight cannot read the SVG file \"{path}\": {e.Message}", e);
        }
        return svg;
    }
}
