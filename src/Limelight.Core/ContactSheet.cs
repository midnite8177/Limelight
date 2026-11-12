using SkiaSharp;

namespace Limelight.Core;

/// <summary>Writes one PNG that shows frames from the full timeline, each with a label below it.</summary>
public static class ContactSheet
{
    private const int CellWidth = 480, LabelHeight = 28, Gap = 8;

    /// <summary>The times of a sheet: the middle of each of <paramref name="count"/> equal parts, and each mark.</summary>
    public static IReadOnlyList<double> Times(Timeline timeline, int count)
    {
        var even = Enumerable.Range(0, count).Select(i => (i + 0.5) * timeline.Duration / count);
        var marks = timeline.Marks.SelectMany(m => m.Kind switch
        {
            MarkKind.Loop => (double[])[m.Time, m.LoopStart ?? m.Time],
            MarkKind.Jump => [],
            _ => [timeline.WaitTime(m)],
        });
        return even.Concat(marks)
            .Select(t => Math.Round(Math.Floor(t * timeline.Fps + 1e-9) / timeline.Fps, 6))
            .Distinct().Order().ToArray();
    }

    public static void Write(Timeline timeline, IReadOnlyList<double> times, string path, int columns = 4, bool captions = false)
    {
        if (times.Count == 0) throw new ScriptException("The sheet has no frames. Add a scene that has a duration.");
        columns = Math.Min(columns, times.Count);
        var rows = (times.Count + columns - 1) / columns;
        var cellHeight = CellWidth * timeline.Height / timeline.Width;
        var width = Gap + columns * (CellWidth + Gap);
        var height = Gap + rows * (cellHeight + LabelHeight + Gap);

        using var sheet = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(sheet);
        using var renderer = new FrameRenderer(timeline) { ShowCaptions = captions };
        using var font = new SKFont(Fonts.Default(), 16);
        using var text = new SKPaint { IsAntialias = true, Color = SKColors.White };
        using var hold = new SKPaint { IsAntialias = true, Color = new SKColor(255, 176, 0) };
        canvas.Clear(new SKColor(32, 32, 32));

        for (var i = 0; i < times.Count; i++)
        {
            var time = times[i];
            float x = Gap + i % columns * (CellWidth + Gap);
            float y = Gap + i / columns * (cellHeight + LabelHeight + Gap);
            renderer.DrawTo(canvas, time, new SKRect(x, y, x + CellWidth, y + cellHeight));

            bool Near(double? other) => other is { } value && Math.Abs(value - time) < 0.5 / timeline.Fps;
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
