using System.Globalization;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>
/// Writes a handout as a PDF: one picture for each scene and each wait, two on each page, with the title of the
/// scene and the note of the presenter below each picture.
/// </summary>
public static class Handout
{
    private const float Margin = 44, Gap = 14;

    /// <summary>The sizes of the paper in points, where one point is 1/72 of an inch.</summary>
    public static readonly IReadOnlyDictionary<string, (float Width, float Height)> Papers = new Dictionary<string, (float, float)>
    {
        ["letter"] = (612, 792),
        ["a4"] = (595, 842),
    };

    /// <summary>Writes the handout and returns the number of its pages.</summary>
    /// <param name="notes">True to print the note below each picture.</param>
    public static int Write(Timeline timeline, string path, string paper = "letter", bool notes = true)
    {
        if (!Papers.TryGetValue(paper, out var size))
            throw new ScriptException($"The paper \"{paper}\" does not exist. Use {string.Join(" or ", Papers.Keys)}.");
        var times = Review.SheetTimes(timeline);
        if (times.Count == 0) throw new ScriptException("The handout has no pictures. Add a scene that has a duration.");

        using var stream = File.Create(path);
        using var document = SKDocument.CreatePdf(stream);
        using var frames = new FrameRenderer(timeline);
        using var bold = new SKFont(Fonts.Default(bold: true), 12);
        using var plain = new SKFont(Fonts.Default(), 10.5f);
        using var small = new SKFont(Fonts.Default(), 8.5f);
        using var ink = new SKPaint { IsAntialias = true, Color = new SKColor(0x1a, 0x1a, 0x1a) };
        using var dim = new SKPaint { IsAntialias = true, Color = new SKColor(0x70, 0x70, 0x70) };
        using var edge = new SKPaint { IsAntialias = true, Color = new SKColor(0xb0, 0xb0, 0xb0), Style = SKPaintStyle.Stroke, StrokeWidth = 0.5f };

        float width = size.Width - Margin * 2, half = (size.Height - Margin * 2) / 2;
        // The picture has the shape of the frame, and it leaves space below it for the title and the note.
        var pictureHeight = Math.Min(width * timeline.Height / timeline.Width, half - 96);
        var pictureWidth = pictureHeight * timeline.Width / timeline.Height;
        // The thumbnail is the cover page: one picture with the full width of the text area.
        var cover = Thumbnails.Pixels(timeline);
        var first = cover is null ? 0 : 1;
        var pages = (times.Count + 1) / 2 + first;
        if (cover is not null)
        {
            var canvas = document.BeginPage(size.Width, size.Height);
            var coverHeight = width * timeline.Height / timeline.Width;
            var box = SKRect.Create(Margin, (size.Height - coverHeight) / 2, width, coverHeight);
            using (var image = Jpeg(cover, timeline)) canvas.DrawImage(image, box, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            canvas.DrawRect(box, edge);
            canvas.DrawText($"1 of {pages}", size.Width / 2, size.Height - 22, SKTextAlign.Center, small, dim);
            document.EndPage();
        }

        for (var page = 0; page < pages - first; page++)
        {
            var canvas = document.BeginPage(size.Width, size.Height);
            for (var slot = 0; slot < 2 && page * 2 + slot < times.Count; slot++)
            {
                var time = times[page * 2 + slot];
                var scene = timeline.SceneAt(time)!;
                var top = Margin + slot * half;
                var box = SKRect.Create(Margin + (width - pictureWidth) / 2, top, pictureWidth, pictureHeight);
                using (var image = Picture(frames, timeline, time)) canvas.DrawImage(image, box, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                canvas.DrawRect(box, edge);

                var index = timeline.Scenes.Index().First(s => ReferenceEquals(s.Item, scene)).Index;
                var y = box.Bottom + Gap + 10;
                canvas.DrawText($"{index + 1}. {scene.Label}", Margin, y, SKTextAlign.Left, bold, ink);
                canvas.DrawText(string.Create(CultureInfo.InvariantCulture, $"{(int)time / 60}:{(int)time % 60:00}"), size.Width - Margin, y, SKTextAlign.Right, small, dim);

                // At a wait, the note is the note from before the mark, as in the presenter view.
                var waiting = timeline.Marks.Any(m => m.Kind is MarkKind.Hold or MarkKind.Choice && m.Time == time);
                var note = notes ? timeline.NoteAt(time, waiting)?.Text ?? "" : "";
                var lines = TextLayout.Of(note, plain, width, 14).Lines;
                var last = top + half - 18;
                y += 18;
                for (var i = 0; i < lines.Count && note.Length > 0 && y <= last; i++, y += 14)
                    canvas.DrawText(y + 14 > last && i < lines.Count - 1 ? lines[i] + " …" : lines[i], Margin, y, SKTextAlign.Left, plain, ink);
            }
            canvas.DrawText($"{page + 1 + first} of {pages}", size.Width / 2, size.Height - 22, SKTextAlign.Center, small, dim);
            document.EndPage();
        }
        document.Close();
        return pages;
    }

    /// <summary>A frame as a JPEG picture, thus the PDF is small.</summary>
    private static SKImage Picture(FrameRenderer frames, Timeline timeline, double time) => Jpeg(frames.Render(time), timeline);

    private static SKImage Jpeg(ReadOnlySpan<byte> pixels, Timeline timeline)
    {
        using var full = new SKBitmap(new SKImageInfo(timeline.Width, timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        pixels.CopyTo(full.GetPixelSpan());
        var width = Math.Min(timeline.Width, 1280);
        using var scaled = full.Resize(new SKImageInfo(width, width * timeline.Height / timeline.Width), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var data = scaled.Encode(SKEncodedImageFormat.Jpeg, 85);
        return SKImage.FromEncodedData(data);
    }
}
