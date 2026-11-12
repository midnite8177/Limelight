using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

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
    double FadeOut);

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

        foreach (var voice in _voices)
        {
            var clip = voice.Clip;
            var length = voice.Samples.Length / AudioMix.Channels;
            if (length == 0) continue;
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

                for (var channel = 0; channel < AudioMix.Channels; channel++)
                {
                    var index = i * AudioMix.Channels + channel;
                    var sum = output[index] + voice.Samples[source * AudioMix.Channels + channel] * gain;
                    output[index] = (short)Math.Clamp(Math.Round(sum), short.MinValue, short.MaxValue);
                }
            }
        }
    }

    private static short[] Decode(AudioClip clip)
    {
        if (clip.SourceStart == 0 && ReadWave(clip.Source) is { } wave)
            return wave.AsSpan(0, Math.Min(wave.Length, (int)Math.Round(clip.SourceEnd * AudioMix.SampleRate) * AudioMix.Channels)).ToArray();

        var start = new ProcessStartInfo("ffmpeg") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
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
            throw new ScriptException("Limelight cannot start ffmpeg. Install ffmpeg and make sure that it is on PATH.", e);
        }
    }

    /// <summary>
    /// Reads a WAV file that is in the format of the mixer: PCM, 16 bits, stereo, at the sample rate of the mixer.
    /// Returns null for all other files. A bundle holds its audio in this format, thus the player needs no ffmpeg
    /// for audio.
    /// </summary>
    private static short[]? ReadWave(string path)
    {
        if (!path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) return null;
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 12 || !bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !bytes.AsSpan(8, 4).SequenceEqual("WAVE"u8)) return null;

        var formatFound = false;
        for (var offset = 12; offset + 8 <= bytes.Length;)
        {
            var id = bytes.AsSpan(offset, 4);
            var size = (int)Math.Min(BitConverter.ToUInt32(bytes, offset + 4), (uint)(bytes.Length - offset - 8));
            var body = bytes.AsSpan(offset + 8, size);
            if (id.SequenceEqual("fmt "u8))
            {
                formatFound = size >= 16
                    && BitConverter.ToUInt16(body) == 1
                    && BitConverter.ToUInt16(body[2..]) == AudioMix.Channels
                    && BitConverter.ToUInt32(body[4..]) == AudioMix.SampleRate
                    && BitConverter.ToUInt16(body[14..]) == 16;
                if (!formatFound) return null;
            }
            else if (id.SequenceEqual("data"u8))
            {
                return formatFound ? MemoryMarshal.Cast<byte, short>(body[..(size / 4 * 4)]).ToArray() : null;
            }
            offset += 8 + size + (size & 1);
        }
        return null;
    }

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
