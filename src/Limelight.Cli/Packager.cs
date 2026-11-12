using System.Diagnostics;
using Limelight.Core;

/// <summary>Writes a package: a folder with a player program for one platform and the presentation as a bundle file.</summary>
public static class Packager
{
    private const string PlayerProject = "src/Limelight.Player/Limelight.Player.csproj";
    private const string PlayerName = "LimelightPlayer";

    public static void Write(Timeline timeline, string title, string target, string folder, TextWriter output)
    {
        var extension = target.StartsWith("win", StringComparison.OrdinalIgnoreCase) ? ".exe" : "";
        var decoder = H264Library.Find(target);
        var player = Path.Combine(Publish(target, output), PlayerName + extension);

        Directory.CreateDirectory(folder);
        File.Copy(player, Path.Combine(folder, title + extension), overwrite: true);
        Bundle.WriteFile(timeline, Path.Combine(folder, title + Bundle.Extension));
        // The player loads the video decoder from its own folder, thus the audience computer needs no download.
        if (timeline.Scenes.SelectMany(s => s.Nodes).Any(n => n.Kind == NodeKind.Video))
            File.Copy(decoder, Path.Combine(folder, H264Library.FileName(target)), overwrite: true);

        output.WriteLine($"Wrote {folder} for {target}:");
        foreach (var file in Directory.GetFiles(folder).Order())
            output.WriteLine($"  {new FileInfo(file).Length / 1024.0 / 1024.0,7:0.0} MB  {Path.GetFileName(file)}");
    }

    /// <summary>Builds the player for the target as one file that includes the .NET runtime, and returns the folder of the result.</summary>
    private static string Publish(string target, TextWriter output)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, PlayerProject))) root = root.Parent;
        if (root is null)
            throw new ScriptException("The package command needs the Limelight source, because it builds the player. Run Limelight from its repository.");

        var result = Path.Combine(root.FullName, "artifacts", "players", target);
        output.WriteLine($"Building the player for {target}...");
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        string[] arguments =
        [
            "publish", Path.Combine(root.FullName, PlayerProject), "-c", "Release", "-r", target, "--self-contained", "-o", result,
            // The single file has no compression. With EnableCompressionInSingleFile, a program on osx-arm64 with
            // .NET 10 fails with an access violation in about 30 of 100 starts when it uses Parallel.For.
            "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
            // The trim removes the parts of .NET that the player does not use. It keeps the Limelight assemblies
            // complete, and the bundle reader needs reflection for JSON.
            "-p:PublishTrimmed=true", "-p:TrimMode=partial", "-p:JsonSerializerIsReflectionEnabledByDefault=true",
            "-p:SuppressTrimAnalysisWarnings=true",
            "-p:DebugType=none", "-nologo", "-v", "quiet",
        ];
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new ScriptException($"The build of the player for {target} failed:\n{(text + errors.Result).Trim()}");
        return result;
    }
}
