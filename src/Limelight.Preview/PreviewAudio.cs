using Limelight.Core;
using SDL;
using static SDL.SDL3;

namespace Limelight.Preview;

/// <summary>
/// Plays the audio clips of a timeline while the preview presents. It mixes a small quantity ahead of the elapsed
/// clock of the session and sends it to the audio device. The audio thus continues while the playback waits at a mark.
/// </summary>
internal sealed unsafe class PreviewAudio : IDisposable
{
    private const double Ahead = 0.15, MaxError = 0.2;

    private readonly PreviewSession _session;
    private readonly SDL_AudioStream* _stream;
    private AudioMixer? _mixer;
    private short[] _buffer = [];
    private double _start;
    private long _sent;
    private bool _active;

    public PreviewAudio(PreviewSession session)
    {
        _session = session;
        var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_S16LE, channels = AudioMix.Channels, freq = AudioMix.SampleRate };
        _stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, 0);
        if (_stream != null) SDL_ResumeAudioStreamDevice(_stream);

        session.Jumped += () =>
        {
            _mixer?.Seek(_session.Drift);
            Silence();
        };
        session.Wrapped += loopStart => _mixer?.Wrap(loopStart, _session.Drift);
        session.Moved += (from, to) => _mixer?.Jump(from, to, _session.Drift);
    }

    /// <summary>False if the computer has no audio device that the preview can open.</summary>
    public bool Available => _stream != null;

    /// <summary>Reads the audio clips of the timeline. Returns an error message if that fails.</summary>
    public string? Load(Timeline timeline)
    {
        Silence();
        _mixer = null;
        if (!Available || timeline.Audio.Count == 0) return null;
        try
        {
            _mixer = new AudioMixer(timeline);
            _mixer.Seek(_session.Drift);
            return null;
        }
        catch (ScriptException e)
        {
            return e.Message;
        }
    }

    /// <summary>Keeps the audio device supplied while the preview presents, and makes it silent if not.</summary>
    public void Update()
    {
        if (_mixer is null) return;
        if (!_session.Presenting)
        {
            Silence();
            return;
        }

        _mixer.Track(_session.Time, _session.Drift);
        var elapsed = _session.Time + _session.Drift;
        var queued = (double)SDL_GetAudioStreamQueued(_stream) / (AudioMix.Channels * 2) / AudioMix.SampleRate;
        var sent = _start + (double)_sent / AudioMix.SampleRate;
        if (!_active || Math.Abs(sent - queued - elapsed) > MaxError)
        {
            SDL_ClearAudioStream(_stream);
            _start = sent = elapsed;
            _sent = 0;
            queued = 0;
            _active = true;
        }

        var frames = (int)((Ahead - queued) * AudioMix.SampleRate);
        if (frames <= 0) return;
        if (_buffer.Length < frames * AudioMix.Channels) _buffer = new short[frames * AudioMix.Channels];
        var samples = _buffer.AsSpan(0, frames * AudioMix.Channels);
        _mixer.Mix(sent, _session.Drift, samples);
        fixed (short* data = samples)
            SDL_PutAudioStreamData(_stream, (nint)data, samples.Length * 2);
        _sent += frames;
    }

    /// <summary>
    /// Makes the audio device silent until the next update. The window calls this in place of an update while the
    /// clocks of the session do not move. An update with clocks that do not move sends the same short sound again and again.
    /// </summary>
    public void Pause() => Silence();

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
