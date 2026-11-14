using Limelight.Core;
using Limelight.Preview;

return Player.Run(args);

/// <summary>
/// The program in a package. It shows the bundle file that is in its folder as a full-screen presentation. The
/// argument --presenter opens the presenter view also, and the P key opens or closes it.
/// </summary>
public static class Player
{
    public static int Run(string[] args)
    {
        try
        {
            var bundle = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) ?? FindBundle(AppContext.BaseDirectory, Environment.ProcessPath);
            if (bundle is null)
                throw new ScriptException($"The player found no presentation. Put one {Bundle.Extension} file in {AppContext.BaseDirectory}.");

            var session = new PreviewSession(() => Bundle.Read(bundle));
            if (session.Error is not null) throw new ScriptException(session.Error);
            PreviewWindow.Run(session, bundle, TextWriter.Null, present: true, presenter: args.Contains("--presenter"), remote: args.Contains("--remote"),
                record: args.Contains("--record") ? Path.ChangeExtension(bundle, ".talk.json") : null, microphone: !args.Contains("--no-microphone"), thumbnail: !args.Contains("--no-thumbnail"));
            return 0;
        }
        catch (Exception e) when (e is ScriptException or InvalidOperationException or IOException)
        {
            // A terminal shows the error output, and the dialog is for a start with a double click.
            Console.Error.WriteLine(e.Message);
            PreviewWindow.ShowError("Limelight", e.Message);
            return 1;
        }
    }

    /// <summary>
    /// Finds the bundle file of a player. The file with the name of the program comes first. If there is none, the
    /// folder must hold exactly one bundle file.
    /// </summary>
    public static string? FindBundle(string folder, string? programPath)
    {
        if (programPath is not null)
        {
            var named = Path.Combine(folder, Path.GetFileNameWithoutExtension(programPath) + Bundle.Extension);
            if (File.Exists(named)) return named;
        }
        var files = Directory.GetFiles(folder, "*" + Bundle.Extension);
        return files.Length == 1 ? files[0] : null;
    }
}
