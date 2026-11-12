namespace Limelight.Core;

/// <summary>Finds the ffmpeg programs. A program in the folder of the Limelight program comes before a program on PATH.</summary>
public static class Tools
{
    public static string Ffmpeg => Find("ffmpeg");

    public static string Ffprobe => Find("ffprobe");

    public static string Missing(string name) =>
        $"Limelight cannot start {name}. Install ffmpeg and make sure that it is on PATH, or put the {name} program in {AppContext.BaseDirectory}.";

    private static string Find(string name)
    {
        var beside = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? name + ".exe" : name);
        return File.Exists(beside) ? beside : name;
    }
}
