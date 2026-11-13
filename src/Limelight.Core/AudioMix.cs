using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Concentus;
using Concentus.Oggfile;

namespace Limelight.Core;

/// <summary>
/// One sound on the timeline. The source part is the part of the file, in seconds of the file, that the clip plays.
/// The duration is the time of the timeline that the clip can sound for. A clip with a loop starts its source part
/// again until the duration ends.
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
    double FadeOut,
    // True for the speech of a say call. While a speech clip sounds, the other clips become quieter.
    bool Speech = false,
    // The volume of the clip while a speech clip sounds, as a part of its volume. 1 is no change.
    double Duck = 1);

/// <summary>
/// Mixes the audio clips of a timeline. The render uses it for the full timeline. The preview uses it in small parts
/// while the playback runs.
///
/// The mixer works on the elapsed clock, which is the time of the timeline plus the drift. The drift is the time
/// that the playback spent at marks. A clip that sounds when the playback stops at a mark thus continues to sound.
/// </summary>
public sealed class AudioMixer
{
    private sealed class Voice(AudioClip clip, short[] samples)
    {
        public AudioClip Clip { get; } = clip;
        public short[] Samples { get; } = samples;

        /// <summary>The drift at the time when the clip started, or the current drift if the clip is in the future.</summary>
        public double StartDrift { get; set; }
    }

    /// <summary>The time in which a clip becomes quieter at the start of a sentence, and louder after its end, in seconds.</summary>
    private const double DuckDown = 0.25, DuckUp = 0.6;

    private readonly List<Voice> _voices = [];

    public AudioMixer(Timeline timeline)
    {
        var decoded = new Dictionary<(string, double, double), short[]>();
        foreach (var clip in timeline.Audio)
        {
            var key = (clip.Source, clip.SourceStart, clip.SourceEnd);
            if (!decoded.TryGetValue(key, out var samples)) decoded[key] = samples = Decode(clip);
            _voices.Add(new Voice(clip, samples));
        }
    }

    public bool Silent => _voices.Count == 0;

    /// <summary>Tells the mixer that the time position moved to a different place. Each clip then follows the timeline again.</summary>
    public void Seek(double drift)
    {
        foreach (var voice in _voices) voice.StartDrift = drift;
    }

    /// <summary>Tells the mixer that the playback went back to the start of a loop. The clips in the loop start again.</summary>
    public void Wrap(double loopStart, double drift)
    {
        foreach (var voice in _voices)
            if (voice.Clip.Time >= loopStart) voice.StartDrift = drift;
    }

    /// <summary>
    /// Tells the mixer that the playback went from one time to a different time, for a choice or a jump. A clip that
    /// sounds at the two times continues with no break. All other clips follow the timeline again.
    /// </summary>
    public void Jump(double from, double to, double drift)
    {
        foreach (var voice in _voices)
        {
            var clip = voice.Clip;
            bool Sounds(double time) => clip.Time <= time && time < clip.Time + clip.Duration;
            if (!(Sounds(from) && Sounds(to))) voice.StartDrift = drift;
        }
    }

    /// <summary>Keeps the clips that are in the future on the timeline, thus they do not start while the playback stops at a mark.</summary>
    public void Track(double time, double drift)
    {
        foreach (var voice in _voices)
            if (voice.Clip.Time > time) voice.StartDrift = drift;
    }

    /// <summary>Writes stereo samples that start at a time of the elapsed clock.</summary>
    public void Mix(double elapsed, double drift, Span<short> output)
    {
        output.Clear();
        var frames = output.Length / AudioMix.Channels;
        var first = (long)Math.Round(elapsed * AudioMix.SampleRate);

        // The parts of the elapsed clock where a sentence sounds, for the clips that become quieter then.
        long down = (long)(DuckDown * AudioMix.SampleRate), up = (long)(DuckUp * AudioMix.SampleRate);
        var sentences = _voices.Where(v => v.Clip.Speech)
            .Select(v => (Start: (long)Math.Round((v.Clip.Time + v.StartDrift) * AudioMix.SampleRate), End: (long)Math.Round((v.Clip.Time + v.StartDrift + v.Clip.Duration) * AudioMix.SampleRate)))
            .Where(s => s.Start < first + frames && s.End + up > first).ToArray();

        foreach (var voice in _voices)
        {
            var clip = voice.Clip;
            var length = voice.Samples.Length / AudioMix.Channels;
            if (length == 0) continue;
            var ducks = !clip.Speech && clip.Duck < 1 && sentences.Length > 0;
            var start = (long)Math.Round((clip.Time + voice.StartDrift) * AudioMix.SampleRate);
            var held = drift - voice.StartDrift;

            for (var i = (int)Math.Max(0, start - first); i < frames; i++)
            {
                var position = first + i - start;
                var onTimeline = (double)position / AudioMix.SampleRate - held;
                if (onTimeline >= clip.Duration) break;
                var source = clip.Loop ? position % length : position;
                if (source >= length) break;

                var gain = clip.Volume;
                if (clip.FadeIn > 0) gain *= Math.Min(1, (double)position / AudioMix.SampleRate / clip.FadeIn);
                if (clip.FadeOut > 0) gain *= Math.Clamp((clip.Duration - onTimeline) / clip.FadeOut, 0, 1);
                if (ducks)
                {
                    // The clip goes down at the start of a sentence and comes up after its end.
                    double quiet = 0;
                    var at = first + i;
                    foreach (var (from, to) in sentences)
                    {
                        if (at < from || at >= to + up) continue;
                        quiet = Math.Max(quiet, at < to ? Math.Min(1, (double)(at - from) / down) : 1 - (double)(at - to) / up);
                    }
                    gain *= 1 - (1 - clip.Duck) * quiet;
                }

                for (var channel = 0; channel < AudioMix.Channels; channel++)
                {
                    var index = i * AudioMix.Channels + channel;
                    var sum = output[index] + voice.Samples[source * AudioMix.Channels + channel] * gain;
                    output[index] = (short)Math.Clamp(Math.Round(sum), short.MinValue, short.MaxValue);
                }
            }
        }
    }

    internal static short[] Decode(AudioClip clip)
    {
        if (clip.SourceStart == 0 && ReadOpus(clip.Source) is { } opus)
            return opus.AsSpan(0, Math.Min(opus.Length, (int)Math.Round(clip.SourceEnd * AudioMix.SampleRate) * AudioMix.Channels)).ToArray();

        var start = new ProcessStartInfo(Tools.Ffmpeg) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        string[] arguments =
        [
            "-v", "error", "-nostdin",
            "-ss", N(clip.SourceStart), "-i", clip.Source, "-t", N(clip.SourceEnd - clip.SourceStart), "-vn",
            "-f", "s16le", "-ac", N(AudioMix.Channels), "-ar", N(AudioMix.SampleRate), "-",
        ];
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        try
        {
            using var process = Process.Start(start)!;
            var errors = process.StandardError.ReadToEndAsync();
            using var bytes = new MemoryStream();
            process.StandardOutput.BaseStream.CopyTo(bytes);
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new ScriptException($"ffmpeg failed to read the audio of \"{clip.Source}\":\n{errors.Result.Trim()}");
            return MemoryMarshal.Cast<byte, short>(bytes.GetBuffer().AsSpan(0, (int)bytes.Length / 4 * 4)).ToArray();
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException(Tools.Missing("ffmpeg"), e);
        }
    }

    /// <summary>
    /// Reads an Opus file from a bundle with a decoder in C#, thus the live player needs no ffmpeg for audio. Returns
    /// null for all other files.
    /// </summary>
    private static short[]? ReadOpus(string path)
    {
        if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) return null;
        using var file = File.OpenRead(path);
        var decoder = OpusCodecFactory.CreateDecoder(AudioMix.SampleRate, AudioMix.Channels);
        var reader = new OpusOggReadStream(decoder, file);
        var samples = new List<short>();
        while (reader.HasNextPacket)
        {
            if (reader.DecodeNextPacket() is { } packet) samples.AddRange(packet);
            else if (reader.LastError is { } error) throw new ScriptException($"Limelight cannot read the audio file \"{path}\": {error}");
        }
        // An Opus stream starts with samples that a player must discard. The header gives their count.
        return [.. samples.Skip(PreSkip(path) * AudioMix.Channels)];
    }

    private static int PreSkip(string path)
    {
        var head = new byte[256];
        using var file = File.OpenRead(path);
        var length = file.Read(head);
        var magic = head.AsSpan(0, length).IndexOf("OpusHead"u8);
        return magic >= 0 && magic + 12 <= length ? BitConverter.ToUInt16(head, magic + 10) : 0;
    }

    /// <summary>The extension of an audio file in a bundle.</summary>
    public const string Extension = ".opus";

    private static string N(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
}

public static class AudioMix
{
    public const int SampleRate = 48000;
    public const int Channels = 2;

    /// <summary>
    /// Mixes the clips of the full timeline and returns the samples: signed 16 bits, little endian, stereo, at
    /// <see cref="SampleRate"/>. A timeline with no clips gives no samples.
    /// </summary>
    public static byte[] Pcm(Timeline timeline)
    {
        if (timeline.Audio.Count == 0 || timeline.Duration <= 0) return [];
        var samples = new short[(int)Math.Round(timeline.Duration * SampleRate) * Channels];
        new AudioMixer(timeline).Mix(0, 0, samples);
        return MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
    }
}
