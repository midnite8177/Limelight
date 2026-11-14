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
        // The audio, the captions, the chapters and the manifest have the times of the MP4, which are later than
        // the times of the timeline if the MP4 starts with the thumbnail.
        var video = timeline.ForVideo();
        // ffmpeg reads the frames from its standard input, thus the audio mix goes through a file.
        var pcm = AudioMix.Pcm(video);
        var audioPath = pcm.Length > 0 ? Path.Combine(Path.GetTempPath(), $"limelight-{Guid.NewGuid():N}.pcm") : null;
        if (audioPath is not null) File.WriteAllBytes(audioPath, pcm);
        var captionPath = timeline.Captions.Count > 0 && !burnCaptions ? Path.Combine(Path.GetTempPath(), $"limelight-{Guid.NewGuid():N}.srt") : null;
        if (captionPath is not null) File.WriteAllText(captionPath, Captions.ToSrt(video));
        // A video player shows the chapters as a list, and each chapter is one scene.
        var chapterPath = timeline.Scenes.Count > 1 ? Path.Combine(Path.GetTempPath(), $"limelight-{Guid.NewGuid():N}.txt") : null;
        if (chapterPath is not null) File.WriteAllText(chapterPath, Chapters.ToFfmetadata(video));
        try
        {
            Run(start, timeline, outputPath, audioPath, captionPath, chapterPath, burnCaptions, video: video);
            if (Thumbnails.Png(timeline) is { } cover) AddCover(video, outputPath, cover);
        }
        finally
        {
            if (audioPath is not null) File.Delete(audioPath);
            if (captionPath is not null) File.Delete(captionPath);
            if (chapterPath is not null) File.Delete(chapterPath);
        }
    }

    /// <summary>
    /// Puts a picture into an MP4 as its cover, which a file manager and a media program show for the file. The
    /// streams of the MP4 do not change. An MP4 holds a cover only with the usual tags, and those tags have no
    /// place for a tag with the name of Limelight. Thus the manifest of an MP4 with a cover is in its comment tag.
    /// </summary>
    private static void AddCover(Timeline timeline, string videoPath, byte[] cover)
    {
        var coverPath = Path.Combine(Path.GetTempPath(), $"limelight-{Guid.NewGuid():N}.png");
        var partial = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(videoPath))!, $".{Guid.NewGuid():N}.mp4");
        File.WriteAllBytes(coverPath, cover);
        try
        {
            Tools.RunFfmpeg(
            [
                "-i", videoPath, "-i", coverPath,
                "-map", "0:v", "-map", "0:a?", "-map", "0:s?", "-map", "1:v",
                "-c", "copy", "-c:v:1", "png", "-disposition:v:1", "attached_pic",
                "-map_metadata", "0", "-map_chapters", "0",
                "-metadata", $"comment={Manifest.ToJson(timeline)}",
                "-movflags", "+faststart", partial,
            ]);
            File.Move(partial, videoPath, overwrite: true);
        }
        finally
        {
            File.Delete(coverPath);
            if (File.Exists(partial)) File.Delete(partial);
        }
    }

    /// <summary>
    /// Renders the record of a talk to an MP4: the frames that the audience saw, the audio of the presentation, and
    /// the voice of the presenter. The frames come from the timeline and the actions of the presenter, thus they have
    /// the full quality.
    /// </summary>
    /// <param name="microphonePath">The audio file with the voice of the presenter, or null.</param>
    public static void EncodeTalk(Timeline timeline, TalkRecording recording, string outputPath, string? microphonePath)
    {
        var frames = Talk.Frames(timeline, recording);
        if (frames.Count == 0) throw new ScriptException("The record of the talk has no duration.");
        var start = new ProcessStartInfo(Tools.Ffmpeg) { RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false };
        var pcm = Talk.Audio(timeline, recording);
        var audioPath = pcm.Length > 0 ? Path.Combine(Path.GetTempPath(), $"limelight-{Guid.NewGuid():N}.pcm") : null;
        if (audioPath is not null) File.WriteAllBytes(audioPath, pcm);
        try
        {
            Run(start, timeline, outputPath, audioPath, null, null, false, frames, microphonePath, Talk.States(timeline, recording), Talk.Posters(timeline, recording), waits: Talk.Waits(timeline, recording));
        }
        finally
        {
            if (audioPath is not null) File.Delete(audioPath);
        }
    }

    /// <param name="frames">The time and the drift of each frame for the record of a talk, or null for the frames of the timeline.</param>
    /// <param name="posters">For the record of a talk, true for each frame that shows the thumbnail.</param>
    /// <param name="waits">For the record of a talk, the wait of each frame, from which a character moves while the playback waits.</param>
    /// <param name="video">The timeline with the times of the MP4, or null if they are the times of the timeline.</param>
    private static void Run(ProcessStartInfo start, Timeline timeline, string outputPath, string? audioPath, string? captionPath, string? chapterPath, bool burnCaptions,
        IReadOnlyList<(double Time, double Drift)>? frames = null, string? microphonePath = null, IReadOnlyList<IReadOnlyDictionary<string, double>>? states = null,
        IReadOnlyList<bool>? posters = null, Timeline? video = null, IReadOnlyList<(double Mark, double Held)?>? waits = null)
    {
        foreach (var argument in Arguments(video ?? timeline, outputPath, audioPath, captionPath, chapterPath, microphonePath, talkSeconds: (frames?.Count ?? 0) / (double)timeline.Fps)) start.ArgumentList.Add(argument);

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
                // The record of a talk shows what the audience of the live presentation saw.
                var live = frames is not null;
                if (frames is null)
                {
                    // The MP4 of a timeline can start with frames that show the thumbnail.
                    var lead = timeline.LeadFrames;
                    frames = [.. Enumerable.Range(-lead, lead + timeline.FrameCount + TailFrames(timeline)).Select(frame => ((double)Math.Clamp(frame, 0, timeline.FrameCount - 1) / timeline.Fps, 0.0))];
                    if (lead > 0) posters = [.. frames.Select((_, index) => index < lead)];
                }
                using var input = process.StandardInput.BaseStream;
                ParallelFrames.Draw(timeline, frames, burnCaptions, live, pixels => input.Write(pixels), states: states, posters: posters, waits: waits);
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

    /// <summary>The time at the end of an MP4 that shows only the background, after a last scene that fades out, in seconds.</summary>
    public const double Tail = 0.25;

    /// <summary>
    /// The number of frames after the last frame of a timeline whose last scene fades out. They are copies of the
    /// last frame, which shows only the background. A video player can stop on a frame before the last frame of a
    /// file, and that frame must not show the content of the scene.
    /// </summary>
    public static int TailFrames(Timeline timeline) =>
        timeline.Scenes.Count > 0 && timeline.Scenes[^1].FadeOut > 0 ? (int)Math.Ceiling(Tail * timeline.Fps) : 0;

    /// <summary>The code of three letters that an MP4 needs for the language of its subtitle stream.</summary>
    private static string SubtitleLanguage(string language) => language.Split('-', '_')[0].ToLowerInvariant() switch
    {
        "" or "en" => "eng",
        "de" => "deu", "fr" => "fra", "es" => "spa", "it" => "ita", "pt" => "por", "nl" => "nld", "sv" => "swe", "da" => "dan",
        "no" or "nb" => "nor", "fi" => "fin", "pl" => "pol", "cs" => "ces", "ru" => "rus", "uk" => "ukr", "tr" => "tur",
        "ja" => "jpn", "ko" => "kor", "zh" => "zho", "ar" => "ara", "hi" => "hin", "he" => "heb", "el" => "ell",
        var other when other.Length == 3 => other,
        _ => "und",
    };

    private static IEnumerable<string> Arguments(Timeline timeline, string outputPath, string? audioPath, string? captionPath, string? chapterPath, string? microphonePath = null, double talkSeconds = 0)
    {
        var talk = talkSeconds > 0;
        // The frames are input 0. The audio mix, the captions and the chapters follow, if the timeline has them.
        var captionInput = audioPath is null ? 1 : 2;
        var chapterInput = captionInput + (captionPath is null ? 0 : 1);
        // The loudness filter gives the full audio one loudness level.
        string[] loud = timeline.Loudness < 0 ? ["-af", string.Create(CultureInfo.InvariantCulture, $"loudnorm=I={timeline.Loudness:0.#}:TP=-1.5:LRA=11"), "-ar", "48000"] : [];
        string mixFilter = "[1:a][2:a]amix=inputs=2:duration=longest:normalize=0" + (timeline.Loudness < 0 ? string.Create(CultureInfo.InvariantCulture, $",loudnorm=I={timeline.Loudness:0.#}:TP=-1.5:LRA=11") : "") + "[mix]";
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
            .. microphonePath is not null ? (string[])["-i", microphonePath] : [],
            "-map", "0:v",
            // The voice of the presenter is the last input. With the audio of the presentation, the two become one stream.
            .. (audioPath, microphonePath) switch
            {
                (not null, not null) => (string[])["-filter_complex", mixFilter, "-map", "[mix]", "-c:a", "aac", "-b:a", "192k", "-ar", "48000"],
                (not null, null) => ["-map", "1:a", "-c:a", "aac", "-b:a", "192k", .. loud],
                (null, not null) => ["-map", "1:a", "-c:a", "aac", "-b:a", "192k", .. loud],
                _ => [],
            },
            .. captionPath is not null
                ? (string[])["-map", $"{captionInput}:s", "-c:s", "mov_text", "-metadata:s:s:0", $"language={SubtitleLanguage(timeline.Language)}"]
                : [],
            .. Encoders.ForMp4(timeline.Width, timeline.Height, timeline.Fps),
            "-movflags", "+use_metadata_tags+faststart",
            // The manifest tells a player how to control the MP4 of a timeline. The record of a talk is not such an MP4.
            .. talk ? (string[])[] : ["-metadata", $"{Manifest.TagName}={Manifest.ToJson(timeline)}"],
        ];
        foreach (var argument in arguments) yield return argument;

        // A keyframe at each mark lets the player seek to the mark with no decode of earlier frames.
        var times = timeline.Marks.SelectMany(m => (double[])[m.Time, m.LoopStart ?? m.Time]).Concat(timeline.Scenes.Select(s => s.Start))
            .Where(t => t > 0).Distinct().Order()
            .Select(t => t.ToString("0.######", CultureInfo.InvariantCulture)).ToArray();
        if (times.Length > 0 && !talk)
        {
            yield return "-force_key_frames";
            yield return string.Join(",", times);
        }
        if (talk)
        {
            // The voice file can be longer than the frames, because it stops a moment later.
            yield return "-t";
            yield return talkSeconds.ToString("0.######", CultureInfo.InvariantCulture);
        }
        yield return outputPath;
    }
}
