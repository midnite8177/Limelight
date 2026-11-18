using System.Buffers.Binary;
using System.Diagnostics;
using Limelight.Core;

namespace Limelight.Tests;

public class SpeechFilesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-speechfiles").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>The bytes of a WAV file with 16-bit samples, with a chunk of an odd length before the data.</summary>
    private static byte[] WavBytes(short[] samples, int rate, int channels, uint? dataLength = null)
    {
        var bytes = new List<byte>();
        void Text(string text) => bytes.AddRange(System.Text.Encoding.ASCII.GetBytes(text));
        void U32(uint value) { var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, value); bytes.AddRange(b); }
        void U16(ushort value) { var b = new byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, value); bytes.AddRange(b); }
        Text("RIFF"); U32(0); Text("WAVE");
        Text("fmt "); U32(16); U16(1); U16((ushort)channels); U32((uint)rate); U32((uint)(rate * channels * 2)); U16((ushort)(channels * 2)); U16(16);
        Text("LIST"); U32(3); bytes.AddRange([1, 2, 3, 0]);
        Text("data"); U32(dataLength ?? (uint)(samples.Length * 2));
        foreach (var sample in samples) U16((ushort)sample);
        return [.. bytes];
    }

    [Fact]
    public void A_wav_file_gives_its_samples_its_rate_its_channels_and_its_duration()
    {
        var file = Path.Combine(_folder, "a.wav");
        short[] samples = [1, -2, 300, -400, 5000, -6000, 7, -8];
        File.WriteAllBytes(file, WavBytes(samples, 24000, 2));

        var sound = WavFile.Read(file)!;

        Assert.Equal(samples, sound.Samples);
        Assert.Equal((24000, 2), (sound.SampleRate, sound.Channels));
        Assert.Equal(4.0 / 24000, sound.Duration, 9);
    }

    [Fact]
    public void A_wav_file_from_a_pipe_has_its_data_to_the_end_of_the_file()
    {
        var file = Path.Combine(_folder, "pipe.wav");
        File.WriteAllBytes(file, WavBytes([10, 20, 30], 16000, 1, dataLength: uint.MaxValue));

        Assert.Equal([10, 20, 30], WavFile.Read(file)!.Samples);
    }

    [Fact]
    public void A_file_that_is_not_a_wav_file_with_16_bit_samples_gives_nothing()
    {
        var text = Path.Combine(_folder, "text.wav");
        File.WriteAllText(text, "This is not a sound.");
        var wide = Path.Combine(_folder, "wide.wav");
        var bytes = WavBytes([1, 2], 48000, 1);
        bytes[34] = 24;
        File.WriteAllBytes(wide, bytes);

        Assert.Null(WavFile.Read(text));
        Assert.Null(WavFile.Read(wide));
        Assert.Null(WavFile.Read(Path.Combine(_folder, "none.wav")));
    }

    [Fact]
    public void A_speech_file_from_a_wav_has_the_duration_that_ffprobe_gives()
    {
        var file = Path.Combine(_folder, "tone.wav");
        Tools.RunFfmpeg("-f", "lavfi", "-i", "sine=frequency=300:duration=0.75", file);

        Assert.Equal(MediaProbe.Audio(file), WavFile.Read(file)!.Duration, 3);
    }

    [Fact]
    public async Task Only_two_speech_programs_run_at_one_time_and_a_free_slot_goes_to_the_next()
    {
        var first = SpeechSlots.Take(_folder);
        var second = SpeechSlots.Take(_folder);
        var third = Task.Run(() => SpeechSlots.Take(_folder));

        Assert.NotSame(third, await Task.WhenAny(third, Task.Delay(400)));
        first.Dispose();
        (await third.WaitAsync(TimeSpan.FromSeconds(10))).Dispose();

        second.Dispose();
        Assert.Equal(2, SpeechSlots.Count);
    }

    [Fact]
    public void The_speech_of_a_sentence_is_in_the_cache_folder_and_its_work_file_is_gone()
    {
        var sentence = $"A sentence for the cache test {Guid.NewGuid():N}.";
        var engine = "ffmpeg -v error -y -f lavfi -i sine=frequency=300:duration=0.3 {out}";

        var file = Speech.Say(sentence, new SpeechSettings(engine, "", 0, ""))!;

        try
        {
            Assert.Equal(Speech.CacheFolder, Path.GetDirectoryName(file));
            Assert.NotEqual(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar), Path.GetDirectoryName(file));
            Assert.Equal(0.3, WavFile.Read(file)!.Duration, 2);
            var key = Path.GetFileNameWithoutExtension(file);
            Assert.Empty(Directory.GetFiles(Path.Combine(Path.GetTempPath(), "limelight", "speech"), key + ".*"));
            Assert.Equal(file, Speech.Say(sentence, new SpeechSettings(engine, "", 0, "")));
        }
        finally
        {
            File.Delete(file);
        }
    }
}

/// <summary>The tests that count the open files of the test process. They run with no other test at the same time.</summary>
[CollectionDefinition("Open files", DisableParallelization = true)]
public class OpenFilesCollection;

[Collection("Open files")]
public class OpenFilesTests
{
    [Fact]
    public void A_program_that_ran_leaves_no_open_pipe()
    {
        // The folder of the open files of this process is only on macOS and Linux.
        if (!Directory.Exists("/dev/fd")) return;
        static int Open() => Directory.GetFileSystemEntries("/dev/fd").Length;
        (int Exit, byte[] Output, string Errors) Version()
        {
            var start = new ProcessStartInfo(Tools.Ffmpeg);
            start.ArgumentList.Add("-version");
            return Tools.Run(start);
        }
        var result = Version();
        var before = Open();

        for (var i = 0; i < 30; i++) Version();

        Assert.Equal(0, result.Exit);
        Assert.Contains("ffmpeg version", System.Text.Encoding.UTF8.GetString(result.Output));
        // Thirty programs with pipes that stay open are 60 files or more.
        Assert.True(Open() - before < 10, $"{Open() - before} more open files");
    }
}
