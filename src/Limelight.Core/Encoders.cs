using System.Diagnostics;
using System.Globalization;

namespace Limelight.Core;

/// <summary>
/// Selects the ffmpeg encoders that Limelight uses. An ffmpeg build with a GPL license has libx264. A build with
/// an LGPL license does not, thus Limelight then uses a different H.264 encoder of that build.
/// </summary>
public static class Encoders
{
    /// <summary>The H.264 encoders that Limelight can use, from the best to the last choice.</summary>
    private static readonly string[] H264Names = ["libx264", "libopenh264", "h264_videotoolbox", "h264_mf"];

    /// <summary>The encoder for the MP4 when the ffmpeg has no H.264 encoder.</summary>
    public const string Mpeg4 = "mpeg4";

    private static readonly Lazy<HashSet<string>> Available = new(() => Parse(List()));

    /// <summary>The names of the encoders in the output of "ffmpeg -encoders".</summary>
    public static HashSet<string> Parse(string encodersOutput) =>
    [
        .. encodersOutput.Split('\n')
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            // A line of an encoder starts with six flag characters, for example "V....D", then the name.
            // The legend at the top has the same form, with "=" in the place of the name.
            .Where(words => words.Length >= 2 && words[0].Length == 6 && words[0][0] is 'V' or 'A' or 'S' && words[1] != "=")
            .Select(words => words[1]),
    ];

    /// <summary>The best H.264 encoder from a set of encoder names, or null if the set has none.</summary>
    public static string? SelectH264(IReadOnlySet<string> available) => H264Names.FirstOrDefault(available.Contains);

    /// <summary>The H.264 encoders of the ffmpeg on this computer that Limelight can use.</summary>
    public static IReadOnlyList<string> H264 => [.. H264Names.Where(Available.Value.Contains)];

    /// <summary>
    /// The H.264 encoders for a video part of a bundle. The encoder of Windows is not one of them: it cannot make
    /// the baseline profile that the decoder of the live player reads.
    /// </summary>
    private static readonly string[] BundleNames = [.. H264Names.Where(name => name != "h264_mf")];

    /// <summary>The best encoder for a bundle from a set of encoder names, or null if the set has none.</summary>
    public static string? SelectForBundle(IReadOnlySet<string> available) => BundleNames.FirstOrDefault(available.Contains);

    /// <summary>The encoders of the ffmpeg on this computer that Limelight can use for a bundle.</summary>
    public static IReadOnlyList<string> Bundle => [.. BundleNames.Where(Available.Value.Contains)];

    /// <summary>
    /// The ffmpeg arguments that encode the video of the linear MP4. If the ffmpeg has no H.264 encoder, the MP4
    /// gets MPEG-4 video, which all ffmpeg builds have and most video players read.
    /// </summary>
    public static string[] ForMp4(int width, int height, int fps, string? encoder = null)
    {
        encoder ??= SelectH264(Available.Value) ?? Mpeg4;
        return encoder switch
        {
            "libx264" => ["-c:v", "libx264", "-pix_fmt", "yuv420p"],
            Mpeg4 => ["-c:v", Mpeg4, "-q:v", "3", "-pix_fmt", "yuv420p"],
            _ => ["-c:v", encoder, "-b:v", Bitrate(width, height, fps), "-pix_fmt", "yuv420p"],
        };
    }

    /// <summary>
    /// The ffmpeg arguments that encode a video part of a bundle: the baseline profile, no B-frames, a keyframe at
    /// each half second, and an access unit delimiter before each frame.
    /// </summary>
    public static string[] ForBundle(int width, int height, int fps, string? encoder = null)
    {
        encoder ??= SelectForBundle(Available.Value)
            ?? throw new ScriptException("The ffmpeg on this computer has no H.264 encoder that Limelight can use for a bundle. Use an ffmpeg that has libx264, libopenh264 or h264_videotoolbox. The ffmpeg that Limelight downloads has libx264.");
        var keyframes = Math.Max(1, fps / 2).ToString(CultureInfo.InvariantCulture);
        return encoder switch
        {
            "libx264" =>
            [
                "-c:v", "libx264", "-profile:v", "baseline", "-crf", "18", "-pix_fmt", "yuv420p",
                "-g", keyframes, "-x264-params", "aud=1:scenecut=0",
            ],
            _ =>
            [
                "-c:v", encoder, "-profile:v", encoder == "libopenh264" ? "constrained_baseline" : "baseline",
                "-bf", "0", "-b:v", Bitrate(width, height, fps, quality: 2), "-pix_fmt", "yuv420p",
                "-g", keyframes, "-bsf:v", "h264_metadata=aud=insert",
            ],
        };
    }

    /// <summary>The ffmpeg arguments that encode Opus audio. The libopus encoder is the first choice.</summary>
    public static string[] ForOpus() => Available.Value.Contains("libopus")
        ? ["-c:a", "libopus", "-b:a", "128k"]
        : ["-c:a", "opus", "-strict", "-2", "-b:a", "128k"];

    /// <summary>A bit rate for an encoder that has no quality setting: 0.1 bits for each pixel of each frame, times the quality.</summary>
    private static string Bitrate(int width, int height, int fps, double quality = 1) =>
        ((long)Math.Max(300_000, width * (double)height * fps * 0.1 * quality)).ToString(CultureInfo.InvariantCulture);

    private static string List()
    {
        var start = new ProcessStartInfo(Tools.Ffmpeg) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add("-hide_banner");
        start.ArgumentList.Add("-encoders");
        try
        {
            using var process = Process.Start(start)!;
            var errors = process.StandardError.ReadToEndAsync();
            var text = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return text;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException(Tools.Missing("ffmpeg"), e);
        }
    }
}
