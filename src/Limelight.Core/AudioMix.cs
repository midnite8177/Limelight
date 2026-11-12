using System.Diagnostics;
using System.Globalization;

namespace Limelight.Core;

/// <summary>
/// One sound on the timeline. The source part is the part of the file, in seconds of the file, that the clip plays.
/// The duration is the time that the clip sounds in the timeline. A clip with a loop starts its source part again
/// until the duration ends.
/// </summary>
public sealed record AudioClip(
    string Source,
    double Time,
    double SourceStart,
    double SourceEnd,
    double Duration,
    bool Loop,
    double Volume,
    double FadeIn,
    double FadeOut);

/// <summary>Makes the ffmpeg inputs and the ffmpeg filter graph that mix the audio clips of a timeline.</summary>
public static class AudioMix
{
    public const int SampleRate = 48000;
    public const int Channels = 2;

    /// <summary>The name of the output of the filter graph.</summary>
    public const string Output = "[mix]";

    /// <summary>The ffmpeg arguments that open one input for each clip.</summary>
    public static IEnumerable<string> Inputs(Timeline timeline) =>
        timeline.Audio.SelectMany(clip => (string[])["-i", clip.Source]);

    /// <summary>
    /// The filter graph that puts each clip at its time and mixes the clips into one stereo stream with the duration
    /// of the timeline.
    /// </summary>
    /// <param name="firstInput">The index of the ffmpeg input of the first clip.</param>
    public static string Filter(Timeline timeline, int firstInput)
    {
        var parts = new List<string>();
        var names = "";
        for (var i = 0; i < timeline.Audio.Count; i++)
        {
            var clip = timeline.Audio[i];
            var chain = new List<string>
            {
                $"aresample={SampleRate}",
                "aformat=sample_fmts=fltp:channel_layouts=stereo",
                $"atrim=start={N(clip.SourceStart)}:end={N(clip.SourceEnd)}",
                "asetpts=PTS-STARTPTS",
            };
            if (clip.Loop)
                chain.Add($"aloop=loop=-1:size={(long)Math.Round((clip.SourceEnd - clip.SourceStart) * SampleRate)}");
            chain.Add($"atrim=duration={N(clip.Duration)}");
            if (clip.FadeIn > 0) chain.Add($"afade=t=in:st=0:d={N(clip.FadeIn)}");
            if (clip.FadeOut > 0) chain.Add($"afade=t=out:st={N(Math.Max(0, clip.Duration - clip.FadeOut))}:d={N(clip.FadeOut)}");
            chain.Add($"volume={N(clip.Volume)}");
            chain.Add($"adelay={(long)Math.Round(clip.Time * 1000)}:all=1");
            parts.Add($"[{firstInput + i}:a]{string.Join(",", chain)}[a{i}]");
            names += $"[a{i}]";
        }

        var mix = timeline.Audio.Count > 1 ? $"amix=inputs={timeline.Audio.Count}:normalize=0:dropout_transition=0," : "";
        parts.Add($"{names}{mix}apad=whole_dur={N(timeline.Duration)},atrim=duration={N(timeline.Duration)}{Output}");
        return string.Join(";", parts);
    }

    /// <summary>
    /// Mixes the clips and returns the samples: signed 16 bits, little endian, stereo, at <see cref="SampleRate"/>.
    /// A timeline with no clips gives no samples.
    /// </summary>
    public static byte[] Pcm(Timeline timeline)
    {
        if (timeline.Audio.Count == 0 || timeline.Duration <= 0) return [];

        var start = new ProcessStartInfo("ffmpeg") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        string[] arguments =
        [
            "-v", "error", "-nostdin", .. Inputs(timeline),
            "-filter_complex", Filter(timeline, 0), "-map", Output,
            "-f", "s16le", "-ac", Channels.ToString(CultureInfo.InvariantCulture), "-ar", SampleRate.ToString(CultureInfo.InvariantCulture), "-",
        ];
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        try
        {
            using var process = Process.Start(start)!;
            var errors = process.StandardError.ReadToEndAsync();
            using var samples = new MemoryStream();
            process.StandardOutput.BaseStream.CopyTo(samples);
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new ScriptException($"ffmpeg failed to mix the audio:\n{errors.Result.Trim()}");
            return samples.ToArray();
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException("Limelight cannot start ffmpeg. Install ffmpeg and make sure that it is on PATH.", e);
        }
    }

    private static string N(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
}
