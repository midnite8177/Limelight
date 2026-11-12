using System.Diagnostics;
using System.Globalization;

namespace Limelight.Core;

/// <summary>Renders all the frames of a timeline and sends them to the ffmpeg program, which writes the MP4.</summary>
public static class VideoEncoder
{
    public static void Encode(Timeline timeline, string outputPath)
    {
        if (timeline.FrameCount == 0)
            throw new ScriptException("The presentation has no frames. Add a scene that has a duration.");

        var start = new ProcessStartInfo("ffmpeg")
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        // ffmpeg reads the frames from its standard input, thus the audio mix goes through a file.
        var pcm = AudioMix.Pcm(timeline);
        var audioPath = pcm.Length > 0 ? Path.Combine(Path.GetTempPath(), $"limelight-{Guid.NewGuid():N}.pcm") : null;
        if (audioPath is not null) File.WriteAllBytes(audioPath, pcm);
        try
        {
            Run(start, timeline, outputPath, audioPath);
        }
        finally
        {
            if (audioPath is not null) File.Delete(audioPath);
        }
    }

    private static void Run(ProcessStartInfo start, Timeline timeline, string outputPath, string? audioPath)
    {
        foreach (var argument in Arguments(timeline, outputPath, audioPath)) start.ArgumentList.Add(argument);

        Process process;
        try
        {
            process = Process.Start(start)!;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException("Limelight cannot start ffmpeg. Install ffmpeg and make sure that it is on PATH.", e);
        }

        using (process)
        {
            var errors = process.StandardError.ReadToEndAsync();
            try
            {
                using var renderer = new FrameRenderer(timeline);
                using var input = process.StandardInput.BaseStream;
                for (var frame = 0; frame < timeline.FrameCount; frame++)
                    input.Write(renderer.Render((double)frame / timeline.Fps));
            }
            catch (IOException)
            {
                // ffmpeg closed its input. Its exit code and its error text give the cause.
            }
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new ScriptException($"ffmpeg failed with exit code {process.ExitCode}:\n{errors.Result.Trim()}");
        }
    }

    private static IEnumerable<string> Arguments(Timeline timeline, string outputPath, string? audioPath)
    {
        string[] arguments =
        [
            "-v", "error", "-y",
            "-f", "rawvideo", "-pix_fmt", "rgba",
            "-s", $"{timeline.Width}x{timeline.Height}",
            "-r", timeline.Fps.ToString(CultureInfo.InvariantCulture),
            "-i", "-",
            .. audioPath is not null
                ? (string[])
                [
                    "-f", "s16le", "-ar", AudioMix.SampleRate.ToString(CultureInfo.InvariantCulture),
                    "-ac", AudioMix.Channels.ToString(CultureInfo.InvariantCulture), "-i", audioPath,
                    "-map", "0:v", "-map", "1:a", "-c:a", "aac", "-b:a", "192k",
                ]
                : [],
            "-c:v", "libx264", "-pix_fmt", "yuv420p",
            "-movflags", "+use_metadata_tags+faststart",
            "-metadata", $"{Manifest.TagName}={Manifest.ToJson(timeline)}",
        ];
        foreach (var argument in arguments) yield return argument;

        // A keyframe at each mark lets the player seek to the mark with no decode of earlier frames.
        var times = timeline.Marks.SelectMany(m => (double[])[m.Time, m.LoopStart ?? m.Time]).Concat(timeline.Scenes.Select(s => s.Start))
            .Where(t => t > 0).Distinct().Order()
            .Select(t => t.ToString("0.######", CultureInfo.InvariantCulture)).ToArray();
        if (times.Length > 0)
        {
            yield return "-force_key_frames";
            yield return string.Join(",", times);
        }
        yield return outputPath;
    }
}
