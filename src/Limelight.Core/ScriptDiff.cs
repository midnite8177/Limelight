using System.Globalization;
using SkiaSharp;

namespace Limelight.Core;

public enum SceneChangeKind { Same, Changed, New, Removed }

/// <summary>The difference of one scene between two versions of a presentation.</summary>
/// <param name="Scene">The name of the scene.</param>
/// <param name="OldDuration">The duration of the scene in the old version, or zero for a new scene.</param>
/// <param name="NewDuration">The duration of the scene in the new version, or zero for a removed scene.</param>
/// <param name="From">The first time, from the start of the scene, where the frames are different.</param>
/// <param name="To">The last time, from the start of the scene, where the frames are different.</param>
/// <param name="Worst">The time, from the start of the scene, of the frame with the largest difference.</param>
/// <param name="Line">The line of the scene in the new script, or zero.</param>
/// <param name="Different">True if a frame of the scene is different.</param>
public sealed record SceneChange(string Scene, SceneChangeKind Kind, double OldDuration, double NewDuration, double From = 0, double To = 0, double Worst = 0, int Line = 0, bool Different = false);

/// <summary>
/// Compares two versions of a presentation scene by scene. It compares the frames at times from the start of each
/// scene, thus a scene that only moved in time, because an earlier scene became longer, has no difference.
/// </summary>
public static class ScriptDiff
{
    /// <summary>The difference of a color channel below which two pixels are the same.</summary>
    private const int ChannelLimit = 8;

    /// <summary>The part of the pixels that must be different before two frames are different.</summary>
    private const double PixelLimit = 0.0001;

    private const int Cell = 640, Gap = 12, Label = 34;

    /// <param name="old">The old version.</param>
    /// <param name="current">The new version.</param>
    /// <param name="step">The time between two frames that the compare looks at, in seconds.</param>
    public static IReadOnlyList<SceneChange> Compare(Timeline old, Timeline current, double step = 0.5)
    {
        var changes = new List<SceneChange>();
        var sameSize = (old.Width, old.Height) == (current.Width, current.Height);
        using var oldFrames = new FrameRenderer(old);
        using var newFrames = new FrameRenderer(current);

        foreach (var scene in current.Scenes)
        {
            var duration = scene.End - scene.Start;
            if (old.Scenes.FirstOrDefault(s => s.Name == scene.Name) is not { } before)
            {
                changes.Add(new SceneChange(scene.Name, SceneChangeKind.New, 0, duration, 0, duration, ScenePictures.Time(current, scene) - scene.Start, scene.Line, true));
                continue;
            }

            var oldDuration = before.End - before.Start;
            double? from = null;
            double to = 0, worst = 0, most = -1;
            foreach (var time in Times(current, scene, step).Concat(Times(old, before, step)).Distinct().Order())
            {
                // A time after the end of a scene shows the last frame of that scene.
                var different = sameSize
                    ? Difference(oldFrames.Render(At(old, before, time)), newFrames.Render(At(current, scene, time)))
                    : 1;
                if (different <= PixelLimit) continue;
                from ??= time;
                to = time;
                if (different > most) (most, worst) = (different, time);
            }

            var changed = from is not null || Math.Abs(duration - oldDuration) > 0.5 / current.Fps;
            changes.Add(changed
                ? new SceneChange(scene.Name, SceneChangeKind.Changed, oldDuration, duration, from ?? 0, to, Math.Min(worst, duration), scene.Line, from is not null)
                : new SceneChange(scene.Name, SceneChangeKind.Same, oldDuration, duration, Line: scene.Line));
        }

        foreach (var scene in old.Scenes.Where(s => current.Scenes.All(c => c.Name != s.Name)))
            changes.Add(new SceneChange(scene.Name, SceneChangeKind.Removed, scene.End - scene.Start, 0));
        return changes;
    }

    /// <summary>The times, from the start of a scene, that the compare looks at: each step, each wait and the last frame.</summary>
    private static IEnumerable<double> Times(Timeline timeline, Scene scene, double step)
    {
        var duration = scene.End - scene.Start;
        for (var time = 0.0; time < duration; time += step) yield return Math.Round(time, 3);
        foreach (var mark in timeline.Marks.Where(m => m.Kind is MarkKind.Hold or MarkKind.Choice && m.Time > scene.Start && m.Time <= scene.End))
            yield return Math.Round(timeline.WaitTime(mark) - scene.Start, 3);
        yield return Math.Round(Math.Max(0, duration - 1.0 / timeline.Fps), 3);
    }

    private static double At(Timeline timeline, Scene scene, double time) =>
        scene.Start + Math.Clamp(time, 0, Math.Max(0, scene.End - scene.Start - 1.0 / timeline.Fps));

    /// <summary>The part of the pixels that are different in two frames of the same size.</summary>
    private static double Difference(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        var different = 0;
        for (var i = 0; i < first.Length; i += 4)
            if (Math.Abs(first[i] - second[i]) > ChannelLimit || Math.Abs(first[i + 1] - second[i + 1]) > ChannelLimit || Math.Abs(first[i + 2] - second[i + 2]) > ChannelLimit)
                different++;
        return different / (first.Length / 4.0);
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>The changes as lines of text for a person or an LLM.</summary>
    public static string Format(IReadOnlyList<SceneChange> changes, Timeline old, Timeline current)
    {
        var lines = new List<string>();
        if ((old.Width, old.Height) != (current.Width, current.Height))
            lines.Add($"The frame size changed from {old.Width} x {old.Height} to {current.Width} x {current.Height}, thus each frame is different.");
        if (!old.Scenes.Select(s => s.Name).Where(n => current.Scenes.Any(c => c.Name == n)).SequenceEqual(current.Scenes.Select(s => s.Name).Where(n => old.Scenes.Any(o => o.Name == n))))
            lines.Add("The sequence of the scenes changed.");

        foreach (var change in changes)
        {
            var line = change.Line > 0 ? $" (line {change.Line})" : "";
            var durations = Math.Abs(change.NewDuration - change.OldDuration) > 0.5 / current.Fps;
            lines.Add(change.Kind switch
            {
                SceneChangeKind.New => Text($"Scene \"{change.Scene}\"{line}: new, {change.NewDuration:0.##} s."),
                SceneChangeKind.Removed => $"Scene \"{change.Scene}\": removed.",
                SceneChangeKind.Same => $"Scene \"{change.Scene}\"{line}: no change.",
                _ => $"Scene \"{change.Scene}\"{line}: changed."
                    + (durations ? Text($" The duration changed from {change.OldDuration:0.##} to {change.NewDuration:0.##} s.") : "")
                    + (change.Different
                        ? Text($" The frames are different from {change.From:0.##} to {change.To:0.##} s after the start of the scene.")
                        : " The frames that the two versions have are the same."),
            });
        }

        var count = changes.Count(c => c.Kind != SceneChangeKind.Same);
        if (old.Marks.Count != current.Marks.Count) lines.Add($"The number of marks changed from {old.Marks.Count} to {current.Marks.Count}.");
        if (!old.Captions.Select(c => c.Text).SequenceEqual(current.Captions.Select(c => c.Text))) lines.Add("The captions changed.");
        if (!old.Notes.Select(n => n.Text).SequenceEqual(current.Notes.Select(n => n.Text))) lines.Add("The notes changed.");
        lines.Add(Text($"{count} of {changes.Count} scenes changed.")
            + (Math.Abs(old.Duration - current.Duration) > 0.5 / current.Fps ? Text($" The duration changed from {old.Duration:0.##} to {current.Duration:0.##} s.") : Text($" The duration is {current.Duration:0.##} s.")));
        return string.Join("\n", lines);
    }

    /// <summary>
    /// Writes a PNG with one row for each scene that changed: the old frame on the left and the new frame on the
    /// right, at the time of the largest difference. Returns the number of rows.
    /// </summary>
    public static int WritePng(Timeline old, Timeline current, IReadOnlyList<SceneChange> changes, string path, int most = 12)
    {
        var rows = changes.Where(c => c.Kind is SceneChangeKind.Changed or SceneChangeKind.New).Take(most).ToArray();
        if (rows.Length == 0) return 0;
        int oldHeight = Cell * old.Height / old.Width, newHeight = Cell * current.Height / current.Width, rowHeight = Math.Max(oldHeight, newHeight);
        using var bitmap = new SKBitmap(Gap * 3 + Cell * 2, Gap + rows.Length * (Label + rowHeight + Gap));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(0x20, 0x20, 0x20));
        using var font = new SKFont(Fonts.Default(), 20);
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White };
        using var oldFrames = new FrameRenderer(old);
        using var newFrames = new FrameRenderer(current);
        var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);

        for (var i = 0; i < rows.Length; i++)
        {
            var change = rows[i];
            var top = Gap + i * (Label + rowHeight + Gap);
            var text = string.Create(CultureInfo.InvariantCulture, $"{change.Scene}, {change.Worst:0.##} s after its start: old | new");
            canvas.DrawText(text, Gap, top + 24, SKTextAlign.Left, font, paint);
            if (old.Scenes.FirstOrDefault(s => s.Name == change.Scene) is { } before)
                Draw(oldFrames, old, At(old, before, change.Worst), SKRect.Create(Gap, top + Label, Cell, oldHeight));
            else
                canvas.DrawText("This scene is new.", Gap + 20, top + Label + 40, SKTextAlign.Left, font, paint);
            var scene = current.Scenes.First(s => s.Name == change.Scene);
            Draw(newFrames, current, At(current, scene, change.Worst), SKRect.Create(Gap * 2 + Cell, top + Label, Cell, newHeight));
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
        return rows.Length;

        void Draw(FrameRenderer frames, Timeline timeline, double time, SKRect box)
        {
            using var frame = new SKBitmap(new SKImageInfo(timeline.Width, timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            frames.Render(time).CopyTo(frame.GetPixelSpan());
            using var image = SKImage.FromBitmap(frame);
            canvas.DrawImage(image, box, sampling);
        }
    }
}
