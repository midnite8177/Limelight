using System.Diagnostics;
using Limelight.Core;
using SDL;
using static SDL.SDL3;

namespace Limelight.Preview;

/// <summary>
/// A window that draws the frames of a script from its timeline with no encode. It runs the script again when the
/// file changes.
/// </summary>
public static unsafe class PreviewWindow
{
    public const string PreviewKeys = """
        Space        Start or stop the playback. Continue from a hold mark or from a loop.
        Left, Right  Move one frame. Hold Shift to move one second.
        Up, Down     Move to the earlier scene or to the next scene.
        Home         Move to the start.
        R            Run the script again.
        C            Show or hide the captions.
        N            Show or hide the thumbnail.
        Click        Print the node at that place and the line of the script that made it.
        P            Open or close the presenter view, which shows the notes.
        Tab          Show all scenes. The arrow keys select a scene, and Enter or a click goes to it.
        Shift+Tab    Show all scenes only in the presenter view.
        T            Set the clock of the presenter view to zero.
        Letter or digit  Select a scene at a choice mark. Space continues with the scene that follows.
        Escape       Close the preview.
        """;

    public const string PresentKeys = """
        Space, Right, Enter, click   Continue from the thumbnail, from a hold mark or from a loop.
        Letter or digit              Select a scene at a choice mark.
        C                            Show or hide the captions.
        P                            Open or close the presenter view, which shows the notes.
        Tab                          Show all scenes. The arrow keys select a scene, and Enter or a click goes to it.
        Shift+Tab                    Show all scenes only in the presenter view. The audience sees the current frame.
        T                            Set the clock of the presenter view to zero.
        Q                            Show or hide the code for a phone, with the remote option.
        Left, Backspace              Go back to the earlier mark or scene start.
        Escape                       Close the presentation.
        """;

    /// <summary>Shows an error message in a dialog. A player has no terminal, thus this is its only way to report an error.</summary>
    public static void ShowError(string title, string message) =>
        SDL_ShowSimpleMessageBox(SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR, title, message, null);

    private static readonly TimeSpan WatchInterval = TimeSpan.FromMilliseconds(200);

    /// <param name="session">The session that holds the timeline.</param>
    /// <param name="sourcePath">The script file or the bundle folder that the session came from.</param>
    /// <param name="log">The place for messages about each load of the source.</param>
    /// <param name="present">
    /// True for a presentation to an audience: full screen, no progress bar, no reload, and the playback starts
    /// immediately. False for a preview.
    /// </param>
    /// <param name="captions">True to show the captions when the window opens. The C key changes this.</param>
    /// <param name="presenter">True to open the presenter view when the window opens. The P key changes this.</param>
    /// <param name="remote">True to start the web server that makes a phone the remote, and to show its code.</param>
    /// <param name="record">The file for the record of the talk, or null. The record has the actions of the presenter and, in a file beside it, the microphone.</param>
    /// <param name="microphone">False for a record with no microphone.</param>
    public static void Run(PreviewSession session, string sourcePath, TextWriter log, bool present, bool captions = false, bool presenter = false, bool remote = false,
        string? record = null, bool microphone = true, bool thumbnail = true)
    {
        // A presenter and an author do not wait for the time that a script gives a viewer of the MP4 to read.
        session.SkipStill = true;
        var scriptPath = sourcePath;
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(sourcePath));
        if (!present) Report(session, log);

        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO | SDL_InitFlags.SDL_INIT_AUDIO)) throw Failure("start SDL");

        var (windowWidth, windowHeight) = WindowSize(session.Timeline);
        // A presentation with no presenter view opens on the full display. A window that opens at its usual size
        // and then changes to the full display does not get the keyboard on macOS until a click.
        var window = SDL_CreateWindow(name, windowWidth, windowHeight,
            SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY
            | (present && !presenter ? SDL_WindowFlags.SDL_WINDOW_FULLSCREEN : 0));
        if (window == null) throw Failure("open the window");
        var renderer = SDL_CreateRenderer(window, (byte*)null);
        if (renderer == null) throw Failure("make the renderer");
        SDL_SetRenderVSync(renderer, 1);
        PresenterWindow? notes = presenter ? new PresenterWindow() : null;
        Arrange(window, notes, present);
        // The record of the talk. Its clock starts after the first frame, as the playback does.
        var recording = present && record is not null ? new TalkRecording() : null;
        var talkClock = new Stopwatch();
        MicrophoneRecorder? voice = null;
        if (recording is not null && microphone)
        {
            var voicePath = Path.ChangeExtension(record!, ".wav");
            voice = MicrophoneRecorder.Start(voicePath);
            if (voice is null) log.WriteLine("The record has no voice, because Limelight cannot open a microphone.");
            else recording.Microphone = Path.GetFileName(voicePath);
        }

        // An action of the presenter in a presentation. The record keeps each action that had an effect.
        bool Act(string action, string argument = "")
        {
            if (!Talk.Apply(session, action, argument)) return false;
            recording?.Events.Add(new TalkEvent(Math.Round(talkClock.Elapsed.TotalSeconds, 3), action, argument));
            return true;
        }

        if (present) Act("continue");
        // The thumbnail shows before the first scene, until the presenter continues.
        if (present && thumbnail) Act("thumbnail");
        byte[]? poster = null;
        Timeline? posterOf = null;
        // A stop signal, such as Control+C in the terminal, closes the window, thus the record goes to its file.
        var stop = false;
        using var interrupt = System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGINT, context => { context.Cancel = true; stop = true; });
        using var terminate = System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, context => { context.Cancel = true; stop = true; });

        // The remote: a web server for a phone, and a picture with the code of its address.
        var server = remote ? new RemoteServer() : null;
        SDL_Texture* codeTexture = null;
        float codeWidth = 0, codeHeight = 0;
        var showCode = server is not null;
        if (server is not null)
        {
            log.WriteLine($"The remote for a phone on the same network: {server.Url}");
            var (pixels, width, height) = server.Overlay();
            codeTexture = SDL_CreateTexture(renderer, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888, SDL_TextureAccess.SDL_TEXTUREACCESS_STATIC, width, height);
            fixed (byte* data = pixels) SDL_UpdateTexture(codeTexture, null, (nint)data, width * 4);
            (codeWidth, codeHeight) = (width, height);
        }

        var audio = new PreviewAudio(session);
        if (!audio.Available) log.WriteLine("The preview has no audio, because it cannot open an audio device.");
        FrameRenderer? frames = null;
        SDL_Texture* texture = null;
        Timeline? shown = null;
        // The time of the last change of the script or of a file that the script imports.
        DateTime Changed() => session.Imports.Append(scriptPath).Max(LastWrite);
        var written = Changed();
        var clock = Stopwatch.StartNew();
        var lastTick = clock.Elapsed;
        var lastWatch = clock.Elapsed;
        var title = "";
        var loaded = false;

        SceneOverview? overview = null;
        var selected = 0;
        var resume = false;
        // True if the overview shows only in the presenter view. The window of the presentation then keeps its frame.
        var forPresenter = false;
        // The time on the clock of the program where the clock of the presenter view is zero.
        var clockStart = TimeSpan.Zero;
        // The practice: the scene of the last frame, the time when the presenter came to it, and the time in each scene.
        var sceneNow = -1;
        var sceneEntered = TimeSpan.Zero;
        var used = new Dictionary<int, double>();

        int CurrentScene()
        {
            for (var i = 0; i < session.Timeline.Scenes.Count; i++)
                if (ReferenceEquals(session.Timeline.Scenes[i], session.Scene)) return i;
            return -1;
        }

        // The playback stops while the overview shows.
        void OpenOverview(bool onlyPresenter)
        {
            if (session.Timeline.Scenes.Count == 0) return;
            // With no presenter view, the overview has no other place than the window of the presentation.
            forPresenter = onlyPresenter && notes is not null;
            overview = new SceneOverview(session.Timeline);
            selected = Math.Max(0, CurrentScene());
            resume = session.Playing;
            if (present) Act("pause");
            else session.Seek(session.Time);
        }

        void CloseOverview(bool go)
        {
            overview?.Dispose();
            overview = null;
            if (go && present) Act("scene", selected.ToString(System.Globalization.CultureInfo.InvariantCulture));
            else if (go) session.GoToScene(selected, play: false);
            else if (resume && present) Act("continue");
            else if (resume) session.Continue();
        }

        void ClosePresenter()
        {
            if (overview is not null && forPresenter) CloseOverview(go: false);
            notes?.Dispose();
            notes = null;
            Arrange(window, null, present);
        }

        try
        {
            for (var open = true; open && !stop;)
            {
                var frameStart = clock.Elapsed;
                var firstFrame = false;
                SDL_Event e;
                while (SDL_PollEvent(&e))
                {
                    if (e.type == (uint)SDL_EventType.SDL_EVENT_QUIT) open = false;
                    // With two windows, the close button of a window does not stop the program.
                    if (e.type == (uint)SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED)
                    {
                        if (notes is not null && e.window.windowID == notes.Id) ClosePresenter();
                        else if (e.window.windowID == SDL_GetWindowID(window)) open = false;
                        continue;
                    }
                    // The P key closes the window that has the keyboard, and the operating system then gives the keyboard
                    // to the other window. A key that is still down then comes again as a new key. The release of the
                    // key thus does the work.
                    if (e.type == (uint)SDL_EventType.SDL_EVENT_KEY_UP && e.key.scancode == SDL_Scancode.SDL_SCANCODE_P)
                    {
                        if (notes is not null)
                        {
                            ClosePresenter();
                        }
                        else
                        {
                            notes = new PresenterWindow();
                            if (shown is not null) notes.Load(shown);
                            Arrange(window, notes, present);
                        }
                        continue;
                    }
                    if (e.type == (uint)SDL_EventType.SDL_EVENT_KEY_DOWN && !e.key.repeat && e.key.scancode == SDL_Scancode.SDL_SCANCODE_TAB)
                    {
                        if (overview is null) OpenOverview(onlyPresenter: (e.key.mod & SDL_Keymod.SDL_KMOD_SHIFT) != 0);
                        else CloseOverview(go: false);
                        continue;
                    }
                    if (overview is not null)
                    {
                        if (e.type == (uint)SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN)
                        {
                            // A click selects a scene in each window that shows the overview.
                            (float X, float Y)? point = null;
                            if (notes is not null && e.button.windowID == notes.Id)
                            {
                                point = notes.FramePoint(&e, forPresenter);
                            }
                            else if (!forPresenter && e.button.windowID == SDL_GetWindowID(window))
                            {
                                SDL_ConvertEventToRenderCoordinates(renderer, &e);
                                point = (e.button.x, e.button.y);
                            }
                            if (point is { } at && overview.SceneAt(at.X, at.Y) is { } hit)
                            {
                                selected = hit;
                                CloseOverview(go: true);
                            }
                        }
                        if (e.type != (uint)SDL_EventType.SDL_EVENT_KEY_DOWN) continue;
                        switch (e.key.scancode)
                        {
                            case SDL_Scancode.SDL_SCANCODE_LEFT: selected = overview.Move(selected, -1, 0); break;
                            case SDL_Scancode.SDL_SCANCODE_RIGHT: selected = overview.Move(selected, 1, 0); break;
                            case SDL_Scancode.SDL_SCANCODE_UP: selected = overview.Move(selected, 0, -1); break;
                            case SDL_Scancode.SDL_SCANCODE_DOWN: selected = overview.Move(selected, 0, 1); break;
                            case SDL_Scancode.SDL_SCANCODE_RETURN or SDL_Scancode.SDL_SCANCODE_SPACE when !e.key.repeat: CloseOverview(go: true); break;
                            case SDL_Scancode.SDL_SCANCODE_ESCAPE when !e.key.repeat: CloseOverview(go: false); break;
                        }
                        continue;
                    }
                    // At a choice mark, a letter key or a digit key selects a scene.
                    if (e.type == (uint)SDL_EventType.SDL_EVENT_KEY_DOWN && !e.key.repeat && (uint)e.key.key is var code
                        && (code is >= 'a' and <= 'z' || code is >= '0' and <= '9') && (present ? Act("choose", ((char)code).ToString()) : session.Choose(((char)code).ToString())))
                        continue;
                    if (server is not null && e.type == (uint)SDL_EventType.SDL_EVENT_KEY_DOWN && !e.key.repeat && e.key.scancode == SDL_Scancode.SDL_SCANCODE_Q)
                    {
                        showCode = !showCode;
                        continue;
                    }
                    if (e.type == (uint)SDL_EventType.SDL_EVENT_KEY_DOWN && !e.key.repeat && e.key.scancode == SDL_Scancode.SDL_SCANCODE_T)
                    {
                        clockStart = sceneEntered = clock.Elapsed;
                        used.Clear();
                        continue;
                    }
                    if (e.type == (uint)SDL_EventType.SDL_EVENT_KEY_DOWN && !e.key.repeat && e.key.scancode == SDL_Scancode.SDL_SCANCODE_C)
                    {
                        captions = !captions;
                        if (frames is not null) frames.ShowCaptions = captions;
                        continue;
                    }
                    if (present)
                    {
                        // A click in the presenter view only gives the keyboard to that window.
                        if (e.type == (uint)SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN && e.button.windowID == SDL_GetWindowID(window)) Act("continue");
                        if (e.type != (uint)SDL_EventType.SDL_EVENT_KEY_DOWN || e.key.repeat) continue;
                        switch (e.key.scancode)
                        {
                            case SDL_Scancode.SDL_SCANCODE_ESCAPE: open = false; break;
                            case SDL_Scancode.SDL_SCANCODE_SPACE or SDL_Scancode.SDL_SCANCODE_RIGHT or SDL_Scancode.SDL_SCANCODE_RETURN
                                or SDL_Scancode.SDL_SCANCODE_PAGEDOWN or SDL_Scancode.SDL_SCANCODE_DOWN:
                                Act("continue");
                                break;
                            case SDL_Scancode.SDL_SCANCODE_LEFT or SDL_Scancode.SDL_SCANCODE_BACKSPACE
                                or SDL_Scancode.SDL_SCANCODE_PAGEUP or SDL_Scancode.SDL_SCANCODE_UP:
                                Act("back");
                                break;
                        }
                        continue;
                    }
                    // A click on a node prints the line of the script that made the node.
                    if (e.type == (uint)SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN && e.button.windowID == SDL_GetWindowID(window))
                    {
                        SDL_ConvertEventToRenderCoordinates(renderer, &e);
                        log.WriteLine(NodePicker.Describe(session.Timeline, session.FrameTime, e.button.x, e.button.y));
                    }
                    if (e.type != (uint)SDL_EventType.SDL_EVENT_KEY_DOWN) continue;
                    var shift = (e.key.mod & SDL_Keymod.SDL_KMOD_SHIFT) != 0;
                    var frameStep = shift ? session.Timeline.Fps : 1;
                    switch (e.key.scancode)
                    {
                        // An Escape key that stays down after it closed the scene overview does not close the preview.
                        case SDL_Scancode.SDL_SCANCODE_ESCAPE when !e.key.repeat: open = false; break;
                        case SDL_Scancode.SDL_SCANCODE_SPACE when !e.key.repeat: session.TogglePlay(); break;
                        case SDL_Scancode.SDL_SCANCODE_LEFT: session.Step(-frameStep); break;
                        case SDL_Scancode.SDL_SCANCODE_RIGHT: session.Step(frameStep); break;
                        case SDL_Scancode.SDL_SCANCODE_UP: session.StepScene(-1); break;
                        case SDL_Scancode.SDL_SCANCODE_DOWN: session.StepScene(1); break;
                        case SDL_Scancode.SDL_SCANCODE_HOME: session.Seek(0); break;
                        case SDL_Scancode.SDL_SCANCODE_N when !e.key.repeat:
                            if (present) Act("thumbnail");
                            else session.ToggleThumbnail();
                            break;
                        case SDL_Scancode.SDL_SCANCODE_R when !e.key.repeat:
                            session.Reload();
                            Report(session, log);
                            break;
                    }
                }

                // The commands from the phone do the same as the keys of the presenter.
                while (server is not null && server.TryRead(out var command))
                {
                    showCode = false;
                    if (overview is not null) CloseOverview(go: false);
                    switch (command.Name)
                    {
                        case "next" when present: Act("continue"); break;
                        case "next": session.Continue(); break;
                        case "back" when present: Act("back"); break;
                        case "back": session.Back(); break;
                        case "clock":
                            clockStart = sceneEntered = clock.Elapsed;
                            used.Clear();
                            break;
                        case "choose" when present: Act("choose", command.Argument); break;
                        case "choose": session.Choose(command.Argument); break;
                        case "scene" when present: Act("scene", command.Argument); break;
                        case "scene" when int.TryParse(command.Argument, out var index): session.GoToScene(index, play: false); break;
                    }
                }

                var now = clock.Elapsed;
                if (!present && now - lastWatch >= WatchInterval)
                {
                    lastWatch = now;
                    if (Changed() != written)
                    {
                        session.Reload();
                        // The reload can change the list of imported files.
                        written = Changed();
                        Report(session, log);
                    }
                }

                if (overview is null) session.Advance((now - lastTick).TotalSeconds);
                if (CurrentScene() is var sceneIndex && sceneIndex != sceneNow) (sceneNow, sceneEntered) = (sceneIndex, now);
                if (sceneNow >= 0 && !loaded) used[sceneNow] = used.GetValueOrDefault(sceneNow) + (now - lastTick).TotalSeconds;
                var inScene = now - sceneEntered;
                lastTick = now;

                var timeline = session.Timeline;
                if (!ReferenceEquals(timeline, shown))
                {
                    var resize = shown is null || shown.Width != timeline.Width || shown.Height != timeline.Height;
                    shown = timeline;
                    // The overview shows the scenes of the timeline before the change.
                    overview?.Dispose();
                    overview = null;
                    frames?.Dispose();
                    frames = new FrameRenderer(timeline) { ShowCaptions = captions, FastVideo = true, Live = true };
                    try
                    {
                        frames.Prepare();
                    }
                    catch (ScriptException failure) when (!present)
                    {
                        log.WriteLine(failure.Message);
                    }
                    loaded = true;
                    notes?.Load(timeline);
                    if (audio.Load(timeline) is { } audioError)
                    {
                        if (present) throw new ScriptException(audioError);
                        log.WriteLine(audioError);
                    }
                    if (resize)
                    {
                        if (texture != null) SDL_DestroyTexture(texture);
                        texture = SDL_CreateTexture(renderer, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888,
                            SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, timeline.Width, timeline.Height);
                        if (texture == null) throw Failure("make the texture");
                        SDL_SetRenderLogicalPresentation(renderer, timeline.Width, timeline.Height,
                            SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_LETTERBOX);
                    }
                }

                // The frame time is the start of the frame that contains the time position, as in the rendered MP4.
                var frameTime = session.FrameTime;
                string? drawError = null;
                try
                {
                    frames!.State = session.State;
                    frames.Wait = session.Wait;
                    if (session.Poster && !ReferenceEquals(posterOf, timeline)) (poster, posterOf) = (Thumbnails.Pixels(timeline), timeline);
                    ReadOnlySpan<byte> frame = overview is not null && !forPresenter ? overview.Draw(selected, CurrentScene())
                        : session.Poster && poster is not null ? poster
                        : frames.Render(frameTime, session.Drift);
                    fixed (byte* pixels = frame)
                        SDL_UpdateTexture(texture, null, (nint)pixels, timeline.Width * 4);
                    if (server is not null)
                    {
                        server.Publish(RemoteState.From(session, clock.Elapsed - clockStart, DateTime.Now, inScene));
                        server.PublishFrame(frame, timeline.Width, timeline.Height);
                    }
                    var state = PresenterState.From(session, clock.Elapsed - clockStart, DateTime.Now, inScene);
                    if (overview is not null && forPresenter) notes?.Show(overview.Draw(selected, CurrentScene()), state, full: true);
                    else notes?.Show(frame, state, full: false);
                }
                catch (ScriptException error)
                {
                    drawError = error.Message;
                }

                if (overview is null && !session.Poster) audio.Update();
                else audio.Pause();
                voice?.Update();

                // The first frame after a load is slow, because it opens the fonts and the assets. The playback clock
                // starts after that frame, thus the playback does not jump over the start.
                if (loaded)
                {
                    firstFrame = true;
                    loaded = false;
                    lastTick = clock.Elapsed;
                    if (recording is not null && !talkClock.IsRunning) talkClock.Start();
                }

                SDL_SetRenderDrawColor(renderer, 0, 0, 0, 255);
                SDL_RenderClear(renderer);
                SDL_RenderTexture(renderer, texture, null, null);
                if (!present) DrawProgress(renderer, session);
                if (showCode && codeTexture != null)
                {
                    // The code is in the center, at 70 % of the height of the frame.
                    var height = timeline.Height * 0.7f;
                    var width = height * codeWidth / codeHeight;
                    var box = new SDL_FRect { x = (timeline.Width - width) / 2, y = (timeline.Height - height) / 2, w = width, h = height };
                    SDL_RenderTexture(renderer, codeTexture, null, &box);
                }
                // A frame that needs more time than the frame budget makes the playback stop for a moment. The log tells
                // the author of a script where that occurs.
                var work = (clock.Elapsed - frameStart).TotalMilliseconds;
                if (!firstFrame && session.Presenting && overview is null && work > 1000.0 / timeline.Fps)
                    log.WriteLine($"Late frame: {work:0} ms at {session.Time:0.00} seconds.");

                SDL_RenderPresent(renderer);

                var next = Title(name, session, drawError);
                if (next != title) SDL_SetWindowTitle(window, title = next);
            }
        }
        finally
        {
            // The report of the practice: the time in each scene against its target.
            if (present && used.Count > 0 && used.Values.Sum() >= 1) log.WriteLine(Practice.Report(session.Timeline, used));
            if (recording is not null)
            {
                voice?.Dispose();
                recording.Duration = Math.Round(talkClock.Elapsed.TotalSeconds, 3);
                recording.Save(record!);
                log.WriteLine($"Wrote {record}: a talk of {recording.Duration:0.#} seconds with {recording.Events.Count} actions{(recording.Microphone is null ? "" : " and the voice in " + recording.Microphone)}.");
                log.WriteLine($"To make the MP4 of the talk: limelight render {sourcePath} --talk {record}");
            }
            server?.Dispose();
            if (codeTexture != null) SDL_DestroyTexture(codeTexture);
            notes?.Dispose();
            overview?.Dispose();
            frames?.Dispose();
            audio.Dispose();
            if (texture != null) SDL_DestroyTexture(texture);
            SDL_DestroyRenderer(renderer);
            SDL_DestroyWindow(window);
            SDL_Quit();
        }
    }

    /// <summary>
    /// Puts the windows on the displays. A presentation with no presenter view fills the display. With a presenter
    /// view and two displays, the presentation fills the display that is not the primary display, and the presenter
    /// view fills the primary display. With a presenter view and one display, the two windows have their usual size,
    /// thus the presenter sees the two.
    /// </summary>
    private static void Arrange(SDL_Window* window, PresenterWindow? notes, bool present)
    {
        if (!present) return;
        if (notes is null)
        {
            // The window gets the keyboard before and after it fills the display. The change to the full display
            // is a move to a different desktop on macOS, and the window can lose the keyboard there.
            SDL_RaiseWindow(window);
            SDL_SetWindowFullscreen(window, true);
            SDL_SyncWindow(window);
            SDL_RaiseWindow(window);
            SDL_HideCursor();
            return;
        }

        SDL_ShowCursor();
        int count;
        var displays = SDL_GetDisplays(&count);
        var primary = SDL_GetPrimaryDisplay();
        SDL_DisplayID? second = null;
        for (var i = 0; displays != null && i < count; i++)
            if (displays[i] != primary) second ??= displays[i];
        if (displays != null) SDL_free(displays);

        if (second is not { } audience)
        {
            SDL_SetWindowFullscreen(window, false);
            // The window of the presentation gets the keyboard, thus the keys work with no click.
            SDL_RaiseWindow(notes.Window);
            SDL_RaiseWindow(window);
            return;
        }
        Fill(window, audience);
        Fill(notes.Window, primary);
        SDL_RaiseWindow(notes.Window);

        static void Fill(SDL_Window* target, SDL_DisplayID display)
        {
            SDL_SetWindowFullscreen(target, false);
            // This position value is the center of a display.
            var center = (int)(0x2FFF0000u | (uint)display);
            SDL_SetWindowPosition(target, center, center);
            SDL_SyncWindow(target);
            SDL_SetWindowFullscreen(target, true);
        }
    }

    /// <summary>Draws a bar at the bottom edge that shows the time position, the scene starts and the marks.</summary>
    private static void DrawProgress(SDL_Renderer* renderer, PreviewSession session)
    {
        var timeline = session.Timeline;
        if (timeline.Duration <= 0) return;
        float width = timeline.Width, height = timeline.Height;
        var bar = Math.Max(4f, height / 180);
        var red = session.Error is not null;

        Fill(renderer, 0, height - bar, width, bar, 255, 255, 255, 40);
        Fill(renderer, 0, height - bar, (float)(session.Time / timeline.Duration) * width, bar,
            red ? (byte)255 : (byte)80, red ? (byte)70 : (byte)200, red ? (byte)70 : (byte)120, 220);
        foreach (var scene in timeline.Scenes.Skip(1))
            Fill(renderer, (float)(scene.Start / timeline.Duration) * width - 1, height - bar * 2, 2, bar * 2, 255, 255, 255, 200);
        foreach (var mark in timeline.Marks)
        {
            if (mark.LoopStart is { } start)
                Fill(renderer, (float)(start / timeline.Duration) * width, height - bar * 1.5f, (float)((mark.Time - start) / timeline.Duration) * width, bar / 2, 255, 176, 0, 255);
            Fill(renderer, (float)(mark.Time / timeline.Duration) * width - bar / 2, height - bar * 2, bar, bar, 255, 176, 0, 255);
        }
    }

    private static void Fill(SDL_Renderer* renderer, float x, float y, float w, float h, byte r, byte g, byte b, byte a)
    {
        var rect = new SDL_FRect { x = x, y = y, w = w, h = h };
        SDL_SetRenderDrawBlendMode(renderer, SDL_BlendMode.SDL_BLENDMODE_BLEND);
        SDL_SetRenderDrawColor(renderer, r, g, b, a);
        SDL_RenderFillRect(renderer, &rect);
    }

    private static string Title(string name, PreviewSession session, string? drawError)
    {
        var state = session.Choice?.Choices is { } choices ? $"choice: press {string.Join(", ", choices.Keys)}" : session.Looping ? "loop: press Space" : session.Playing ? "play" : session.Holding ? "hold: press Space" : "pause";
        var scene = session.Scene?.Name ?? "no scene";
        var text = $"{name} | {session.Time:0.00} / {session.Timeline.Duration:0.00} s | {scene} | {state}";
        var error = session.Error ?? drawError;
        return error is null ? text : $"ERROR: {error.ReplaceLineEndings(" ")} | {text}";
    }

    private static void Report(PreviewSession session, TextWriter log)
    {
        var time = DateTime.Now.ToString("HH:mm:ss");
        var timeline = session.Timeline;
        log.WriteLine(session.Error is null
            ? $"[{time}] Loaded: {timeline.Scenes.Count} scenes, {timeline.Duration:0.##} seconds, {timeline.Marks.Count} marks."
            : $"[{time}] {session.Error}");
    }

    private static (int Width, int Height) WindowSize(Timeline timeline)
    {
        var scale = Math.Min(1.0, Math.Min(1280.0 / timeline.Width, 720.0 / timeline.Height));
        return ((int)(timeline.Width * scale), (int)(timeline.Height * scale));
    }

    private static DateTime LastWrite(string path)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path);
        }
        catch (IOException)
        {
            return default;
        }
    }

    private static InvalidOperationException Failure(string action) =>
        new($"The preview cannot {action}: {SDL_GetError()}");
}
