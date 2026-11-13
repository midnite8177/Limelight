using System.Diagnostics;
using System.Globalization;

namespace Limelight.Core;

/// <summary>Renders all the frames of a timeline and sends them to the ffmpeg program, which writes the MP4.</summary>
public static class VideoEncoder
{
    /// <param name="timeline">The timeline to render.</param>
    /// <param name="outputPath">The path of the MP4 file.</param>
    /// <param name="burnCaptions">
    /// True to draw the captions into the frames. If false, the MP4 holds the captions as a subtitle stream, which a
    /// video player can show or hide.
    /// </param>
    public static void Encode(Timeline timeline, string outputPath, bool burnCaptions = false)
    {
        if (timeline.FrameCount == 0)
            throw new ScriptException("The presentation has no frames. Add a scene that has a duration.");

        var start = new ProcessStartInfo(Tools.Ffmpeg)
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        // ffmpeg reads the frames from its standard input, thus the audio mix goes through a file.
        var pcm = AudioMix.Pcm(timeline);
        var audioPath = pcm.Length > 0 ? Path.Combine(Path.GetTempPath(), $"limelight-{Guid.NewGuid():N}.pcm") : null;
        if (audioPath is not null) File.WriteAllBytes(audioPath, pcm);
        var captionPath = timeline.Captions.Count > 0 && !burnCaptions ? Path.Combine(Path.GetTempPath(), $"limelight-{Guid.NewGuid():N}.srt") : null;
        if (captionPath is not null) File.WriteAllText(captionPath, Captions.ToSrt(timeline));
        // A video player shows the chapters as a list, and each chapter is one scene.
        var chapterPath = timeline.Scenes.Count > 1 ? Path.Combine(Path.GetTempPath(), $"limelight-{Guid.NewGuid():N}.txt") : null;
        if (chapterPath is not null) File.WriteAllText(chapterPath, Chapters.ToFfmetadata(timeline));
        try
        {
            Run(start, timeline, outputPath, audioPath, captionPath, chapterPath, burnCaptions);
        }
        finally
        {
            if (audioPath is not null) File.Delete(audioPath);
            if (captionPath is not null) File.Delete(captionPath);
            if (chapterPath is not null) File.Delete(chapterPath);
        }
    }

    private static void Run(ProcessStartInfo start, Timeline timeline, string outputPath, string? audioPath, string? captionPath, string? chapterPath, bool burnCaptions)
    {
        foreach (var argument in Arguments(timeline, outputPath, audioPath, captionPath, chapterPath)) start.ArgumentList.Add(argument);

        Process process;
        try
        {
            process = Process.Start(start)!;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException(Tools.Missing("ffmpeg"), e);
        }

        using (process)
        {
            var errors = process.StandardError.ReadToEndAsync();
            try
            {
                using var renderer = new FrameRenderer(timeline) { ShowCaptions = burnCaptions };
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

    private static IEnumerable<string> Arguments(Timeline timeline, string outputPath, string? audioPath, string? captionPath, string? chapterPath)
    {
        // The frames are input 0. The audio mix, the captions and the chapters follow, if the timeline has them.
        var captionInput = audioPath is null ? 1 : 2;
        var chapterInput = captionInput + (captionPath is null ? 0 : 1);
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
                ]
                : [],
            .. captionPath is not null ? (string[])["-i", captionPath] : [],
            .. chapterPath is not null ? (string[])["-f", "ffmetadata", "-i", chapterPath, "-map_chapters", chapterInput.ToString(CultureInfo.InvariantCulture)] : [],
            "-map", "0:v",
            .. audioPath is not null ? (string[])["-map", "1:a", "-c:a", "aac", "-b:a", "192k"] : [],
            .. captionPath is not null
                ? (string[])["-map", $"{captionInput}:s", "-c:s", "mov_text", "-metadata:s:s:0", "language=eng"]
                : [],
            .. Encoders.ForMp4(timeline.Width, timeline.Height, timeline.Fps),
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
