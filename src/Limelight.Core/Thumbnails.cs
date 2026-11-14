using SkiaSharp;

namespace Limelight.Core;

/// <summary>Draws the thumbnail of a presentation, with no window.</summary>
public static class Thumbnails
{
    /// <summary>The width of the PNG for a frame that is wider than it is high. A video site recommends this width.</summary>
    public const int Width = 1280;

    /// <summary>The pixels of the thumbnail at the size of the frame, or null if the presentation has no thumbnail.</summary>
    public static byte[]? Pixels(Timeline timeline)
    {
        if (timeline.Thumbnail is not { } thumbnail) return null;
        if (thumbnail.Picture.Length > 0)
        {
            using var picture = SKBitmap.Decode(thumbnail.Picture)
                ?? throw new ScriptException($"Limelight cannot read the thumbnail picture {thumbnail.Picture}.");
            using var frame = new SKBitmap(new SKImageInfo(timeline.Width, timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            using var canvas = new SKCanvas(frame);
            using var image = SKImage.FromBitmap(picture);
            canvas.DrawImage(image, new SKRect(0, 0, timeline.Width, timeline.Height), new SKSamplingOptions(SKCubicResampler.Mitchell));
            return frame.GetPixelSpan().ToArray();
        }
        using var frames = new FrameRenderer(thumbnail.Own ?? timeline);
        return frames.Render(thumbnail.At).ToArray();
    }

    /// <summary>
    /// The thumbnail as a PNG, or null if the presentation has no thumbnail. A frame that is wider than it is high
    /// gets the given width. A square frame and a tall frame get that number as their height.
    /// </summary>
    public static byte[]? Png(Timeline timeline, int width = Width)
    {
        if (Pixels(timeline) is not { } pixels) return null;
        var scale = (double)width / Math.Max(timeline.Width, timeline.Height);
        var (w, h) = ((int)Math.Round(timeline.Width * scale), (int)Math.Round(timeline.Height * scale));
        using var frame = new SKBitmap(new SKImageInfo(timeline.Width, timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        pixels.CopyTo(frame.GetPixelSpan());
        using var sized = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(sized))
        using (var image = SKImage.FromBitmap(frame))
            canvas.DrawImage(image, new SKRect(0, 0, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var data = sized.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
