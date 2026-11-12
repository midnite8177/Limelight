using Limelight.Core;
using SDL;
using static SDL.SDL3;

namespace Limelight.Preview;

/// <summary>
/// Plays the audio mix of a timeline at the time position of the preview. It holds the full mix in memory and sends
/// a small quantity ahead of the time position to the audio device.
/// </summary>
internal sealed unsafe class PreviewAudio : IDisposable
{
    private const int BytesPerFrame = AudioMix.Channels * 2;
    private const int BytesPerSecond = AudioMix.SampleRate * BytesPerFrame;
    private const int Ahead = BytesPerSecond * 15 / 100;
    private const int Drift = BytesPerSecond / 5;

    private readonly SDL_AudioStream* _stream;
    private byte[] _pcm = [];
    private long _sent;
    private bool _active;

    public PreviewAudio()
    {
        var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_S16LE, channels = AudioMix.Channels, freq = AudioMix.SampleRate };
        _stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, 0);
        if (_stream != null) SDL_ResumeAudioStreamDevice(_stream);
    }

    /// <summary>False if the computer has no audio device that the preview can open.</summary>
    public bool Available => _stream != null;

    /// <summary>Mixes the audio of the timeline. Returns an error message if the mix fails.</summary>
    public string? Load(Timeline timeline)
    {
        Silence();
        try
        {
            _pcm = Available ? AudioMix.Pcm(timeline) : [];
            return null;
        }
        catch (ScriptException e)
        {
            _pcm = [];
            return e.Message;
        }
    }

    /// <summary>Keeps the audio device supplied while the playback is on, and makes it silent while the playback is off.</summary>
    public void Update(bool playing, double time)
    {
        if (!Available) return;
        if (!playing || _pcm.Length == 0)
        {
            Silence();
            return;
        }

        var wanted = (long)(time * AudioMix.SampleRate) * BytesPerFrame;
        var queued = SDL_GetAudioStreamQueued(_stream);
        if (!_active || Math.Abs(_sent - queued - wanted) > Drift)
        {
            SDL_ClearAudioStream(_stream);
            _sent = wanted;
            queued = 0;
            _active = true;
        }

        var count = (int)Math.Min(Ahead - queued, _pcm.Length - _sent);
        if (count <= 0) return;
        fixed (byte* samples = &_pcm[_sent])
            SDL_PutAudioStreamData(_stream, (nint)samples, count);
        _sent += count;
    }

    private void Silence()
    {
        if (!_active) return;
        SDL_ClearAudioStream(_stream);
        _active = false;
    }

    public void Dispose()
    {
        if (_stream != null) SDL_DestroyAudioStream(_stream);
    }
}
