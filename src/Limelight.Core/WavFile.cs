using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Limelight.Core;

/// <summary>
/// Reads a WAV file with 16-bit samples, which is the format of each speech program. Limelight reads such a file
/// itself and starts no program for it, because a talk has hundreds of sentences.
/// </summary>
public static class WavFile
{
    /// <summary>The sound of a WAV file: the samples of all channels one after the other.</summary>
    public sealed record Sound(short[] Samples, int SampleRate, int Channels)
    {
        public double Duration => (double)Samples.Length / Channels / SampleRate;
    }

    /// <summary>The sound of a file, or null if the file is not a WAV file with 16-bit samples that are not compressed.</summary>
    public static Sound? Read(string path)
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (IOException)
        {
            return null;
        }
        if (bytes.Length < 12 || !bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !bytes.AsSpan(8, 4).SequenceEqual("WAVE"u8)) return null;

        int rate = 0, channels = 0;
        // The file is a sequence of chunks, each with a name of four letters and a length.
        for (var at = 12; at + 8 <= bytes.Length;)
        {
            var name = bytes.AsSpan(at, 4);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 4));
            var start = at + 8;
            if (name.SequenceEqual("fmt "u8) && start + 16 <= bytes.Length)
            {
                var format = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(start));
                // The extensible format has the true format in the first bytes of its extension.
                if (format == 0xfffe && length >= 26 && start + 26 <= bytes.Length) format = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(start + 24));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(start + 2));
                rate = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(start + 4));
                var bits = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(start + 14));
                if (format != 1 || bits != 16 || channels is < 1 or > 8 || rate <= 0) return null;
            }
            else if (name.SequenceEqual("data"u8))
            {
                if (channels == 0) return null;
                // A program that writes to a pipe does not know the length, thus the data go to the end of the file.
                var size = (int)Math.Min(length, (uint)(bytes.Length - start));
                if (length is 0 or uint.MaxValue) size = bytes.Length - start;
                size -= size % (2 * channels);
                return new Sound(MemoryMarshal.Cast<byte, short>(bytes.AsSpan(start, size)).ToArray(), rate, channels);
            }
            // A chunk with an odd length has one more byte after it.
            var next = (long)start + length + (length & 1);
            if (next > bytes.Length) return null;
            at = (int)next;
        }
        return null;
    }
}
