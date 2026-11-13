using System.Diagnostics;

namespace Limelight.Core;

/// <summary>The platform of this computer.</summary>
public static class Platform
{
    /// <summary>
    /// The name of the platform, such as linux-arm64: the operating system and the processor. The runtime
    /// identifier of .NET is not that name on each computer. The .NET of Ubuntu gives a name such as ubuntu.26.04-arm64.
    /// </summary>
    public static string Current { get; } =
        (OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux") + "-"
        + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
}

/// <summary>Finds the ffmpeg programs. A program in the folder of the Limelight program comes before a program on PATH.</summary>
public static class Tools
{
    public static string Ffmpeg => Find("ffmpeg");

    public static string Ffprobe => Find("ffprobe");

    public static string Missing(string name) =>
        $"Limelight cannot start {name}. Install ffmpeg and make sure that it is on PATH, or put the {name} program in {AppContext.BaseDirectory}.";

    /// <summary>Runs ffmpeg to make a file, and waits for it. An ffmpeg failure becomes an error with the ffmpeg text.</summary>
    public static void RunFfmpeg(params string[] arguments)
    {
        var start = new ProcessStartInfo(Ffmpeg) { RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in (string[])["-v", "error", "-nostdin", "-y", .. arguments]) start.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(start)!;
            var errors = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new ScriptException($"ffmpeg failed to prepare an asset:\n{errors.Trim()}");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException(Missing("ffmpeg"), e);
        }
    }

    private static string Find(string name)
    {
        var beside = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? name + ".exe" : name);
        return File.Exists(beside) ? beside : name;
    }
}
