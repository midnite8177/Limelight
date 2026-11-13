using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Limelight.Core;

/// <summary>
/// The recordings of the voice of the author: one WAV file for each sentence of the say calls of a script, in one
/// folder. The name of a file comes from its sentence, thus a sentence that did not change keeps its recording
/// when the script changes.
/// </summary>
public static class VoiceRecordings
{
    /// <summary>The name of the speech engine that uses the recordings.</summary>
    public const string Engine = "recorded";

    /// <summary>The samples of a recording for each second, with one channel of 16 bits.</summary>
    public const int SampleRate = 48000;

    /// <summary>The loudness, as a part of the largest loudness, below which the sound is silence.</summary>
    private const double SilenceLevel = 0.04;

    /// <summary>The silence that stays before and after the voice, in seconds.</summary>
    private const double Margin = 0.12;

    private const string IndexFile = "sentences.json";

    /// <summary>The path of the recording of a sentence in a folder. The file is there only after the author recorded the sentence.</summary>
    public static string File(string folder, string sentence)
    {
        // The spaces and the letter case of a sentence do not change its recording.
        var plain = string.Join(' ', sentence.Split((char[])[' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        return Path.Combine(folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(plain)))[..16] + ".wav");
    }

    /// <summary>The sentences of a list that have no recording in a folder, each one time.</summary>
    public static IReadOnlyList<string> Missing(string folder, IEnumerable<string> sentences) =>
        [.. sentences.Distinct().Where(sentence => !System.IO.File.Exists(File(folder, sentence)))];

    /// <summary>
    /// Writes the recording of a sentence: the samples with no silence before and after the voice. Returns the
    /// duration in seconds, or zero if the samples have only silence, and then it writes no file.
    /// </summary>
    public static double Save(string folder, string sentence, ReadOnlySpan<short> samples)
    {
        var voice = Loud(Trim(samples));
        if (voice.Length == 0) return 0;
        Directory.CreateDirectory(folder);
        var path = File(folder, sentence);
        var partial = $"{path}.{Environment.ProcessId}";
        Wav.Write(partial, voice, SampleRate);
        System.IO.File.Move(partial, path, overwrite: true);

        // A list of the sentences tells a person which file has which sentence.
        var index = Path.Combine(folder, IndexFile);
        var known = System.IO.File.Exists(index)
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(System.IO.File.ReadAllText(index)) ?? []
            : [];
        known[Path.GetFileName(path)] = sentence;
        System.IO.File.WriteAllText(index, JsonSerializer.Serialize(known.OrderBy(k => k.Value).ToDictionary(k => k.Key, k => k.Value), new JsonSerializerOptions { WriteIndented = true }));
        return (double)voice.Length / SampleRate;
    }

    /// <summary>The part of a recording from the start of the voice to its end, with a short silence around it.</summary>
    public static ReadOnlySpan<short> Trim(ReadOnlySpan<short> samples)
    {
        var size = SampleRate / 100;
        var count = samples.Length / size;
        var loud = new double[count];
        for (var i = 0; i < count; i++)
        {
            double sum = 0;
            foreach (var sample in samples.Slice(i * size, size)) sum += (double)sample * sample;
            loud[i] = Math.Sqrt(sum / size);
        }
        // A recording with no voice has only the noise of the room, which is not loud.
        var most = loud.DefaultIfEmpty(0).Max();
        if (most < 300) return [];
        int first = Array.FindIndex(loud, l => l > most * SilenceLevel), last = Array.FindLastIndex(loud, l => l > most * SilenceLevel);
        var margin = (int)(Margin * SampleRate);
        int start = Math.Max(0, first * size - margin), end = Math.Min(samples.Length, (last + 1) * size + margin);
        return samples[start..end];
    }

    /// <summary>
    /// Makes a recording as loud as a recording that uses most of the range of its samples. A voice far from the
    /// microphone is thus not quiet in the mix. The gain has a limit, because a large gain makes the noise loud.
    /// </summary>
    public static short[] Loud(ReadOnlySpan<short> samples)
    {
        var peak = 1;
        foreach (var sample in samples) peak = Math.Max(peak, Math.Abs((int)sample));
        var gain = Math.Min(8, 0.7 * short.MaxValue / peak);
        var result = new short[samples.Length];
        for (var i = 0; i < samples.Length; i++) result[i] = (short)Math.Clamp(samples[i] * gain, short.MinValue, short.MaxValue);
        return result;
    }

    /// <summary>The loudness of samples from 0 to 1, for a level meter.</summary>
    public static double Level(ReadOnlySpan<short> samples)
    {
        if (samples.Length == 0) return 0;
        double sum = 0;
        foreach (var sample in samples) sum += (double)sample * sample;
        return Math.Clamp(Math.Sqrt(sum / samples.Length) / 8000, 0, 1);
    }
}

/// <summary>Reads and writes a WAV file with one channel of 16 bits.</summary>
public static class Wav
{
    public static void Write(string path, ReadOnlySpan<short> samples, int sampleRate)
    {
        using var file = System.IO.File.Create(path);
        using var writer = new BinaryWriter(file);
        writer.Write("RIFF"u8);
        writer.Write((uint)(36 + samples.Length * 2));
        writer.Write("WAVEfmt "u8);
        writer.Write(16u);
        writer.Write((ushort)1);
        writer.Write((ushort)1);
        writer.Write((uint)sampleRate);
        writer.Write((uint)sampleRate * 2);
        writer.Write((ushort)2);
        writer.Write((ushort)16);
        writer.Write("data"u8);
        writer.Write((uint)(samples.Length * 2));
        writer.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples));
    }

    /// <summary>Reads the samples of a file that <see cref="Write"/> made.</summary>
    public static short[] Read(string path)
    {
        var bytes = System.IO.File.ReadAllBytes(path);
        if (bytes.Length < 44 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF")
            throw new ScriptException($"\"{path}\" is not a WAV file.");
        return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(bytes.AsSpan(44, (bytes.Length - 44) / 2 * 2)).ToArray();
    }
}
