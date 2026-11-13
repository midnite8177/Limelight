using System.Globalization;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>The data that the presenter view shows. The view draws again only when this data changes.</summary>
/// <param name="Scene">The index of the current scene, or -1.</param>
/// <param name="Note">The note at the time position, or an empty text.</param>
/// <param name="Status">The state of the playback, such as a wait at a mark.</param>
/// <param name="Waits">True if the playback waits for the presenter.</param>
/// <param name="Seconds">The time since the start of the presentation, in full seconds.</param>
/// <param name="Clock">The time of day.</param>
public sealed record PresenterState(int Scene, string Note, string Status, bool Waits, int Seconds, string Clock)
{
    public static PresenterState From(PreviewSession session, TimeSpan elapsed, DateTime now)
    {
        var timeline = session.Timeline;
        var scene = -1;
        for (var i = 0; i < timeline.Scenes.Count; i++)
            if (ReferenceEquals(timeline.Scenes[i], session.Scene)) scene = i;
        var (status, waits) = session.Choice?.Choices is { } choices
            ? ("Choice: press " + string.Join(", ", choices.Select(c => $"{c.Key} ({c.Value})")), true)
            : session.Looping ? ("Loop: press Space to continue", true)
            : session.Playing ? ("Play", false)
            : session.Holding ? ("Wait: press Space to continue", true)
            : session.Time >= timeline.Duration ? ("End of the presentation", false)
            : ("Pause", false);
        return new PresenterState(scene, timeline.NoteAt(session.Time, session.Holding || session.Choice is not null)?.Text ?? "", status, waits,
            (int)elapsed.TotalSeconds, now.ToString("HH:mm", CultureInfo.InvariantCulture));
    }
}

/// <summary>
/// Draws the view for the presenter: the notes, a picture of the scene that follows, the time since the start, the
/// time of day and the state of the playback. The view keeps an empty box for the current frame, which the window
/// draws there. The pixels are RGBA, 8 bits for each channel.
/// </summary>
public sealed class PresenterView : IDisposable
{
    public const int Width = 1600, Height = 900;

    private static readonly SKRect CurrentArea = new(40, 76, 920, 571);
    private static readonly SKRect NextArea = new(960, 76, 1560, 413.5f);
    private static readonly SKRect NoteArea = new(40, 650, 1560, 870);
    private static readonly SKColor Back = new(0x0e, 0x11, 0x16), Panel = new(0x1a, 0x1f, 0x29), Dim = new(0x8b, 0x97, 0xa8);
    private static readonly SKColor Bright = new(0xf2, 0xf5, 0xf9), Wait = new(0xff, 0xb0, 0x00), Go = new(0x6f, 0xd0, 0x7a);
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    private readonly Timeline _timeline;
    private readonly SKBitmap _bitmap = new(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul));
    private readonly SKCanvas _canvas;
    private readonly FrameRenderer _frames;
    private readonly Dictionary<int, SKImage> _pictures = [];

    public PresenterView(Timeline timeline)
    {
        _timeline = timeline;
        _canvas = new SKCanvas(_bitmap);
        _frames = new FrameRenderer(timeline) { Live = true, FastVideo = true };
    }

    /// <summary>The box of the current frame in the view. It has the shape of the frame of the presentation.</summary>
    public SKRect FrameBox => Fit(CurrentArea, _timeline.Width, _timeline.Height);

    /// <summary>
    /// The time of the frame that shows a scene in the view. A scene builds its content up to its first wait, thus
    /// the frame at that wait shows more than the first frame of the scene.
    /// </summary>
    public static double PictureTime(Timeline timeline, Scene scene)
    {
        var mark = timeline.Marks.Where(m => m.Kind is MarkKind.Hold or MarkKind.Choice && m.Time > scene.Start && m.Time <= scene.End).OrderBy(m => m.Time).FirstOrDefault();
        return mark is not null ? timeline.WaitTime(mark) : Math.Max(scene.Start, scene.End - scene.FadeOut - 1.0 / timeline.Fps);
    }

    /// <summary>Draws the view and returns its pixels. The next call overwrites the returned memory.</summary>
    public ReadOnlySpan<byte> Draw(PresenterState state)
    {
        _canvas.Clear(Back);
        using var paint = new SKPaint { IsAntialias = true };
        using var label = new SKFont(Fonts.Default(bold: true), 22);
        using var name = new SKFont(Fonts.Default(), 22);

        var scenes = _timeline.Scenes;
        var current = state.Scene >= 0 ? $"{state.Scene + 1} of {scenes.Count}: {scenes[state.Scene].Name}" : "";
        Line("NOW", label, Dim, 40, 54);
        Line(current, name, Bright, 40 + label.MeasureText("NOW") + 16, 54, CurrentArea.Right);
        paint.Color = SKColors.Black;
        _canvas.DrawRect(FrameBox, paint);

        Line("NEXT", label, Dim, NextArea.Left, 54);
        var next = state.Scene + 1;
        if (state.Scene >= 0 && next < scenes.Count)
        {
            Line($"{next + 1} of {scenes.Count}: {scenes[next].Name}", name, Bright, NextArea.Left + label.MeasureText("NEXT") + 16, 54, NextArea.Right);
            _canvas.DrawImage(Picture(next), Fit(NextArea, _timeline.Width, _timeline.Height), Sampling);
        }
        else
        {
            paint.Color = Panel;
            _canvas.DrawRect(NextArea, paint);
            using var end = new SKFont(Fonts.Default(), 30);
            Line("The last scene", end, Dim, NextArea.MidX - end.MeasureText("The last scene") / 2, NextArea.MidY + 10);
        }

        using var large = new SKFont(Fonts.Default(bold: true), 96);
        using var medium = new SKFont(Fonts.Default(), 40);
        var elapsed = state.Seconds >= 3600
            ? $"{state.Seconds / 3600}:{state.Seconds / 60 % 60:00}:{state.Seconds % 60:00}"
            : $"{state.Seconds / 60:00}:{state.Seconds % 60:00}";
        Line(elapsed, large, Bright, NextArea.Left, 520);
        Line(state.Clock, medium, Dim, NextArea.Right - medium.MeasureText(state.Clock), 520);
        using var status = new SKFont(Fonts.Default(bold: true), 30);
        Line(state.Status, status, state.Waits ? Wait : state.Status == "Play" ? Go : Dim, NextArea.Left, 571, NextArea.Right);

        Line("NOTES", label, Dim, NoteArea.Left, 628);
        DrawNote(state.Note);
        return _bitmap.GetPixelSpan();

        void Line(string text, SKFont font, SKColor color, float x, float y, float right = Width)
        {
            // A text that is too wide loses its end.
            while (text.Length > 1 && x + font.MeasureText(text) > right) text = text[..^2] + "…";
            paint.Color = color;
            _canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint);
        }

        void DrawNote(string note)
        {
            if (note.Length == 0)
            {
                Line("This scene has no note.", name, Dim, NoteArea.Left, NoteArea.Top + 30);
                return;
            }
            // The text is as large as possible. A long note gets a smaller text, thus the presenter sees all of it.
            for (var size = 46f; ; size -= 2)
            {
                using var font = new SKFont(Fonts.Default(), size);
                var block = TextLayout.Of(note, font, NoteArea.Width, size * 1.3f);
                if (block.Height > NoteArea.Height && size > 20) continue;
                paint.Color = Bright;
                var y = NoteArea.Top + size;
                foreach (var line in block.Lines)
                {
                    if (y > NoteArea.Bottom + size * 0.3f) break;
                    _canvas.DrawText(line, NoteArea.Left, y, SKTextAlign.Left, font, paint);
                    y += block.LineHeight;
                }
                return;
            }
        }
    }

    /// <summary>Draws the view with a frame of the presentation in its box, and writes it to a PNG file.</summary>
    public void WritePng(PresenterState state, ReadOnlySpan<byte> frame, string path)
    {
        Draw(state);
        using var picture = new SKBitmap(new SKImageInfo(_timeline.Width, _timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        frame.CopyTo(picture.GetPixelSpan());
        using var image = SKImage.FromBitmap(picture);
        _canvas.DrawImage(image, FrameBox, Sampling);
        using var data = _bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
    }

    private SKImage Picture(int scene)
    {
        if (_pictures.TryGetValue(scene, out var picture)) return picture;
        using var full = new SKBitmap(new SKImageInfo(_timeline.Width, _timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        try
        {
            _frames.Render(PictureTime(_timeline, _timeline.Scenes[scene])).CopyTo(full.GetPixelSpan());
        }
        catch (ScriptException)
        {
            // A scene that Limelight cannot draw shows as an empty picture. The audience window reports the fault.
            full.Erase(Panel);
        }
        // The view keeps a small copy, because a presentation can have many scenes.
        var box = Fit(NextArea, _timeline.Width, _timeline.Height);
        using var small = full.Resize(new SKImageInfo((int)box.Width, (int)box.Height, SKColorType.Rgba8888, SKAlphaType.Premul), Sampling);
        return _pictures[scene] = SKImage.FromBitmap(small);
    }

    /// <summary>The largest box with the shape of a frame that goes into an area, at the top left of the area.</summary>
    private static SKRect Fit(SKRect area, int width, int height)
    {
        var scale = Math.Min(area.Width / width, area.Height / height);
        return SKRect.Create(area.Left, area.Top, width * scale, height * scale);
    }

    public void Dispose()
    {
        foreach (var picture in _pictures.Values) picture.Dispose();
        _frames.Dispose();
        _canvas.Dispose();
        _bitmap.Dispose();
    }
}
