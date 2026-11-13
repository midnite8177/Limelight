using SDL;
using static SDL.SDL3;

namespace Limelight.Preview;

/// <summary>
/// Records the default microphone into a WAV file: one channel, 16 bits, 48000 samples for each second. The window
/// calls <see cref="Update"/> in each frame, which moves the new samples into the file.
/// </summary>
internal sealed unsafe class MicrophoneRecorder : IDisposable
{
    private const int SampleRate = 48000;

    private readonly SDL_AudioStream* _stream;
    private readonly FileStream _file;
    private readonly byte[] _buffer = new byte[SampleRate];
    private long _bytes;

    private MicrophoneRecorder(SDL_AudioStream* stream, string path)
    {
        _stream = stream;
        _file = File.Create(path);
        // The header gets the true length when the record stops.
        WriteHeader();
    }

    /// <summary>Starts a record, or returns null if the computer has no microphone that Limelight can open.</summary>
    public static MicrophoneRecorder? Start(string path)
    {
        var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_S16LE, channels = 1, freq = SampleRate };
        var stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_RECORDING, &spec, null, 0);
        if (stream == null) return null;
        SDL_ResumeAudioStreamDevice(stream);
        return new MicrophoneRecorder(stream, path);
    }

    public void Update()
    {
        fixed (byte* buffer = _buffer)
        {
            // One call of this function reads no more than some seconds of sound, thus it always ends.
            for (var round = 0; round < 8; round++)
            {
                var read = SDL_GetAudioStreamData(_stream, (nint)buffer, _buffer.Length);
                if (read <= 0) break;
                _file.Write(_buffer, 0, read);
                _bytes += read;
                if (read < _buffer.Length) break;
            }
        }
    }

    private void WriteHeader()
    {
        using var writer = new BinaryWriter(_file, System.Text.Encoding.ASCII, leaveOpen: true);
        _file.Position = 0;
        writer.Write("RIFF"u8);
        writer.Write((uint)(36 + _bytes));
        writer.Write("WAVEfmt "u8);
        writer.Write(16u);
        writer.Write((ushort)1);
        writer.Write((ushort)1);
        writer.Write((uint)SampleRate);
        writer.Write((uint)SampleRate * 2);
        writer.Write((ushort)2);
        writer.Write((ushort)16);
        writer.Write("data"u8);
        writer.Write((uint)_bytes);
    }

    public void Dispose()
    {
        Update();
        SDL_DestroyAudioStream(_stream);
        WriteHeader();
        _file.Dispose();
    }
}
