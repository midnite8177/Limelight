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

/// <summary>
/// Finds the ffmpeg programs. A program in the folder of the Limelight program comes first, then the program that
/// the host program supplies, then a program on PATH.
/// </summary>
public static class Tools
{
    public static string Ffmpeg => Resolve("ffmpeg", Provider);

    public static string Ffprobe => Resolve("ffprobe", Provider);

    /// <summary>
    /// A function of the host program that gives the path of an ffmpeg program from its name, or null if it has
    /// none. The command-line program sets it to the ffmpeg that Limelight downloads. The player sets nothing,
    /// because it needs no ffmpeg.
    /// </summary>
    public static Func<string, string?>? Provider { get; set; }

    /// <summary>The command that installs ffmpeg on this computer.</summary>
    private static string Install =>
        OperatingSystem.IsWindows() ? "winget install Gyan.FFmpeg" : OperatingSystem.IsMacOS() ? "brew install ffmpeg" : "sudo apt install ffmpeg";

    public static string Missing(string name) =>
        $"Limelight cannot start {name}. Install ffmpeg with \"{Install}\" and make sure that it is on PATH, or put the {name} program in {AppContext.BaseDirectory}.";

    /// <summary>Runs ffmpeg to make a file, and waits for it. An ffmpeg failure becomes an error with the ffmpeg text.</summary>
    public static void RunFfmpeg(params string[] arguments)
    {
        var start = new ProcessStartInfo(Ffmpeg);
        foreach (var argument in (string[])["-v", "error", "-nostdin", "-y", .. arguments]) start.ArgumentList.Add(argument);
        try
        {
            var (exit, _, errors) = Run(start);
            if (exit != 0) throw new ScriptException($"ffmpeg failed to prepare an asset:\n{errors.Trim()}");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException(Missing("ffmpeg"), e);
        }
    }

    /// <summary>
    /// Runs a program to its end, and returns its exit code, its output and its error text. It closes each pipe
    /// to the program before it returns. A process object closes its pipes only when the memory manager
    /// collects it, and a talk with hundreds of sentences then has thousands of open pipes.
    /// </summary>
    /// <param name="input">The text for the standard input of the program, or null for none.</param>
    public static (int Exit, byte[] Output, string Errors) Run(ProcessStartInfo start, string? input = null)
    {
        start.RedirectStandardOutput = start.RedirectStandardError = true;
        start.RedirectStandardInput = input is not null;
        start.UseShellExecute = false;
        using var process = Process.Start(start)!;
        try
        {
            var errors = process.StandardError.ReadToEndAsync();
            if (input is not null)
            {
                try
                {
                    process.StandardInput.Write(input);
                    process.StandardInput.Close();
                }
                catch (IOException)
                {
                    // The program does not read its standard input, or it stopped. Its exit code gives the result.
                }
            }
            using var output = new MemoryStream();
            process.StandardOutput.BaseStream.CopyTo(output);
            process.WaitForExit();
            return (process.ExitCode, output.ToArray(), errors.GetAwaiter().GetResult());
        }
        finally
        {
            process.StandardOutput.Dispose();
            process.StandardError.Dispose();
            if (input is not null)
            {
                try
                {
                    process.StandardInput.Dispose();
                }
                catch (IOException)
                {
                    // The program stopped before it read all of its input, and the pipe has text that cannot go out.
                }
            }
        }
    }

    /// <summary>The path of an ffmpeg program, or its name if only PATH can have it.</summary>
    /// <param name="name">ffmpeg or ffprobe.</param>
    /// <param name="provider">The function of the host program, or null.</param>
    public static string Resolve(string name, Func<string, string?>? provider)
    {
        var beside = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? name + ".exe" : name);
        return File.Exists(beside) ? beside : provider?.Invoke(name) ?? name;
    }
}
