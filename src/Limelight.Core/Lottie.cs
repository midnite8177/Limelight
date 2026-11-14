namespace Limelight.Core;

/// <summary>Reads a Lottie file: an animation of shapes that After Effects and other programs export as JSON.</summary>
public static class Lottie
{
    /// <summary>Opens the animation of a file. A file that is not a Lottie animation is an error.</summary>
    public static SkiaSharp.Skottie.Animation Open(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            if (SkiaSharp.Skottie.Animation.TryCreate(file, out var animation) && animation is not null) return animation;
        }
        catch (IOException e)
        {
            throw new ScriptException($"Limelight cannot read the Lottie file {path}: {e.Message}", e);
        }
        throw new ScriptException($"The file {path} is not a Lottie animation that Limelight can play.");
    }

    /// <summary>The size and the duration of the animation of a file.</summary>
    public static MediaInfo Probe(string path)
    {
        using var animation = Open(path);
        if (animation.Size.Width < 1 || animation.Size.Height < 1 || animation.Duration.TotalSeconds <= 0)
            throw new ScriptException($"The Lottie file {path} has no size or no duration.");
        return new MediaInfo((int)Math.Round(animation.Size.Width), (int)Math.Round(animation.Size.Height), animation.Duration.TotalSeconds);
    }
}
