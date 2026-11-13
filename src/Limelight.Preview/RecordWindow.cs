using System.Diagnostics;
using System.Runtime.InteropServices;
using Limelight.Core;
using SDL;
using static SDL.SDL3;

namespace Limelight.Preview;

/// <summary>
/// The window of the record command. It shows one sentence at a time, records the voice of the author with the
/// microphone, and writes one file for each sentence.
/// </summary>
public static unsafe class RecordWindow
{
    public const string Keys = """
        Space        Start the record of the sentence, and stop it.
        P            Play the recording of the sentence.
        Enter        Go to the next sentence.
        Backspace    Go to the earlier sentence.
        Escape       End.
        """;

    /// <summary>Records the sentences into a folder, and returns the number of sentences that got a recording.</summary>
    public static int Run(IReadOnlyList<string> sentences, string folder, TextWriter log)
    {
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO | SDL_InitFlags.SDL_INIT_AUDIO)) throw new InvalidOperationException($"The record command cannot start SDL: {SDL_GetError()}");
        var window = SDL_CreateWindow("Limelight record", RecordView.Width, RecordView.Height, SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY);
        var renderer = SDL_CreateRenderer(window, (byte*)null);
        if (window == null || renderer == null) throw new InvalidOperationException($"The record command cannot open its window: {SDL_GetError()}");
        SDL_SetRenderVSync(renderer, 1);
        SDL_SetRenderLogicalPresentation(renderer, RecordView.Width, RecordView.Height, SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_LETTERBOX);
        var texture = SDL_CreateTexture(renderer, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888, SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, RecordView.Width, RecordView.Height);
        SDL_RaiseWindow(window);

        var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_S16LE, channels = 1, freq = VoiceRecordings.SampleRate };
        var microphone = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_RECORDING, &spec, null, 0);
        var speaker = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, 0);
        if (microphone == null)
        {
            SDL_Quit();
            throw new ScriptException("The record command cannot open a microphone.");
        }
        SDL_ResumeAudioStreamDevice(microphone);
        if (speaker != null) SDL_ResumeAudioStreamDevice(speaker);

        using var view = new RecordView();
        var done = new HashSet<int>();
        var samples = new List<short>();
        var buffer = new short[VoiceRecordings.SampleRate / 5];
        var clock = new Stopwatch();
        var (index, phase, seconds, level) = (0, RecordPhase.Ready, 0.0, 0.0);
        var stop = false;
        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, context => { context.Cancel = true; stop = true; });
        using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context => { context.Cancel = true; stop = true; });

        void Show(int next)
        {
            index = Math.Clamp(next, 0, sentences.Count - 1);
            var file = VoiceRecordings.File(folder, sentences[index]);
            (phase, seconds) = File.Exists(file) ? (RecordPhase.Recorded, (double)Wav.Read(file).Length / VoiceRecordings.SampleRate) : (RecordPhase.Ready, 0.0);
        }

        Show(0);
        try
        {
            for (var open = true; open && !stop;)
            {
                SDL_Event e;
                while (SDL_PollEvent(&e))
                {
                    if (e.type is (uint)SDL_EventType.SDL_EVENT_QUIT or (uint)SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED) open = false;
                    if (e.type != (uint)SDL_EventType.SDL_EVENT_KEY_DOWN || e.key.repeat) continue;
                    switch (e.key.scancode)
                    {
                        case SDL_Scancode.SDL_SCANCODE_ESCAPE:
                            open = false;
                            break;
                        case SDL_Scancode.SDL_SCANCODE_SPACE when phase != RecordPhase.Recording:
                            samples.Clear();
                            clock.Restart();
                            if (speaker != null) SDL_ClearAudioStream(speaker);
                            phase = RecordPhase.Recording;
                            break;
                        case SDL_Scancode.SDL_SCANCODE_SPACE:
                            seconds = VoiceRecordings.Save(folder, sentences[index], CollectionsMarshal.AsSpan(samples));
                            phase = seconds > 0 ? RecordPhase.Recorded : RecordPhase.NoVoice;
                            if (seconds > 0) done.Add(index);
                            break;
                        case SDL_Scancode.SDL_SCANCODE_P when phase == RecordPhase.Recorded && speaker != null:
                            var voice = Wav.Read(VoiceRecordings.File(folder, sentences[index]));
                            SDL_ClearAudioStream(speaker);
                            fixed (short* data = voice) SDL_PutAudioStreamData(speaker, (nint)data, voice.Length * 2);
                            break;
                        case SDL_Scancode.SDL_SCANCODE_RETURN or SDL_Scancode.SDL_SCANCODE_RIGHT when phase != RecordPhase.Recording:
                            // After the last sentence, the work is complete.
                            if (index == sentences.Count - 1) open = false;
                            else Show(index + 1);
                            break;
                        case SDL_Scancode.SDL_SCANCODE_BACKSPACE or SDL_Scancode.SDL_SCANCODE_LEFT when phase != RecordPhase.Recording:
                            Show(index - 1);
                            break;
                    }
                }

                // The microphone gives its samples in each frame. They go into the recording only while the record runs.
                level = 0;
                fixed (short* data = buffer)
                {
                    for (var round = 0; round < 8; round++)
                    {
                        var read = SDL_GetAudioStreamData(microphone, (nint)data, buffer.Length * 2) / 2;
                        if (read <= 0) break;
                        level = Math.Max(level, VoiceRecordings.Level(buffer.AsSpan(0, read)));
                        if (phase == RecordPhase.Recording) samples.AddRange(buffer.AsSpan(0, read));
                        if (read < buffer.Length) break;
                    }
                }
                if (phase == RecordPhase.Recording) seconds = clock.Elapsed.TotalSeconds;

                fixed (byte* pixels = view.Draw(new RecordState(index, sentences.Count, sentences[index], phase, seconds, phase == RecordPhase.Recording ? level : 0)))
                    SDL_UpdateTexture(texture, null, (nint)pixels, RecordView.Width * 4);
                SDL_SetRenderDrawColor(renderer, 0, 0, 0, 255);
                SDL_RenderClear(renderer);
                SDL_RenderTexture(renderer, texture, null, null);
                SDL_RenderPresent(renderer);
            }
        }
        finally
        {
            SDL_DestroyAudioStream(microphone);
            if (speaker != null) SDL_DestroyAudioStream(speaker);
            SDL_DestroyTexture(texture);
            SDL_DestroyRenderer(renderer);
            SDL_DestroyWindow(window);
            SDL_Quit();
        }
        return done.Count;
    }
}
