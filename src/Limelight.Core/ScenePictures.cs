using SkiaSharp;

namespace Limelight.Core;

/// <summary>
/// Makes one small picture of each scene of a timeline, for the presenter view and the scene overview. It draws a
/// picture at its first use and keeps it.
/// </summary>
public sealed class ScenePictures(Timeline timeline, int width, int height) : IDisposable
{
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);
    private readonly FrameRenderer _frames = new(timeline) { Live = true, FastVideo = true };
    private readonly Dictionary<int, SKImage> _pictures = [];

    /// <summary>
    /// The time of the frame that shows a scene. A scene builds its content up to its first wait, thus the frame at
    /// that wait shows more than the first frame of the scene.
    /// </summary>
    public static double Time(Timeline timeline, Scene scene)
    {
        var mark = timeline.Marks.Where(m => m.Kind is MarkKind.Hold or MarkKind.Choice && m.Time > scene.Start && m.Time <= scene.End).OrderBy(m => m.Time).FirstOrDefault();
        return mark is not null ? timeline.WaitTime(mark) : Math.Max(scene.Start, scene.End - scene.FadeOut - 1.0 / timeline.Fps);
    }

    /// <summary>The picture of a scene, by the index of the scene.</summary>
    public SKImage Of(int scene)
    {
        if (_pictures.TryGetValue(scene, out var picture)) return picture;
        var info = new SKImageInfo(timeline.Width, timeline.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var full = new SKBitmap(info);
        try
        {
            _frames.Render(Time(timeline, timeline.Scenes[scene])).CopyTo(full.GetPixelSpan());
        }
        catch (ScriptException)
        {
            // A scene that Limelight cannot draw shows as an empty picture. The window of the presentation reports the fault.
            full.Erase(new SKColor(0x1a, 0x1f, 0x29));
        }
        using var small = full.Resize(info.WithSize(Math.Max(1, width), Math.Max(1, height)), Sampling);
        return _pictures[scene] = SKImage.FromBitmap(small);
    }

    public void Dispose()
    {
        foreach (var picture in _pictures.Values) picture.Dispose();
        _frames.Dispose();
    }
}
