using System.Globalization;
using Limelight.Core;
using Limelight.Preview;

return Cli.Run(args, Console.Out, Console.Error);

public static class Cli
{
    private const string Usage = """
        Usage:
          limelight render <script.js> [-o <output.mp4>]     Render the presentation to an MP4 file.
          limelight frame <script.js> --at <seconds> [-o <output.png>]
                                                             Write one frame to a PNG file.
          limelight inspect <script.js>                      Print the manifest of the presentation.
          limelight preview <script.js>                      Open a window that shows the presentation and
                                                             runs the script again when the file changes.
        """;

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        try
        {
            if (args.Length < 2)
            {
                error.WriteLine(Usage);
                return 2;
            }

            var scriptPath = args[1];
            if (!File.Exists(scriptPath)) throw new ScriptException($"The script \"{scriptPath}\" does not exist.");
            if (args[0] == "preview")
            {
                output.WriteLine(PreviewWindow.Keys);
                PreviewWindow.Run(scriptPath, output);
                return 0;
            }

            var timeline = ScriptHost.Record(File.ReadAllText(scriptPath));

            switch (args[0])
            {
                case "render":
                    var video = Option(args, "-o") ?? Path.ChangeExtension(scriptPath, ".mp4");
                    VideoEncoder.Encode(timeline, video);
                    output.WriteLine($"Wrote {video}: {timeline.FrameCount} frames, {timeline.Duration:0.##} seconds, {timeline.Marks.Count} marks.");
                    return 0;
                case "frame":
                    var at = Option(args, "--at") ?? throw new ScriptException("The frame command needs --at <seconds>.");
                    if (!double.TryParse(at, NumberStyles.Float, CultureInfo.InvariantCulture, out var time))
                        throw new ScriptException($"\"{at}\" is not a time in seconds.");
                    var image = Option(args, "-o") ?? Path.ChangeExtension(scriptPath, ".png");
                    using (var renderer = new FrameRenderer(timeline)) renderer.WritePng(time, image);
                    output.WriteLine($"Wrote {image}: the frame at {time:0.###} seconds.");
                    return 0;
                case "inspect":
                    output.WriteLine(Manifest.ToJson(timeline));
                    return 0;
                default:
                    error.WriteLine($"The command \"{args[0]}\" does not exist.");
                    error.WriteLine(Usage);
                    return 2;
            }
        }
        catch (Exception e) when (e is ScriptException or InvalidOperationException)
        {
            error.WriteLine(e.Message);
            return 1;
        }
    }

    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
