using System.Globalization;
using Limelight.Core;
using Limelight.Preview;

// The command-line program uses the ffmpeg that Limelight downloads. The tests call Cli.Run and use the ffmpeg on PATH.
Tools.Provider = ManagedFfmpeg.Find;
return Cli.Run(args, Console.Out, Console.Error);

public static class Cli
{
    /// <summary>The text that tells an LLM in a different project that Limelight is there, and how to start.</summary>
    public const string Agents = """
        ## Limelight

        Limelight makes a presentation or a video from a JavaScript script, and it can show a presentation to the
        user inside the chat and get the answers. The command is `limelight`. If the MCP server "limelight" is
        connected, its tools do the same.

        - Before you write a script, read the guide: the `guide` tool, or `limelight guide`.
        - For a first script from a Markdown outline, use the `outline` tool, or `limelight outline <file.md>`.
        - To explain a change of code, an architecture or a plan with options, show a short presentation with the
          `show` tool, or `limelight show <script>`. The guide has the procedure in its section "Show a
          presentation to a person".
        - `limelight types` prints each function of the script API, and `limelight` with no argument prints each command.
        """;

    private const string Usage = """
        Usage:
          An LLM reads `limelight guide` first: how to write a script, and how to show it to a person in a chat.
          A <source> is a script file or a bundle file. A script file is JavaScript (.js) or TypeScript (.ts).
          Each command with a script accepts --size <width>x<height>, or --size wide, tall or square. That frame
          size replaces the size of the script, thus one script gives a wide video and a tall video.
          Each command with a script accepts --speech <engine>, which replaces the speech engine of the script:
          for example --speech recorded for the voice of the author, or --speech none for no speech.
          Each command with a script accepts --language <code> for a presentation with languages. The render
          command also accepts --language all, which makes one MP4 for each language.

          limelight render <source> [-o <output.mp4>] [--captions] [--talk <file.talk.json>]
              Render the presentation to an MP4 file. The MP4 holds the captions as a subtitle stream.
              With --captions, the captions are a part of the picture.
              With --talk, render the record of a talk: the frames that the audience saw, with the voice.
              The preview, present, frame and sheet commands also accept --captions.
              The frame and sheet commands show the frames of the MP4. With --live, they show the frames of the live player.
          limelight preview <script.js>
              Open a window that shows the presentation and runs the script again when the file changes.
          limelight compile <script.js> [-o <bundle file>]
              Write a bundle: the timeline as data and the assets prepared for the live player.
          limelight package <source> [--target <win-x64|win-arm64|osx-arm64|osx-x64|linux-x64|linux-arm64>] [--include-decoder] [-o <folder>]
              Write a folder with a player program and the presentation, for a computer that has no Limelight.
              The computer needs no ffmpeg and no .NET. If the presentation has video, the player downloads the
              video decoder from Cisco on its first start. With --include-decoder, the folder holds the decoder.
          limelight present <source> [--presenter] [--remote] [--record [<file.talk.json>]] [--no-microphone] [--no-thumbnail]
              Show the presentation in a full-screen live player. With --presenter, a second window shows the
              presenter view: the notes, the scene that follows, the time and the state of the playback. With two
              displays, the presenter view is on the primary display. The preview command also accepts --presenter.
              A presentation with a thumbnail shows it first, and Space starts the first scene. With
              --no-thumbnail, the presentation starts with the first scene.
              With --remote, a phone on the same network is the remote: the window shows a code, and the page
              of that code shows the frame, the notes and the buttons of the presenter.
              With --record, write the record of the talk: each action of the presenter with its time, and the
              microphone in a WAV file beside it. The render command makes an MP4 from the record.
          limelight show <source> [--page <file.html>] [--timeout <minutes>] [--port <port>]
              Play the presentation for a viewer with no window. The command writes a page that shows the picture
              and has the buttons for back, next and each key of a choice. A chat that shows HTML can show that
              page, and a browser can open the address. The command prints one line of JSON for each event:
              ready, scene, answer, and done when the viewer ends the presentation. The show stops by itself
              --timeout minutes after its start (30 by default), with a timeout event.
              A script with more() at its end tells that more scenes come. Add scenes to the script while the
              command runs: it runs the script again, keeps the place of the viewer, and prints a reloaded line.
          limelight events <address> [--after <count>] [--timeout <minutes>]
              Wait for the next events of the viewer of a show command, and print them. The address is the
              localUrl or the url of the ready line. The last line is {"next": <count>}: give that count to
              --after of the next call. The first count is 1, which is after the ready line.
              The command ends when it has an answer, a question, a waiting, a reloaded, an error, a done or a
              timeout event. After --timeout minutes with no such event (9 by default), it prints a quiet event.
          limelight frame <source> --at <seconds>[,<seconds>...] [-o <output.png>] [--presenter] [--held <seconds>]
              Write the frame at each time to a PNG file. More than one time adds the time to each file name.
              With --held, --at is the time of a hold mark or a choice mark, and the PNG shows the live player
              after that number of seconds of the wait: a character moves in a wait.
              With --presenter, the PNG shows the presenter view at that time. With --overview, the PNG shows the
              scene overview, and --at is not necessary.
          limelight sheet <source> [--count <frames>] [--columns <frames>] [--cell <pixels>] [-o <output.png>]
              Write one PNG that shows frames from the full presentation, and the frame at each mark.
          limelight captions <source> [-o <file.srt or file.vtt>]
              Print the captions in the SRT format, or write them to an SRT file or a WebVTT file.
          limelight chapters <source> [-o <file.txt>]
              Print one line for each scene with its start time and its title, for the description of a video.
              The MP4 from the render command holds the same chapters.
          limelight handout <source> [-o <file.pdf>] [--paper <letter|a4>] [--no-notes]
              Write a PDF with one picture for each scene and each wait, two on each page, with the title of the
              scene and the note of the presenter below each picture.
          limelight agents
              Print a short text for the CLAUDE.md or the AGENTS.md of a different project. It tells an LLM there
              that Limelight is on the computer and how to start.
          limelight types [-o <limelight.d.ts>]
              Print the TypeScript declarations of the script API, or write them to a file.
          limelight guide
              Print how to write a script: the procedure, the rules for a good result, and the usual faults.
          limelight mcp
              Run a Model Context Protocol server on the standard input and output. It gives the guide, types,
              review, check, diff, frame, inspect, outline and render commands to an LLM as tools.
          limelight outline <outline.md> [-o <script.js>] [--force]
              Write a first script from a Markdown outline. A heading of the first level becomes a title scene.
              Below each other heading, a list becomes a list scene, a code block becomes a code scene, and an
              image becomes an image scene. With --force, the command replaces a script that exists.
          limelight record <script> [--all]
              Record the voice of the author for the sentences of the say() calls. A window shows each sentence
              that has no recording, and the microphone records it. With --all, record each sentence again.
              presentation({ speech: "recorded" }) uses the recordings in place of a speech program.
          limelight thumbnail <source> [-o <output.png>]
              Write the thumbnail of the presentation to a PNG. The script makes the thumbnail with thumbnail().
              The render command also writes it beside the MP4 and puts it into the MP4 as its cover.
          limelight voices [<text>]
              Print the Piper voices that say() can use, or only the voices that have the text in their names.
              presentation({ speech: "piper", voice: "<name>" }) selects a voice. Limelight downloads it on its first use.
          limelight voices license <name>
              Print the license of a Piper voice, from the description that its maker published.
          limelight voices kokoro [<text>]
              Print the voices of the Kokoro model, which sounds more natural than a Piper voice.
              presentation({ speech: "kokoro", voice: "<name>" }) selects a voice. Limelight downloads the model on its first use.
          limelight bench <source>
              Draw each frame in sequence and print the draw time. This shows if the live player can keep the frame rate.
          limelight check <source> [--min-text <pixels at 1080>] [--min-contrast <ratio>] [--caption-speed <characters for each second>] [--min-seconds <seconds>]
              Find layout faults with no picture: text outside the frame, text that covers other text, text that is wider
              than the box below it, small text, low contrast, and a caption that shows for too short a time.
              The exit code is 1 if the check finds a fault.
          limelight review <source> [-o <output.png>]
              Print one report of the presentation: each scene with its line, its duration, its marks and its
              notes, the pace, and the result of the check. Write a PNG with one frame for each scene and each wait.
          limelight diff <script.js> [--base <commit or script file>] [-o <output.png>]
              Compare the script with an earlier version, scene by scene, and print the scenes that changed.
              The base is a git commit (the default is HEAD) or a different script file. With -o, write a PNG with
              the old frame and the new frame of each scene that changed.
          limelight inspect <source> [--at <seconds>]
              Print the manifest. With --at, print the property values of each node at that time.
        """;

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        Limelight.Svg.SvgImages.Register();
        try
        {
            if (args is ["voices", "license", var licensed, ..])
            {
                output.WriteLine(Piper.License(licensed));
                return 0;
            }
            if (args is ["voices", "kokoro", ..])
            {
                output.WriteLine(Kokoro.Format(args.Length > 2 ? args[2] : ""));
                return 0;
            }
            if (args is ["voices", ..])
            {
                output.WriteLine(Piper.Format(Piper.Voices(args.Length > 1 ? args[1] : "")));
                return 0;
            }
            if (args is ["guide", ..])
            {
                output.Write(ScriptHost.Guide());
                return 0;
            }
            if (args is ["agents", ..])
            {
                output.WriteLine(Agents);
                return 0;
            }
            if (args is ["mcp", ..]) return McpServer.Run(Console.In, output);
            if (args is ["outline", _, ..])
                return WriteOutline(args, output, error);
            if (args is ["types", ..])
            {
                if (Option(args, "-o") is { } file)
                {
                    File.WriteAllText(file, ScriptHost.Declarations());
                    output.WriteLine($"Wrote {file}.");
                }
                else
                {
                    output.Write(ScriptHost.Declarations());
                }
                return 0;
            }
            if (args is ["events", _, ..]) return ShowEvents.Run(args, output);
            if (args.Length < 2)
            {
                error.WriteLine(Usage);
                return 2;
            }

            var scriptPath = args[1];
            var isBundle = Bundle.IsBundle(scriptPath);
            if (!isBundle && !File.Exists(scriptPath))
                throw new ScriptException($"\"{scriptPath}\" is not a script file and not a bundle.");
            var allLanguages = Option(args, "--language") == "all";
            var language = allLanguages ? null : Option(args, "--language");
            if (language is not null && isBundle) throw new ScriptException("A bundle has one language. Use --language with a script.");
            if (allLanguages && args[0] != "render") throw new ScriptException("Only the render command accepts --language all. Give one language to this command.");
            var size = FrameSize(Option(args, "--size"));
            if (size is not null && isBundle) throw new ScriptException("A bundle has a fixed frame size. Use --size with a script.");
            Timeline Load() => isBundle
                ? Bundle.Read(scriptPath)
                : ScriptHost.Record(File.ReadAllText(scriptPath), Path.GetDirectoryName(Path.GetFullPath(scriptPath)), typeScript: TypeScript.IsTypeScript(scriptPath), size: size, language: language, speech: Option(args, "--speech"));

            var showCaptions = args.Contains("--captions");
            if (args[0] == "preview")
            {
                output.WriteLine(PreviewWindow.PreviewKeys);
                PreviewWindow.Run(new PreviewSession(Load), scriptPath, output, present: false, captions: showCaptions, presenter: args.Contains("--presenter"), remote: args.Contains("--remote"));
                return 0;
            }
            if (args[0] == "present")
            {
                var session = new PreviewSession(Load);
                if (session.Error is not null) throw new ScriptException(session.Error);
                output.WriteLine(PreviewWindow.PresentKeys);
                PreviewWindow.Run(session, scriptPath, output, present: true, captions: showCaptions, presenter: args.Contains("--presenter"), remote: args.Contains("--remote"),
                    record: args.Contains("--record") ? Option(args, "--record") is { } named && !named.StartsWith("--", StringComparison.Ordinal) && named != scriptPath ? named : Path.ChangeExtension(scriptPath, ".talk.json") : null,
                    microphone: !args.Contains("--no-microphone"), thumbnail: !args.Contains("--no-thumbnail"));
                return 0;
            }

            if (args[0] == "show")
            {
                using var show = new Show(Load, output, int.TryParse(Option(args, "--port"), out var port) ? port : RemoteServer.DefaultPort + 1, isBundle ? null : scriptPath) { WaitForViewer = true };
                var page = Option(args, "--page") ?? Path.ChangeExtension(scriptPath, ".show.html");
                File.WriteAllText(page, show.Page);
                show.Ready(Path.GetFullPath(page));
                var minutes = double.TryParse(Option(args, "--timeout"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var given) && given > 0 ? given : 30;
                show.Run(TimeSpan.FromMinutes(minutes));
                // A program that asks for the events gets the last event before the server stops.
                Thread.Sleep(1500);
                return 0;
            }

            var timeline = Load();

            switch (args[0])
            {
                case "render":
                    if (Option(args, "--talk") is { } talkFile)
                    {
                        var talk = TalkRecording.Load(talkFile);
                        var talkVideo = Option(args, "-o") ?? Path.ChangeExtension(talkFile, ".mp4");
                        var voice = talk.Microphone is null ? null : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(talkFile))!, talk.Microphone);
                        if (voice is not null && !File.Exists(voice)) throw new ScriptException($"The voice file \"{voice}\" of the talk does not exist.");
                        VideoEncoder.EncodeTalk(timeline, talk, talkVideo, voice);
                        output.WriteLine($"Wrote {talkVideo}: the talk of {talk.Duration:0.##} seconds with {talk.Events.Count} actions.");
                        return 0;
                    }
                    // A render with a different frame size or with a language does not replace the usual MP4 of the script.
                    // A video site does not read the cover of an MP4, thus the thumbnail is also a file beside the MP4.
                    void WriteThumbnail(Timeline rendered, string path)
                    {
                        if (Thumbnails.Png(rendered) is not { } png) return;
                        File.WriteAllBytes(Path.ChangeExtension(path, ".png"), png);
                        output.WriteLine($"Wrote {Path.ChangeExtension(path, ".png")}: the thumbnail. The MP4 has it as its cover.");
                    }
                    string Video(string? code) => Path.ChangeExtension(scriptPath, null)
                        + (code is not null ? $"-{code}" : "") + (size is { } other ? $"-{other.Width}x{other.Height}" : "") + ".mp4";
                    if (allLanguages)
                    {
                        if (timeline.Languages.Count == 0) throw new ScriptException("The presentation has no languages. Give them: presentation({ languages: [\"en\", \"de\"] }).");
                        if (Option(args, "-o") is not null) throw new ScriptException("The render of all languages gives each MP4 its own name, thus it does not accept -o.");
                        // The script runs one time for each language, because the speech of each language has its own timing.
                        foreach (var code in timeline.Languages)
                        {
                            language = code;
                            var translated = Load();
                            VideoEncoder.Encode(translated, Video(code), burnCaptions: showCaptions);
                            output.WriteLine($"Wrote {Video(code)}: {translated.FrameCount} frames, {translated.Duration:0.##} seconds, the language {code}.");
                            WriteThumbnail(translated, Video(code));
                        }
                        return 0;
                    }
                    var video = Option(args, "-o") ?? Video(language);
                    VideoEncoder.Encode(timeline, video, burnCaptions: showCaptions);
                    output.WriteLine($"Wrote {video}: {timeline.FrameCount + VideoEncoder.TailFrames(timeline)} frames, {timeline.Duration:0.##} seconds, {timeline.Marks.Count} marks.");
                    WriteThumbnail(timeline, video);
                    if (Encoders.H264.Count == 0)
                        output.WriteLine("The ffmpeg on this computer has no H.264 encoder, thus the MP4 has MPEG-4 video. Some video services do not accept that.");
                    return 0;
                case "thumbnail":
                {
                    var png = Thumbnails.Png(timeline)
                        ?? throw new ScriptException("The presentation has no thumbnail. Add one to the script: thumbnail(s => { ... }), thumbnail(\"cover.png\") or thumbnail({ scene: \"intro\", at: 2 }).");
                    var picture = Option(args, "-o") ?? Path.ChangeExtension(scriptPath, null) + (size is { } shape ? $"-{shape.Width}x{shape.Height}" : "") + ".png";
                    File.WriteAllBytes(picture, png);
                    output.WriteLine($"Wrote {picture}: the thumbnail.");
                    return 0;
                }
                case "frame":
                    var image = Option(args, "-o") ?? Path.ChangeExtension(scriptPath, ".png");
                    if (args.Contains("--overview"))
                    {
                        // The overview has the scene at the time as the selected scene, as it is when the presenter opens it.
                        var overviewTime = Option(args, "--at") is { } text0 ? Times(text0)[0] : 0;
                        var index = Math.Max(0, timeline.Scenes.Index().Where(s => s.Item.Start <= overviewTime).Select(s => s.Index).DefaultIfEmpty(0).Max());
                        using var overview = new SceneOverview(timeline);
                        using var picture = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(timeline.Width, timeline.Height, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul));
                        overview.Draw(index, index).CopyTo(picture.GetPixelSpan());
                        using var data = picture.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                        File.WriteAllBytes(image, data.ToArray());
                        output.WriteLine($"Wrote {image}: the overview of {timeline.Scenes.Count} scenes.");
                        return 0;
                    }
                    var times = Times(Option(args, "--at") ?? throw new ScriptException("The frame command needs --at <seconds>."));
                    var presenter = args.Contains("--presenter");
                    using (var renderer = new FrameRenderer(timeline) { ShowCaptions = showCaptions, Live = presenter || args.Contains("--live") })
                    using (var view = presenter ? new PresenterView(timeline) : null)
                    {
                        foreach (var time in times)
                        {
                            var path = times.Length == 1
                                ? image
                                : Path.ChangeExtension(image, null) + "-" + time.ToString("0.00", CultureInfo.InvariantCulture) + Path.GetExtension(image);
                            if (view is not null)
                            {
                                // The view shows the state of a live player that the presenter moved to the time.
                                var session = new PreviewSession(() => timeline);
                                session.Seek(time);
                                view.WritePng(PresenterState.From(session, TimeSpan.FromSeconds(time), DateTime.Now, TimeSpan.FromSeconds(time - (session.Scene?.Start ?? 0))), renderer.Render(session.FrameTime), path);
                                output.WriteLine($"Wrote {path}: the presenter view at {time:0.###} seconds.");
                                continue;
                            }
                            // With --held, the frame is that of the live player after a wait of some seconds at the mark at the time.
                            if (Option(args, "--held") is { } heldText)
                            {
                                if (!double.TryParse(heldText, NumberStyles.Float, CultureInfo.InvariantCulture, out var held) || held < 0)
                                    throw new ScriptException($"\"{heldText}\" is not a valid value for --held. Use a number of seconds of zero or more.");
                                var mark = timeline.Marks.Where(m => m.Kind is MarkKind.Hold or MarkKind.Choice).MinBy(m => Math.Abs(m.Time - time));
                                if (mark is null || Math.Abs(mark.Time - time) > 0.05)
                                    throw new ScriptException($"--held needs the time of a hold mark or a choice mark with --at. {(mark is null ? "The presentation has no such mark." : $"The nearest one is at {mark.Time:0.###} seconds.")}");
                                renderer.Wait = (mark.Time, held);
                                renderer.WritePng(timeline.WaitTime(mark), path);
                                output.WriteLine($"Wrote {path}: the frame of the live player after {held:0.###} seconds of the wait at {mark.Time:0.###} seconds.");
                                continue;
                            }
                            renderer.WritePng(time, path);
                            output.WriteLine($"Wrote {path}: the frame at {time:0.###} seconds.");
                        }
                    }
                    return 0;
                case "sheet":
                    var count = Option(args, "--count") is { } text && int.TryParse(text, out var parsed) && parsed > 0 ? parsed : 12;
                    var sheet = Option(args, "-o") ?? Path.ChangeExtension(scriptPath, ".sheet.png");
                    var sheetTimes = ContactSheet.Times(timeline, count);
                    int Number(string name, int fallback) => Option(args, name) is { } value && int.TryParse(value, out var number) && number > 0
                        ? number
                        : Option(args, name) is { } wrong ? throw new ScriptException($"\"{wrong}\" is not a valid value for {name}. Use a whole number of 1 or more.") : fallback;
                    ContactSheet.Write(timeline, sheetTimes, sheet, Number("--columns", 4), showCaptions, Number("--cell", 480), args.Contains("--live"));
                    output.WriteLine($"Wrote {sheet}: {sheetTimes.Count} frames.");
                    return 0;
                case "captions":
                    var vtt = Option(args, "-o") is { } name && name.EndsWith(".vtt", StringComparison.OrdinalIgnoreCase);
                    var captionText = vtt ? Captions.ToVtt(timeline.ForVideo()) : Captions.ToSrt(timeline.ForVideo());
                    if (Option(args, "-o") is { } captionFile)
                    {
                        File.WriteAllText(captionFile, captionText);
                        output.WriteLine($"Wrote {captionFile}: {timeline.Captions.Count} captions.");
                    }
                    else
                    {
                        output.Write(captionText);
                    }
                    return 0;
                case "chapters":
                    if (Option(args, "-o") is { } chapterFile)
                    {
                        File.WriteAllText(chapterFile, Chapters.ToText(timeline.ForVideo()));
                        output.WriteLine($"Wrote {chapterFile}: {timeline.Scenes.Count} chapters.");
                    }
                    else
                    {
                        output.Write(Chapters.ToText(timeline.ForVideo()));
                    }
                    return 0;
                case "handout":
                    var handout = Option(args, "-o") ?? Path.ChangeExtension(scriptPath, ".pdf");
                    var pages = Handout.Write(timeline, handout, Option(args, "--paper") ?? "letter", notes: !args.Contains("--no-notes"));
                    output.WriteLine($"Wrote {handout}: {pages} {(pages == 1 ? "page" : "pages")}.");
                    return 0;
                case "record":
                    var sentences = timeline.Sentences.Distinct().ToArray();
                    if (sentences.Length == 0) throw new ScriptException("The script has no say() call, thus it has no sentence to record.");
                    var todo = args.Contains("--all") ? sentences : VoiceRecordings.Missing(timeline.Recordings, sentences);
                    if (todo.Count == 0)
                    {
                        output.WriteLine($"Each of the {sentences.Length} sentences has a recording in {timeline.Recordings}. Use --all to record them again.");
                        return 0;
                    }
                    output.WriteLine($"{todo.Count} of {sentences.Length} sentences to record into {timeline.Recordings}.");
                    output.WriteLine(RecordWindow.Keys);
                    var recorded = RecordWindow.Run(todo, timeline.Recordings, output);
                    var left = VoiceRecordings.Missing(timeline.Recordings, sentences).Count;
                    output.WriteLine($"Recorded {recorded} {(recorded == 1 ? "sentence" : "sentences")}. {(left == 0 ? "Each sentence has a recording." : $"{left} {(left == 1 ? "sentence has" : "sentences have")} no recording.")}");
                    output.WriteLine("To use the recordings: presentation({ speech: \"recorded\" }).");
                    return 0;
                case "compile":
                    var bundle = Option(args, "-o") ?? Path.ChangeExtension(scriptPath, Bundle.Extension);
                    Bundle.WriteFile(timeline, bundle);
                    output.WriteLine($"Wrote {bundle}: {new FileInfo(bundle).Length / 1024.0 / 1024.0:0.0} MB, {timeline.Scenes.Count} scenes, {timeline.Duration:0.##} seconds.");
                    return 0;
                case "bench":
                    output.WriteLine(Bench.Run(timeline));
                    return 0;
                case "package":
                    var target = Option(args, "--target") ?? Platform.Current;
                    var title = Path.GetFileNameWithoutExtension(Path.TrimEndingDirectorySeparator(scriptPath));
                    var package = Option(args, "-o") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(scriptPath))!, $"{title}-{target}");
                    Packager.Write(timeline, title, target, package, output, args.Contains("--include-decoder"));
                    return 0;
                case "check":
                    double Limit(string name, double fallback) => Option(args, name) is { } value
                        ? double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number >= 0
                            ? number
                            : throw new ScriptException($"\"{value}\" is not a valid value for {name}. Use a number of 0 or more.")
                        : fallback;
                    var limits = new CheckOptions();
                    limits = limits with
                    {
                        MinTextSize = Limit("--min-text", limits.MinTextSize * 1080) / 1080,
                        MinContrast = Limit("--min-contrast", limits.MinContrast),
                        MaxCaptionSpeed = Limit("--caption-speed", limits.MaxCaptionSpeed),
                        MinSeconds = Limit("--min-seconds", limits.MinSeconds),
                    };
                    var findings = Checker.Check(timeline, limits);
                    output.WriteLine(Checker.Format(findings));
                    return findings.Count == 0 ? 0 : 1;
                case "review":
                    var reviewSheet = Option(args, "-o") ?? Path.ChangeExtension(scriptPath, ".review.png");
                    output.WriteLine($"Review of {scriptPath}");
                    output.WriteLine(Review.Text(timeline, Checker.Check(timeline)));
                    var reviewTimes = Review.SheetTimes(timeline);
                    if (reviewTimes.Count > 0)
                    {
                        ContactSheet.Write(timeline, reviewTimes, reviewSheet, 4, showCaptions, 480, args.Contains("--live"), thumbnail: true);
                        output.WriteLine();
                        output.WriteLine($"Wrote {reviewSheet}: {reviewTimes.Count} frames, one for each scene and each wait. Look at it.");
                    }
                    return 0;
                case "diff":
                    var baseName = Option(args, "--base") ?? "HEAD";
                    var folder = Path.GetDirectoryName(Path.GetFullPath(scriptPath))!;
                    var old = ScriptHost.Record(File.Exists(baseName) ? File.ReadAllText(baseName) : GitVersion(scriptPath, baseName), folder,
                        typeScript: TypeScript.IsTypeScript(File.Exists(baseName) ? baseName : scriptPath), size: size, language: language);
                    var changes = ScriptDiff.Compare(old, timeline);
                    output.WriteLine($"Compared {scriptPath} with {baseName}.");
                    output.WriteLine(ScriptDiff.Format(changes, old, timeline));
                    if (Option(args, "-o") is { } diffImage)
                    {
                        var rows = ScriptDiff.WritePng(old, timeline, changes, diffImage);
                        output.WriteLine(rows > 0 ? $"Wrote {diffImage}: the old frame and the new frame of {rows} {(rows == 1 ? "scene" : "scenes")}." : "No scene changed, thus there is no PNG.");
                    }
                    return 0;
                case "inspect":
                    output.WriteLine(Option(args, "--at") is { } at
                        ? Manifest.StateJson(timeline, Times(at)[0])
                        : Manifest.ToJson(timeline));
                    return 0;
                default:
                    error.WriteLine($"The command \"{args[0]}\" does not exist.");
                    error.WriteLine(Usage);
                    return 2;
            }
        }
        catch (Exception e) when (e is ScriptException or InvalidOperationException)
        {
            error.WriteLine(e.Message);
            return 1;
        }
    }

    private static int WriteOutline(string[] args, TextWriter output, TextWriter error)
    {
        var outline = args[1];
        if (!File.Exists(outline)) throw new ScriptException($"The outline file \"{outline}\" does not exist.");
        var script = Option(args, "-o") ?? Path.ChangeExtension(outline, ".js");
        if (File.Exists(script) && !args.Contains("--force"))
            throw new ScriptException($"The script \"{script}\" exists. Use --force to replace it, or -o to give a different name.");

        // An image path in the outline is relative to the outline. In the script, it is relative to the script.
        var outlineFolder = Path.GetDirectoryName(Path.GetFullPath(outline))!;
        var scriptFolder = Path.GetDirectoryName(Path.GetFullPath(script))!;
        var result = Outline.ToScript(File.ReadAllText(outline), Path.GetFileName(outline),
            path => Path.GetRelativePath(scriptFolder, Path.GetFullPath(path, outlineFolder)).Replace('\\', '/'));
        File.WriteAllText(script, result.Text);
        output.WriteLine($"Wrote {script}: {result.Scenes} {(result.Scenes == 1 ? "scene" : "scenes")}.");
        if (result.Left.Count > 0)
            output.WriteLine($"{result.Left.Count} {(result.Left.Count == 1 ? "text of the outline is" : "texts of the outline are")} in no scene. The script has each of them as a comment.");

        try
        {
            var findings = Checker.Check(ScriptHost.Record(result.Text, scriptFolder));
            output.WriteLine(Checker.Format(findings));
            if (findings.Count > 0) output.WriteLine("Change the script, for example make a text shorter or divide a code block into two scenes.");
        }
        catch (ScriptException e)
        {
            error.WriteLine($"The script does not run: {e.Message}");
            return 1;
        }
        output.WriteLine($"To see it: limelight preview {script}");
        return 0;
    }

    /// <summary>The frame size of the size option: a width and a height such as 1080x1920, or the name of a shape.</summary>
    private static (int Width, int Height)? FrameSize(string? text)
    {
        if (text is null) return null;
        var parts = text.Split('x', 'X');
        return text.ToLowerInvariant() switch
        {
            "wide" => (1920, 1080),
            "tall" => (1080, 1920),
            "square" => (1080, 1080),
            _ when parts.Length == 2 && int.TryParse(parts[0], out var width) && int.TryParse(parts[1], out var height) => (width, height),
            _ => throw new ScriptException($"\"{text}\" is not a frame size. Use a width and a height such as 1080x1920, or wide, tall or square."),
        };
    }

    /// <summary>The text of a script file at a git commit.</summary>
    private static string GitVersion(string script, string commit)
    {
        var start = new System.Diagnostics.ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in (string[])["-C", Path.GetDirectoryName(Path.GetFullPath(script))!, "show", $"{commit}:./{Path.GetFileName(script)}"]) start.ArgumentList.Add(argument);
        try
        {
            using var process = System.Diagnostics.Process.Start(start)!;
            var errors = process.StandardError.ReadToEndAsync();
            var text = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0
                ? text
                : throw new ScriptException($"Limelight cannot get {Path.GetFileName(script)} at {commit}: {errors.Result.Trim()} Use --base with a commit that has the script, or with a script file.");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException($"Limelight cannot start git: {e.Message} Use --base with a script file.", e);
        }
    }

    private static double[] Times(string text) => text.Split(',').Select(part =>
        double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out var time)
            ? time
            : throw new ScriptException($"\"{part}\" is not a time in seconds.")).ToArray();

    private static string? Option(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
