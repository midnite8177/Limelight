using SkiaSharp;

namespace Limelight.Core;

/// <summary>Writes one PNG that shows frames from the full timeline, each with a label below it.</summary>
public static class ContactSheet
{
    private const int LabelHeight = 28, Gap = 8;

    /// <summary>The times of a sheet: the middle of each of <paramref name="count"/> equal parts, and each mark.</summary>
    public static IReadOnlyList<double> Times(Timeline timeline, int count)
    {
        var even = Enumerable.Range(0, count).Select(i => (i + 0.5) * timeline.Duration / count);
        var marks = timeline.Marks.SelectMany(m => m.Kind switch
        {
            MarkKind.Loop => (double[])[m.Time, m.LoopStart ?? m.Time],
            MarkKind.Jump or MarkKind.State => [],
            _ => [timeline.WaitTime(m)],
        });
        return even.Concat(marks)
            .Select(t => Math.Round(Math.Floor(t * timeline.Fps + 1e-9) / timeline.Fps, 6))
            .Distinct().Order().ToArray();
    }

    /// <param name="timeline">The timeline.</param>
    /// <param name="times">The time of each frame of the sheet.</param>
    /// <param name="path">The PNG file to write.</param>
    /// <param name="columns">The number of frames in one row.</param>
    /// <param name="captions">True to draw the captions into the frames.</param>
    /// <param name="cellWidth">The width of each frame on the sheet, in pixels.</param>
    /// <param name="live">True to draw the frames as the live player shows them. If false, the frames are as in the MP4.</param>
    /// <param name="thumbnail">True to show the thumbnail of the presentation as the first picture, if the presentation has one.</param>
    public static void Write(Timeline timeline, IReadOnlyList<double> times, string path, int columns = 4, bool captions = false, int cellWidth = 480, bool live = false, bool thumbnail = false)
    {
        if (times.Count == 0) throw new ScriptException("The sheet has no frames. Add a scene that has a duration.");
        var poster = thumbnail ? Thumbnails.Pixels(timeline) : null;
        var first = poster is null ? 0 : 1;
        columns = Math.Min(columns, times.Count + first);
        var rows = (times.Count + first + columns - 1) / columns;
        var cellHeight = cellWidth * timeline.Height / timeline.Width;
        var width = Gap + columns * (cellWidth + Gap);
        var height = Gap + rows * (cellHeight + LabelHeight + Gap);

        using var sheet = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(sheet);
        using var renderer = new FrameRenderer(timeline) { ShowCaptions = captions, Live = live };
        using var font = new SKFont(Fonts.Default(), 16);
        using var text = new SKPaint { IsAntialias = true, Color = SKColors.White };
        using var hold = new SKPaint { IsAntialias = true, Color = new SKColor(255, 176, 0) };
        canvas.Clear(new SKColor(32, 32, 32));

        if (poster is not null)
        {
            using var full = new SKBitmap(new SKImageInfo(timeline.Width, timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            poster.CopyTo(full.GetPixelSpan());
            using var image = SKImage.FromBitmap(full);
            canvas.DrawImage(image, new SKRect(Gap, Gap, Gap + cellWidth, Gap + cellHeight), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            canvas.DrawText("thumbnail", Gap, Gap + cellHeight + 20, SKTextAlign.Left, font, text);
        }

        for (var i = 0; i < times.Count; i++)
        {
            var time = times[i];
            float x = Gap + (i + first) % columns * (cellWidth + Gap);
            float y = Gap + (i + first) / columns * (cellHeight + LabelHeight + Gap);
            renderer.DrawTo(canvas, time, new SKRect(x, y, x + cellWidth, y + cellHeight));

            // The frame of a mark is the frame that contains the time of the mark.
            bool Near(double? other) => other is { } value && value - time > -1e-6 && value - time < 1.0 / timeline.Fps - 1e-6;
            var mark = timeline.Marks.Any(m => m.Kind == MarkKind.Hold && Near(timeline.WaitTime(m))) ? " | hold"
                : timeline.Marks.Any(m => Near(m.LoopStart)) ? " | loop start"
                : timeline.Marks.Any(m => m.Kind == MarkKind.Loop && Near(m.Time)) ? " | loop end"
                : timeline.Marks.Any(m => m.Kind == MarkKind.Choice && Near(timeline.WaitTime(m))) ? " | choice"
                : "";
            var label = $"{time:0.00} s | {timeline.SceneAt(time)?.Name}{mark}";
            canvas.DrawText(label, x, y + cellHeight + 20, SKTextAlign.Left, font, mark.Length > 0 ? hold : text);
        }

        canvas.Flush();
        using var data = sheet.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
    }
}
