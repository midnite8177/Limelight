using SkiaSharp;

namespace Limelight.Core;

/// <summary>
/// Draws all scenes of a timeline as small pictures in a grid, with the number and the name of each scene. The
/// presenter selects a scene there to go to it. The picture has the size of a frame, and its pixels are RGBA.
/// </summary>
public sealed class SceneOverview : IDisposable
{
    private static readonly SKColor Back = new(0x0e, 0x11, 0x16), Dim = new(0x8b, 0x97, 0xa8), Bright = new(0xf2, 0xf5, 0xf9), Selected = new(0xff, 0xb0, 0x00);
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    private readonly Timeline _timeline;
    private readonly SKBitmap _bitmap;
    private readonly SKCanvas _canvas;
    private readonly ScenePictures _pictures;
    private readonly float _cellWidth, _pictureHeight, _labelHeight, _gap, _left, _top;
    private (int Selected, int Current)? _drawn;

    public SceneOverview(Timeline timeline)
    {
        _timeline = timeline;
        _bitmap = new SKBitmap(new SKImageInfo(timeline.Width, timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        _canvas = new SKCanvas(_bitmap);

        var count = Math.Max(1, timeline.Scenes.Count);
        Columns = (int)Math.Ceiling(Math.Sqrt(count));
        Rows = (int)Math.Ceiling(count / (double)Columns);
        float width = timeline.Width, height = timeline.Height;
        _gap = height * 0.04f;
        // The cells are as wide as the frame permits. If the rows are then too high, all cells become smaller.
        _cellWidth = (width - _gap * (Columns + 1)) / Columns;
        _labelHeight = Math.Max(14, height * 0.04f);
        _pictureHeight = _cellWidth * height / width;
        var scale = Math.Min(1, (height - _gap * (Rows + 1) - _labelHeight * Rows) / (_pictureHeight * Rows));
        _cellWidth *= scale;
        _pictureHeight *= scale;
        _left = (width - Columns * _cellWidth - (Columns - 1) * _gap) / 2;
        _top = (height - Rows * (_pictureHeight + _labelHeight) - (Rows - 1) * _gap) / 2;
        _pictures = new ScenePictures(timeline, (int)_cellWidth, (int)_pictureHeight);
    }

    public int Columns { get; }

    public int Rows { get; }

    /// <summary>The box of the picture of a scene in the frame.</summary>
    public SKRect Box(int scene) => SKRect.Create(
        _left + scene % Columns * (_cellWidth + _gap), _top + scene / Columns * (_pictureHeight + _labelHeight + _gap), _cellWidth, _pictureHeight);

    /// <summary>The scene at a point of the frame, or null if the point is not on a scene.</summary>
    public int? SceneAt(float x, float y)
    {
        for (var i = 0; i < _timeline.Scenes.Count; i++)
        {
            var box = Box(i);
            if (x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom + _labelHeight) return i;
        }
        return null;
    }

    /// <summary>The scene after a move from a scene by a number of columns and rows. A move that leaves the grid stops at its edge.</summary>
    public int Move(int scene, int columns, int rows)
    {
        var count = _timeline.Scenes.Count;
        if (count == 0) return 0;
        var next = scene + columns;
        if (rows != 0 && scene + rows * Columns is var other and >= 0 && other < count) next = other;
        return Math.Clamp(next, 0, count - 1);
    }

    /// <summary>Draws the overview and returns its pixels. The next call overwrites the returned memory.</summary>
    /// <param name="selected">The index of the scene that the presenter selected.</param>
    /// <param name="current">The index of the scene at the time position, or -1.</param>
    public ReadOnlySpan<byte> Draw(int selected, int current)
    {
        if (_drawn == (selected, current)) return _bitmap.GetPixelSpan();
        _drawn = (selected, current);

        _canvas.Clear(Back);
        using var paint = new SKPaint { IsAntialias = true };
        using var font = new SKFont(Fonts.Default(), _labelHeight * 0.62f);
        using var bold = new SKFont(Fonts.Default(bold: true), _labelHeight * 0.62f);
        var line = Math.Max(2, _timeline.Height / 270f);
        for (var i = 0; i < _timeline.Scenes.Count; i++)
        {
            var box = Box(i);
            _canvas.DrawImage(_pictures.Of(i), box, Sampling);

            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = i == selected ? line * 2 : line / 2;
            paint.Color = i == selected ? Selected : Dim.WithAlpha(120);
            var edge = box;
            edge.Inflate(paint.StrokeWidth / 2, paint.StrokeWidth / 2);
            _canvas.DrawRect(edge, paint);
            paint.Style = SKPaintStyle.Fill;

            var number = $"{i + 1}";
            var text = _timeline.Scenes[i].Label + (i == current ? "  (now)" : "");
            var y = box.Bottom + _labelHeight * 0.78f;
            paint.Color = i == selected ? Selected : Dim;
            _canvas.DrawText(number, box.Left, y, SKTextAlign.Left, bold, paint);
            var x = box.Left + bold.MeasureText(number) + _labelHeight * 0.4f;
            // A name that is too wide loses its end.
            while (text.Length > 1 && x + font.MeasureText(text) > box.Right) text = text[..^2] + "…";
            paint.Color = i == selected ? Bright : Dim;
            _canvas.DrawText(text, x, y, SKTextAlign.Left, font, paint);
        }
        return _bitmap.GetPixelSpan();
    }

    public void Dispose()
    {
        _pictures.Dispose();
        _canvas.Dispose();
        _bitmap.Dispose();
    }
}
