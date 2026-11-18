using Jint;
using Jint.Native;
using Jint.Native.Function;
using Jint.Runtime;
using Jint.Runtime.Interop;
using Jint.Runtime.Modules;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>Runs a presentation script one time and records the timeline that the script describes.</summary>
public static partial class ScriptHost
{
    /// <summary>The TypeScript declarations of the script API, for editors and for an LLM that writes a script.</summary>
    public static string Declarations() => Resource("limelight.d.ts");

    /// <summary>The source of the library of parts, which a script imports as "limelight/parts".</summary>
    public static string Parts() => Resource("parts.js");

    /// <summary>
    /// The service that changes an SVG file into a PNG file, or null. A program that records scripts sets it. The
    /// live player does not, thus it does not hold the SVG library.
    /// </summary>
    public static ISvgImages? SvgImages { get; set; }

    /// <summary>A guide for an LLM or a person that writes a script: the procedure, the rules and the usual faults.</summary>
    public static string Guide() => Resource("guide.md");

    private static string Resource(string name)
    {
        using var stream = typeof(ScriptHost).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Runs a script one time and returns the timeline that it records.</summary>
    /// <param name="script">The text of the script.</param>
    /// <param name="baseDirectory">The directory that the asset paths and the import paths in the script are relative to.</param>
    /// <param name="imports">If not null, it gets the full path of each file that the script imports, also if the script fails.</param>
    /// <param name="typeScript">True if the script is TypeScript. Limelight then removes its types before it runs.</param>
    /// <param name="size">
    /// A width and a height of the frame that replace those of the script, or null. One script thus gives a wide
    /// video and a tall video, if it finds its positions from the size of the frame.
    /// </param>
    /// <param name="language">
    /// The language of this run, such as "de", or null for the first language of the presentation. The tr function
    /// of the script gives the text of that language.
    /// </param>
    /// <param name="speech">A speech engine that replaces the speech engine of the script, or null.</param>
    public static Timeline Record(string script, string? baseDirectory = null, ICollection<string>? imports = null, bool typeScript = false, (int Width, int Height)? size = null, string? language = null, string? speech = null)
    {
        baseDirectory = Path.GetFullPath(baseDirectory ?? Directory.GetCurrentDirectory());
        if (size is { } wanted && (wanted.Width <= 0 || wanted.Height <= 0 || wanted.Width % 2 != 0 || wanted.Height % 2 != 0))
            throw new ScriptException("The width and the height of the frame must be even numbers of more than zero.");
        var recorder = new Recorder(baseDirectory, size, language, speech);
        var loader = new ImportLoader(baseDirectory, imports, recorder.Lines);
        if (typeScript)
        {
            (script, var lines) = TypeScript.ToJavaScript(script);
            recorder.Lines[ImportLoader.MainName] = lines;
        }
        // An error from a function of the script API becomes an error of the script engine, which has the call stack.
        ScriptException? hostError = null;
        var engine = new Engine(options => options.Constraint(recorder.TimeLimit).EnableModules(loader).CatchClrExceptions(e =>
        {
            hostError = e as ScriptException;
            return hostError is not null;
        }));
        recorder.Engine = engine;
        // The presentation call gives the languages, thus the language value can change after it.
        engine.SetValue("language", recorder.Language);
        engine.SetValue("presentation", new Action<JsValue>(options =>
        {
            recorder.Configure(options);
            engine.SetValue("language", recorder.Language);
        }));
        engine.SetValue("tr", new Func<JsValue, string>(recorder.Translate));
        engine.SetValue("more", new Action(() => recorder.More = true));
        engine.SetValue("cubicBezier", new Func<double, double, double, double, string>(Easing.CubicBezier));
        engine.SetValue("steps", new Func<double, string>(Easing.Steps));
        // The scene function accepts (name, body) and (name, options, body).
        engine.SetValue("scene", new ClrFunction(engine, "scene", (_, arguments) =>
        {
            if (arguments.Length < 2 || !arguments[0].IsString())
                throw new ScriptException("scene() needs a name and a body, for example scene(\"intro\", s => { ... }).");
            var options = arguments.Length > 2 ? arguments[1] : null;
            // The call stack gives the last line of a call that has more than one line. The body of the scene starts
            // on the line of the call, thus its first line is the line of the scene.
            var line = arguments[^1] is Jint.Native.Function.ScriptFunction body && body.FunctionDeclaration?.Location is { } place
                && place.SourceFile is { } file && file.EndsWith(ImportLoader.MainName, StringComparison.Ordinal)
                    ? MapLine(recorder.Lines, ImportLoader.MainName, place.Start.Line)
                    : recorder.Location().Line;
            var scene = recorder.StartScene(arguments[0].AsString(), options, line);
            engine.Invoke(arguments[^1], scene);
            recorder.EndScene(scene);
            return JsValue.Undefined;
        }));

        // The thumbnail function accepts a body, a picture file, or the name of a scene with a time.
        engine.SetValue("thumbnail", new ClrFunction(engine, "thumbnail", (_, arguments) =>
        {
            var line = recorder.Location().Line;
            // The options are the last argument. A thumbnail from a scene has them in its one argument.
            var options = arguments.Length > 0 && arguments[^1].IsObject() && arguments[^1] is not Jint.Native.Function.Function ? arguments[^1] : JsValue.Undefined;
            var video = options.IsObject() ? Number(options, "video", 0) : 0;
            if (video < 0) throw new ScriptException("The time of the thumbnail in the MP4 (video) must be zero or more seconds.");
            if (arguments.Length is 0 or > 2 || arguments.Length == 2 && !options.IsObject()) throw new ScriptException(ThumbnailForms);
            if (arguments[0] is Jint.Native.Function.Function body)
            {
                var scene = recorder.StartThumbnail(line);
                engine.Invoke(body, scene);
                recorder.EndThumbnail(scene);
            }
            else if (arguments[0].IsString())
            {
                var scene = recorder.StartThumbnail(line);
                scene.Cover(arguments[0].AsString());
                recorder.EndThumbnail(scene);
            }
            else if (arguments.Length == 1 && arguments[0].IsObject() && Text(arguments[0], "scene", "") is { Length: > 0 } name)
                recorder.ThumbnailOf(name, Number(arguments[0], "at", 0), line);
            else
                throw new ScriptException(ThumbnailForms);
            recorder.ThumbnailVideo = video;
            return JsValue.Undefined;
        }));

        try
        {
            // The script runs as a module, thus it can import functions from other files.
            // The library of parts is inside Limelight, thus a script imports it with a name and not with a path.
            engine.Modules.Add(ImportLoader.PartsName, Resource("parts.js"));
            engine.Modules.Add(ImportLoader.MainName, script);
            engine.Modules.Import(ImportLoader.MainName);
        }
        catch (JavaScriptException e) when (hostError is not null && e.Message == hostError.Message)
        {
            var (line, origin) = Locate(e.JavaScriptStackTrace ?? "", recorder.Lines);
            var place = line > 0 ? $" The call is at line {line} of the script{(origin.Length > 0 ? $", in {origin}" : "")}." : "";
            throw new ScriptException(hostError.Message + place, hostError);
        }
        catch (JavaScriptException e)
        {
            var file = e.Location.SourceFile is { Length: > 0 } source && !source.EndsWith(ImportLoader.MainName, StringComparison.Ordinal)
                ? $" of {Path.GetFileName(source)}"
                : "";
            throw new ScriptException($"The script failed at line {MapLine(recorder.Lines, e.Location.SourceFile ?? ImportLoader.MainName, e.Location.Start.Line)}{file}: {e.Message}", e);
        }
        catch (Exception e) when (e is not ScriptException)
        {
            throw new ScriptException($"The script failed: {e.Message}", e);
        }

        return recorder.Build();
    }

    /// <summary>
    /// Finds the place of the current code in a call stack of the script engine: the line of the script, and the
    /// file and the line of the code if that code is in a file that the script imports.
    /// </summary>
    /// <summary>
    /// The line of a TypeScript file for a line of the JavaScript that Limelight made from it. A file that is
    /// JavaScript keeps its line.
    /// </summary>
    internal static int MapLine(IReadOnlyDictionary<string, int[]> lines, string file, int line)
    {
        var map = lines.FirstOrDefault(entry => file.EndsWith(entry.Key, StringComparison.Ordinal) || entry.Key.EndsWith(file, StringComparison.Ordinal)).Value;
        return map is not null && line >= 1 && line <= map.Length ? map[line - 1] : line;
    }

    /// <param name="lines">For each TypeScript file of the script, the lines of the file for the lines of its JavaScript.</param>
    internal static (int Line, string Origin) Locate(string stack, IReadOnlyDictionary<string, int[]>? lines = null)
    {
        var line = 0;
        var origin = "";
        var first = true;
        foreach (System.Text.RegularExpressions.Match frame in StackFrame().Matches(stack))
        {
            var file = frame.Groups[1].Value;
            var number = int.Parse(frame.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (lines is not null) number = MapLine(lines, file, number);
            if (file.EndsWith(ImportLoader.MainName, StringComparison.Ordinal))
            {
                line = number;
                break;
            }
            if (first && file != ImportLoader.PartsName) origin = $"{Path.GetFileName(file)}:{number}";
            first = false;
        }
        return (line, origin);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*at (?:.*\()?(.+?):(\d+):\d+\)?\s*$", System.Text.RegularExpressions.RegexOptions.Multiline)]
    private static partial System.Text.RegularExpressions.Regex StackFrame();

    /// <summary>The frames of a call stack of the script engine, from the innermost: the file and the line of each one.</summary>
    internal static System.Text.RegularExpressions.MatchCollection Frames(string stack) => StackFrame().Matches(stack);

    /// <summary>Reads a hex color. A text that is not a color is an error.</summary>
    public static SKColor Color(string text)
    {
        var digits = text.StartsWith('#') ? text[1..] : "";
        // A color with four or eight digits has a transparency value. Skia reads that value as the first digits,
        // and a web page reads it as the last digits, thus such a color gives a different color than the author expects.
        if (digits.Length is 4 or 8 && digits.All(Uri.IsHexDigit))
            throw new ScriptException($"The color \"{text}\" has a transparency value. A color has three or six hex digits, such as #ff8800. For a node that is not opaque, use the opacity option.");
        return digits.Length is 3 or 6 && SKColor.TryParse(text, out var color)
            ? color
            : throw new ScriptException($"The color \"{text}\" is not valid. Use a hex color such as #ff8800.");
    }

    /// <summary>Reads an option that is a list of two hex colors or more, for a gradient. Returns an empty list if the option is not there.</summary>
    internal static string[] Colors(JsValue? options, string name)
    {
        if (options is null || !options.IsObject() || options.AsObject().Get(name) is not { } value || !value.IsArray()) return [];
        var colors = value.AsArray().Select(item => TypeConverter.ToString(item)).ToArray();
        if (colors.Length < 2) throw new ScriptException($"The {name} needs two colors or more, for example {name}: [\"#102040\", \"#000000\"].");
        foreach (var color in colors) Color(color);
        return colors;
    }

    private const string ThumbnailForms = "thumbnail() needs a body, the path of a picture, or a scene: thumbnail(s => { ... }), thumbnail(\"cover.png\") or thumbnail({ scene: \"intro\", at: 2 }). The options can follow a body or a path: thumbnail(s => { ... }, { video: 2 }).";

    internal static double Number(JsValue? options, string name, double fallback)
    {
        if (options is null || !options.IsObject()) return fallback;
        var value = options.AsObject().Get(name);
        return value.IsNumber() ? value.AsNumber() : fallback;
    }

    internal static bool Flag(JsValue? options, string name, bool fallback)
    {
        if (options is null || !options.IsObject()) return fallback;
        var value = options.AsObject().Get(name);
        return value.IsBoolean() ? value.AsBoolean() : fallback;
    }

    internal static string Text(JsValue? options, string name, string fallback)
    {
        if (options is null || !options.IsObject()) return fallback;
        var value = options.AsObject().Get(name);
        return value.IsString() ? value.AsString() : fallback;
    }
}

/// <summary>
/// Loads the files that a script imports, with paths relative to the file that has the import. It records each file,
/// thus the preview can run the script again when one of them changes.
/// </summary>
internal sealed class ImportLoader(string baseDirectory, ICollection<string>? imports, Dictionary<string, int[]>? lines = null) : IModuleLoader
{
    /// <summary>The module name of the script itself.</summary>
    public const string MainName = "limelight-script";

    /// <summary>The module name of the library of parts.</summary>
    public const string PartsName = "limelight/parts";

    private readonly DefaultModuleLoader _files = new(baseDirectory, restrictToBasePath: false);

    public ResolvedSpecifier Resolve(string? referencingModuleLocation, ModuleRequest moduleRequest)
    {
        // An import in TypeScript frequently has no extension. The file with the extension .ts or .js is then the file.
        var specifier = moduleRequest.Specifier;
        if ((specifier.StartsWith("./", StringComparison.Ordinal) || specifier.StartsWith("../", StringComparison.Ordinal)) && Path.GetExtension(specifier).Length == 0)
            foreach (var extension in (string[])[".ts", ".js"])
            {
                var resolved = _files.Resolve(referencingModuleLocation, new ModuleRequest(specifier + extension, moduleRequest.Attributes));
                if (resolved.Uri is { IsFile: true } uri && File.Exists(uri.LocalPath)) return resolved;
            }
        return _files.Resolve(referencingModuleLocation, moduleRequest);
    }

    public Module LoadModule(Engine engine, ResolvedSpecifier resolved)
    {
        if (resolved.Uri is { IsFile: true } uri)
        {
            if (!File.Exists(uri.LocalPath))
                throw new ScriptException($"The script imports \"{resolved.ModuleRequest.Specifier}\", but the file {uri.LocalPath} does not exist.");
            imports?.Add(uri.LocalPath);
            if (TypeScript.IsTypeScript(uri.LocalPath))
            {
                var (code, map) = TypeScript.ToJavaScript(File.ReadAllText(uri.LocalPath));
                if (lines is not null) lines[uri.LocalPath] = map;
                return ModuleFactory.BuildSourceTextModule(engine, resolved, code);
            }
        }
        return _files.LoadModule(engine, resolved);
    }
}

internal sealed class Recorder(string baseDirectory, (int Width, int Height)? size = null, string? language = null, string? speech = null)
{
    /// <summary>The languages of the presentation. The first one is the language of a run with no language.</summary>
    public List<string> Languages { get; } = [];

    /// <summary>The language of this run, or an empty text if the presentation has no languages.</summary>
    public string Language => language ?? Languages.FirstOrDefault() ?? "";

    /// <summary>The texts of the script that have no text in the language of this run, each with its line.</summary>
    public List<(int Line, string Text)> Untranslated { get; } = [];

    /// <summary>
    /// Gives the text of the language of this run from an object with one text for each language. A text that is
    /// not such an object stays as it is. If the object has no text in the language, the result is the text of the
    /// first language, and the review tells about it.
    /// </summary>
    public string Translate(JsValue texts)
    {
        if (!texts.IsObject()) return TypeConverter.ToString(texts);
        var all = texts.AsObject().GetOwnProperties().Where(p => p.Value.Value.IsString()).ToDictionary(p => p.Key.ToString(), p => p.Value.Value.AsString());
        if (all.Count == 0) throw new ScriptException("tr() needs an object with a text for each language, for example { en: \"Hello\", de: \"Hallo\" }.");
        if (all.TryGetValue(Language, out var text)) return text;
        var first = Languages.Where(all.ContainsKey).Select(l => all[l]).FirstOrDefault() ?? all.Values.First();
        if (Language.Length > 0) Untranslated.Add((Location().Line, first));
        return first;
    }

    private readonly List<Scene> _scenes = [];
    /// <summary>The script engine, which makes the objects that a function of the script API returns.</summary>
    public Engine Engine { get; set; } = null!;

    /// <summary>For each TypeScript file of the script, the lines of the file for the lines of its JavaScript.</summary>
    public Dictionary<string, int[]> Lines { get; } = [];

    /// <summary>The limit of the time that the script runs.</summary>
    public ScriptTimeLimit TimeLimit { get; } = new(TimeSpan.FromSeconds(10));

    private readonly List<Mark> _marks = [];
    private readonly List<AudioClip> _audio = [];
    private readonly List<Caption> _captions = [];
    private readonly List<Note> _notes = [];
    private int _width = size?.Width ?? 1920, _height = size?.Height ?? 1080, _fps = 30;
    private double _perspective, _fadeIn, _fadeOut, _motionBlur;
    /// <summary>The volume of an audio clip while a sentence of a say call sounds, as a part of its volume.</summary>
    public double Duck { get; private set; } = 0.35;

    /// <summary>The loudness of the MP4 in LUFS, or zero for no change of the loudness.</summary>
    public double Loudness { get; private set; }

    /// <summary>The variables of the state of a live presentation, with their start values.</summary>
    public Dictionary<string, double> State { get; } = [];

    /// <summary>Reads an object of variable names and numbers as changes of the state.</summary>
    public IReadOnlyList<StateChange> Changes(JsValue? values, bool add, string function)
    {
        if (values is null || !values.IsObject()) throw new ScriptException($"{function} needs an object of variables and numbers, for example {{ score: 1 }}.");
        var changes = new List<StateChange>();
        foreach (var (key, value) in values.AsObject().GetOwnProperties())
        {
            Declared(key.ToString(), function);
            changes.Add(new StateChange(key.ToString(), add, value.Value.IsNumber() ? value.Value.AsNumber() : throw new ScriptException($"{function} needs a number for the variable \"{key}\".")));
        }
        return changes;
    }

    /// <summary>Makes sure that the presentation has a state variable with a name.</summary>
    public void Declared(string name, string function)
    {
        if (!State.ContainsKey(name))
            throw new ScriptException($"{function} uses the state variable \"{name}\", which the presentation does not have. Give it a start value: presentation({{ state: {{ {name}: 0 }} }}).{(State.Count > 0 ? $" The variables are {string.Join(", ", State.Keys)}." : "")}");
    }

    // The time that the presenter plans for the full talk, in seconds, or zero.
    private double _talkTime;
    private string _transition = "";
    private double _transitionTime = 0.6, _moveTime = 0.6;
    // The transition that the scene before the current one asked for, to the current scene.
    private (string Name, double Time) _pending = ("", 0);
    private string _background = "#000000";
    private string[] _backgroundGradient = [];
    private double _backgroundAngle = 90;
    private double _cursor;

    public void Configure(JsValue options)
    {
        _width = (int)ScriptHost.Number(options, "width", _width);
        _height = (int)ScriptHost.Number(options, "height", _height);
        _fps = (int)ScriptHost.Number(options, "fps", _fps);
        _backgroundGradient = ScriptHost.Colors(options, "background");
        _background = _backgroundGradient.Length > 0 ? _backgroundGradient[0] : ScriptHost.Text(options, "background", _background);
        ScriptHost.Color(_background);
        _backgroundAngle = ScriptHost.Number(options, "backgroundAngle", 90);
        _perspective = ScriptHost.Number(options, "perspective", _perspective);
        // The value true is the shutter of a film camera, which is open for half of the time of a frame.
        if (options.IsObject() && options.AsObject().Get("motionBlur") is { } blur && !blur.IsUndefined())
            _motionBlur = blur.IsBoolean() ? (blur.AsBoolean() ? 0.5 : 0) : TypeConverter.ToNumber(blur);
        if (_motionBlur is < 0 or > 1 || double.IsNaN(_motionBlur)) throw new ScriptException("The motionBlur of a presentation is true, false, or a number from 0 to 1.");
        // A speech engine from the command line replaces the speech engine of the script.
        Speech = new SpeechSettings(
            speech ?? ScriptHost.Text(options, "speech", Speech.Engine),
            VoicePath(ScriptHost.Text(options, "voice", Speech.Voice)),
            ScriptHost.Number(options, "speechRate", Speech.Rate),
            Path.GetFullPath(ScriptHost.Text(options, "recordings", Speech.Folder.Length > 0 ? Speech.Folder : "voice"), baseDirectory));
        _fadeIn = ScriptHost.Number(options, "fadeIn", _fadeIn);
        _fadeOut = ScriptHost.Number(options, "fadeOut", _fadeOut);
        if (_fadeIn < 0 || _fadeOut < 0) throw new ScriptException("The fadeIn and the fadeOut must be zero or more.");
        _talkTime = ScriptHost.Number(options, "talkTime", _talkTime);
        if (_talkTime < 0) throw new ScriptException("The talkTime must be zero or more seconds.");
        if (options.IsObject() && options.AsObject().Get("languages") is { } languages && languages.IsArray())
        {
            Languages.Clear();
            Languages.AddRange(languages.AsArray().Select(l => TypeConverter.ToString(l)));
        }
        if (language is not null && Languages.Count > 0 && !Languages.Contains(language))
            throw new ScriptException($"The presentation has no language \"{language}\". Its languages are {string.Join(", ", Languages)}.");
        // Each language can have its own voice.
        if (options.IsObject() && options.AsObject().Get("voices") is { } voices && voices.IsObject() && voices.AsObject().Get(Language).IsString())
            Speech = Speech with { Voice = VoicePath(voices.AsObject().Get(Language).AsString()) };
        if (options.IsObject() && options.AsObject().Get("state") is { } state && state.IsObject())
            foreach (var (key, value) in state.AsObject().GetOwnProperties())
                State[key.ToString()] = value.Value.IsNumber() ? value.Value.AsNumber() : throw new ScriptException($"The state variable \"{key}\" needs a number as its start value.");
        Duck = ScriptHost.Number(options, "duck", Duck);
        Loudness = ScriptHost.Number(options, "loudness", Loudness);
        if (Duck is < 0 or > 1) throw new ScriptException("The duck value must be from 0 to 1.");
        if (Loudness is > 0 or < -70) throw new ScriptException("The loudness is in LUFS, which is a negative number such as -16.");
        _transition = Transition(options, _transition);
        _transitionTime = ScriptHost.Number(options, "transitionTime", _transitionTime);
        _moveTime = ScriptHost.Number(options, "moveTime", _moveTime);
        if (_transitionTime <= 0 || _moveTime <= 0) throw new ScriptException("The transitionTime and the moveTime must be more than zero.");
        // A size from the command line replaces the size of the script.
        if (size is { } wanted) (_width, _height) = wanted;
        if (_perspective < 0) throw new ScriptException("The perspective must be zero or more.");
        if (_width <= 0 || _height <= 0 || _fps <= 0)
            throw new ScriptException("The width, the height, and the fps must be more than zero.");
        if (_width % 2 != 0 || _height % 2 != 0)
            throw new ScriptException("The width and the height must be even numbers.");
    }

    public int Fps => _fps;

    public int Width => _width;

    public int Height => _height;

    /// <summary>The speech settings from the presentation call.</summary>
    public SpeechSettings Speech { get; private set; } = new(speech ?? "auto", Folder: Path.Combine(baseDirectory, "voice"));

    /// <summary>The sentences of the say calls, in the sequence of the script.</summary>
    public List<string> Sentences { get; } = [];

    /// <summary>
    /// A voice that is a path becomes a full path, relative to the script. Such a voice is a folder with a Piper
    /// voice that the author made. A voice that is a name does not change.
    /// </summary>
    public string VoicePath(string voice) =>
        voice.Contains('/') || voice.Contains('\\') || voice.StartsWith('.') ? Path.GetFullPath(voice, baseDirectory) : voice;

    /// <summary>
    /// The full path of an asset. A path in a file that the script imports is relative to that file, thus a
    /// package finds its own pictures. If no file is there, and for the script, the path is relative to the script.
    /// </summary>
    public string AssetPath(string path)
    {
        if (ModuleFolder() is { } folder && Path.GetFullPath(path, folder) is var own && File.Exists(own)) return own;
        var full = Path.GetFullPath(path, baseDirectory);
        return File.Exists(full) ? full : throw new ScriptException($"The asset \"{path}\" does not exist. Limelight looked for {full}.");
    }

    /// <summary>The folder of the imported file whose code runs now, or null if the code of the script runs.</summary>
    private string? ModuleFolder()
    {
        if (Engine is null) return null;
        foreach (System.Text.RegularExpressions.Match frame in ScriptHost.Frames(Engine.Advanced.StackTrace))
        {
            var file = frame.Groups[1].Value;
            if (file.EndsWith(ImportLoader.MainName, StringComparison.Ordinal)) return null;
            if (file == ImportLoader.PartsName) continue;
            if (Uri.TryCreate(file, UriKind.Absolute, out var uri) && uri.IsFile) file = uri.LocalPath;
            if (File.Exists(file)) return Path.GetDirectoryName(file);
        }
        return null;
    }

    /// <summary>A timeline with the size and the perspective of the presentation and no scene, for the geometry of a node.</summary>
    public Timeline Frame() => new(_width, _height, _fps, _background, [], []) { Perspective = _perspective };

    /// <summary>Reads the transition option. The value "none" gives no transition.</summary>
    private static string Transition(JsValue? options, string fallback)
    {
        var name = ScriptHost.Text(options, "transition", fallback);
        if (name == "none") return "";
        // A transition that is shader code must compile, thus a fault in it shows when the script runs.
        if (ShaderTransitions.IsCode(name))
        {
            ShaderTransitions.Compile(name);
            return name;
        }
        return name.Length == 0 || Scene.Transitions.Contains(name) || ShaderTransitions.Names.Contains(name)
            ? name
            : throw new ScriptException($"The transition \"{name}\" does not exist. Use none, {string.Join(", ", Scene.Transitions.Concat(ShaderTransitions.Names))}, or the code of a shader.");
    }

    public SceneRecorder StartScene(string name, JsValue? options, int line)
    {
        double fadeIn = ScriptHost.Number(options, "fadeIn", _fadeIn), fadeOut = ScriptHost.Number(options, "fadeOut", _fadeOut);
        if (fadeIn < 0 || fadeOut < 0) throw new ScriptException("The fadeIn and the fadeOut of a scene must be zero or more.");
        double transitionTime = ScriptHost.Number(options, "transitionTime", _transitionTime), moveTime = ScriptHost.Number(options, "moveTime", _moveTime);
        if (transitionTime <= 0 || moveTime <= 0) throw new ScriptException("The transitionTime and the moveTime of a scene must be more than zero.");
        var leave = Transition(options, _transition);
        // A transition shows the two scenes at the same time, thus the scenes do not also fade to the background.
        var arrive = _scenes.Count > 0 ? _pending : ("", 0);
        if (arrive.Name.Length > 0) fadeIn = 0;
        if (leave.Length > 0) fadeOut = 0;
        var camera = new Node { Kind = NodeKind.Group, Width = _width, Height = _height };
        camera.Tracks[Node.X] = new Track(_width / 2.0);
        camera.Tracks[Node.Y] = new Track(_height / 2.0);
        return new SceneRecorder(this, name, _cursor, camera)
        {
            FadeIn = fadeIn, FadeOut = fadeOut, ScriptLine = line, MoveTime = moveTime,
            Arrive = arrive, Leave = (leave, leave.Length > 0 ? transitionTime : 0),
            Title = ScriptHost.Text(options, "title", "").Trim(),
            Effect = Effects.Read(ScriptHost.Text(options, "effect", "")),
            Target = ScriptHost.Number(options, "target", 0) is var target and >= 0 ? target : throw new ScriptException("The target of a scene must be zero or more seconds."),
        };
    }

    private Scene? _thumbnail;
    private double _thumbnailAt;
    private int _thumbnailLine;
    private string _thumbnailScene = "";
    private (int Marks, int Audio) _beforeThumbnail;

    /// <summary>The seconds for which the MP4 shows the thumbnail before the first scene.</summary>
    public double ThumbnailVideo { get; set; }

    /// <summary>
    /// Records the body of an embed node as a scene of its own, with its own time from zero, and returns a timeline
    /// with that one scene. A mark and an audio clip of the body do not go into the presentation.
    /// </summary>
    public Timeline RecordInner(Jint.Native.Function.Function body, int line, string background)
    {
        var before = (Marks: _marks.Count, Audio: _audio.Count);
        var camera = new Node { Kind = NodeKind.Group, Width = _width, Height = _height };
        camera.Tracks[Node.X] = new Track(_width / 2.0);
        camera.Tracks[Node.Y] = new Track(_height / 2.0);
        var scene = new SceneRecorder(this, "embed", 0, camera) { ScriptLine = line, MoveTime = _moveTime };
        Engine.Invoke(body, scene);
        scene.FinishBackground();
        _marks.RemoveRange(before.Marks, _marks.Count - before.Marks);
        _audio.RemoveRange(before.Audio, _audio.Count - before.Audio);
        // A scene with no duration has one frame.
        var end = Math.Max(scene.Cursor, 1.0 / _fps);
        return new Timeline(_width, _height, _fps, background.Length > 0 ? background : "#000000", [new Scene("embed", 0, end, scene.Nodes) { Camera = scene.CameraNode, Line = line }], [])
        {
            Perspective = _perspective, Clear = background.Length == 0, State = new Dictionary<string, double>(State),
        };
    }

    /// <summary>
    /// Starts the record of the thumbnail. The thumbnail has the functions of a scene, but it has its own time,
    /// which starts at zero, and it is not a scene of the presentation.
    /// </summary>
    public SceneRecorder StartThumbnail(int line)
    {
        _beforeThumbnail = (_marks.Count, _audio.Count);
        var camera = new Node { Kind = NodeKind.Group, Width = _width, Height = _height };
        camera.Tracks[Node.X] = new Track(_width / 2.0);
        camera.Tracks[Node.Y] = new Track(_height / 2.0);
        return new SceneRecorder(this, "thumbnail", 0, camera) { ScriptLine = line, MoveTime = _moveTime };
    }

    /// <summary>Keeps the thumbnail. Its picture is the state at the end of its body.</summary>
    public void EndThumbnail(SceneRecorder scene)
    {
        // A mark and an audio clip have no effect in one picture, thus the presentation does not get them.
        _marks.RemoveRange(_beforeThumbnail.Marks, _marks.Count - _beforeThumbnail.Marks);
        _audio.RemoveRange(_beforeThumbnail.Audio, _audio.Count - _beforeThumbnail.Audio);
        // The scene continues after the time of the picture, thus that time is in the scene.
        _thumbnail = new Scene(scene.Name, 0, scene.Cursor + 1, scene.Nodes) { Camera = scene.CameraNode, Line = scene.ScriptLine };
        (_thumbnailAt, _thumbnailLine, _thumbnailScene) = (scene.Cursor, scene.ScriptLine, "");
    }

    /// <summary>Makes a frame of a scene the thumbnail. The script can make the scene after this call.</summary>
    public void ThumbnailOf(string scene, double at, int line)
    {
        if (at < 0) throw new ScriptException("The time of a thumbnail in its scene must be zero or more seconds.");
        (_thumbnail, _thumbnailScene, _thumbnailAt, _thumbnailLine) = (null, scene, at, line);
    }

    private Thumbnail? Thumbnail()
    {
        if (_thumbnail is not null)
            return new Thumbnail(new Timeline(_width, _height, _fps, _background, [_thumbnail], [])
            {
                BackgroundGradient = _backgroundGradient, BackgroundAngle = _backgroundAngle, Perspective = _perspective, State = new Dictionary<string, double>(State),
            }, _thumbnailAt, Line: _thumbnailLine, Video: ThumbnailVideo);
        if (_thumbnailScene.Length == 0) return null;
        var scene = _scenes.FirstOrDefault(s => s.Name == _thumbnailScene)
            ?? throw new ScriptException($"The scene \"{_thumbnailScene}\" of the thumbnail does not exist. The scenes are {string.Join(", ", _scenes.Select(s => s.Name))}.");
        // The last frame of the scene is the limit, thus the picture is always a frame of that scene.
        return new Thumbnail(null, Math.Min(scene.Start + _thumbnailAt, Math.Max(scene.Start, scene.End - 1.0 / _fps)), Line: _thumbnailLine, Video: ThumbnailVideo);
    }

    public void EndScene(SceneRecorder scene)
    {
        scene.FinishBackground();
        // The fade out adds its duration to the scene, thus it does not cover the last part of the content. A jump
        // mark at the end of the content moves to the end of the fade, thus the fade shows before the jump.
        var end = Math.Round(scene.Cursor + scene.FadeOut, 6);
        // A state mark that the script made after such a jump moves with it, thus the marks keep the sequence of the script.
        var moved = false;
        for (var i = 0; i < _marks.Count; i++)
            if (_marks[i] is { Kind: MarkKind.Jump } jump && jump.Time == scene.Cursor && jump.Time > scene.Start)
                (_marks[i], moved) = (jump with { Time = end }, true);
            else if (moved && _marks[i] is { Kind: MarkKind.State } state && state.Time == scene.Cursor)
                _marks[i] = state with { Time = end, AtEnd = true };
        if (_scenes.Count > 0) MoveSharedNodes(_scenes[^1], scene);
        _scenes.Add(new Scene(scene.Name, scene.Start, end, scene.Nodes)
        {
            FadeIn = scene.FadeIn, FadeOut = scene.FadeOut, Camera = scene.CameraNode, Line = scene.ScriptLine,
            Transition = scene.Arrive.Name, TransitionTime = scene.Arrive.Time, Title = scene.Title, Target = scene.Target,
            Effect = scene.Effect,
        });
        _pending = scene.Leave;
        _cursor = end;
        // A caption with no duration stops at the end of its scene.
        _captions.AddRange(scene.Captions.Select(c => double.IsPositiveInfinity(c.End) ? c with { End = end } : c));
        // A note shows until the subsequent note of its scene or the end of the scene. A note with no text only stops the note before it.
        for (var i = 0; i < scene.Notes.Count; i++)
            if (scene.Notes[i].Text.Length > 0)
                _notes.Add(scene.Notes[i] with { End = i + 1 < scene.Notes.Count ? scene.Notes[i + 1].Start : end });
        // A video node is on the screen only in its scene, thus its audio stops at the end of the scene.
        _audio.AddRange(scene.NodeAudio.Select(clip => Limit(clip, end)));
    }

    /// <summary>The place in the script of the code that runs now.</summary>
    public (int Line, string Origin) Location() => ScriptHost.Locate(Engine.Advanced.StackTrace, Lines);

    /// <summary>
    /// Makes each node that shares its name with a node of the scene before it move from the place of that node.
    /// The node starts with the position, the size and the color of the other node, and it gets its own values in
    /// the move time. A node that the script made after the start of its scene does not move.
    /// </summary>
    private void MoveSharedNodes(Scene before, SceneRecorder scene)
    {
        // The values of the other node are its values after its last animation.
        var last = before.End;
        double from = scene.Start, to = scene.Start + scene.MoveTime;
        foreach (var node in scene.Nodes.Where(n => n.Id.Length > 0 && n.Start == scene.Start))
        {
            if (before.Nodes.LastOrDefault(n => n.Id == node.Id && n.Kind == node.Kind) is not { } other) continue;
            SkiaSharp.SKRect old = SceneBox(other, before.Nodes, last), box = SceneBox(node, scene.Nodes, from);
            Move(Node.X, node.Value(Node.X, from) + old.MidX - box.MidX);
            Move(Node.Y, node.Value(Node.Y, from) + old.MidY - box.MidY);
            if (old.Height > 1 && box.Height > 1) Move(Node.Scale, node.Value(Node.Scale, from) * old.Height / box.Height);
            foreach (var color in (string[])[Node.FillRed, Node.FillGreen, Node.FillBlue])
                if (node.Tracks.ContainsKey(color) && other.Tracks.ContainsKey(color)) Move(color, other.Value(color, last));

            void Move(string track, double start)
            {
                var own = node.Value(track, from);
                if (Math.Abs(start - own) > 1e-6) node.Tracks[track].Add(new Segment(from, to, start, own, "easeInOutCubic"));
            }
        }
    }

    /// <summary>The box of a node in the space of its scene at a time.</summary>
    private static SkiaSharp.SKRect SceneBox(Node node, IReadOnlyList<Node> all, double time)
    {
        // The layout gives the box at the first position of the node, with no scale.
        var box = Layout.Box(node, all, time);
        box.Offset((float)(node.Value(Node.X, time) - node.Tracks[Node.X].Initial), (float)(node.Value(Node.Y, time) - node.Tracks[Node.Y].Initial));
        var scale = (float)node.Value(Node.Scale, time);
        box = SkiaSharp.SKRect.Create(box.MidX - box.Width * scale / 2, box.MidY - box.Height * scale / 2, box.Width * scale, box.Height * scale);
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
            box.Offset((float)parent.Value(Node.X, time), (float)parent.Value(Node.Y, time));
        return box;
    }

    public void AddMark(Mark mark) => _marks.Add(mark);

    private readonly List<Question> _questions = [];

    /// <summary>True after the script told that more scenes come after its last scene.</summary>
    public bool More { get; set; }

    /// <summary>Adds a question to the viewer. Each question has its own name.</summary>
    public void AddQuestion(Question question)
    {
        if (_questions.Any(q => q.Name == question.Name))
            throw new ScriptException($"The presentation has two questions with the name \"{question.Name}\". Give each question its own name.");
        _questions.Add(question);
    }

    private readonly List<WaitLoop> _waits = [];

    /// <summary>The times of the hold marks and the choice marks from a time to a time, in their sequence.</summary>
    public double[] WaitMarks(double from, double to) =>
        [.. _marks.Where(m => m.Kind is MarkKind.Hold or MarkKind.Choice && m.Time >= from - 1e-6 && m.Time <= to + 1e-6).Select(m => m.Time).Distinct().Order()];

    /// <summary>Makes the loop for the wait at a mark and returns it. A mark has one loop.</summary>
    public WaitLoop AddWait(double mark, double length)
    {
        if (_waits.FirstOrDefault(wait => Math.Abs(wait.Mark - mark) < 1e-6) is { } made) return made;
        var loop = new WaitLoop(mark, WaitLoop.FirstBase + _waits.Count * WaitLoop.Space, length);
        _waits.Add(loop);
        return loop;
    }

    /// <summary>The number of marks that the script made until now.</summary>
    public int MarkCount => _marks.Count;

    /// <summary>True if the script made a hold mark or a choice mark at a time.</summary>
    public bool WaitsAt(double time) => _marks.Any(m => m.Kind is MarkKind.Hold or MarkKind.Choice && m.Time == time);

    public void AddAudio(AudioClip clip) => _audio.Add(clip);

    public Timeline Build()
    {
        var names = _scenes.Select(s => s.Name).ToHashSet();
        foreach (var target in _marks.SelectMany(m => (m.Choices?.Values ?? []).Append(m.Target)).OfType<string>())
            if (!names.Contains(target))
                throw new ScriptException($"The scene \"{target}\" does not exist. The scenes are {string.Join(", ", names)}.");
        ShareTalkTime();
        return Timeline();
    }

    /// <summary>
    /// Gives each scene with no target an equal part of the talk time that the scenes with a target do not use.
    /// </summary>
    private void ShareTalkTime()
    {
        var open = _scenes.Count(s => s.Target == 0);
        var rest = _talkTime - _scenes.Sum(s => s.Target);
        if (_talkTime <= 0 || open == 0 || rest <= 0) return;
        for (var i = 0; i < _scenes.Count; i++)
            if (_scenes[i].Target == 0) _scenes[i] = _scenes[i] with { Target = Math.Round(rest / open, 1) };
    }

    private Timeline Timeline() => new(_width, _height, _fps, _background, _scenes, _marks)
    {
        Audio = [.. _audio.Select(clip => Limit(clip, _cursor)).Where(clip => clip.Duration > 0).OrderBy(clip => clip.Time)],
        Captions = Captions(),
        Notes = [.. _notes.Where(n => n.End > n.Start)],
        Questions = [.. _questions],
        More = More,
        BackgroundGradient = _backgroundGradient,
        BackgroundAngle = _backgroundAngle,
        Perspective = _perspective,
        Waits = [.. _waits],
        MotionBlur = _motionBlur,
        Thumbnail = Thumbnail(),
        Loudness = Loudness,
        State = new Dictionary<string, double>(State),
        Sentences = [.. Sentences],
        Language = Language,
        Languages = [.. Languages],
        Untranslated = [.. Untranslated],
        Recordings = Speech.Folder,
    };

    /// <summary>Makes sure that only one caption shows at a time: a caption stops where the subsequent caption starts.</summary>
    private Caption[] Captions()
    {
        var sorted = _captions.OrderBy(c => c.Start).ToArray();
        for (var i = 0; i < sorted.Length; i++)
        {
            var end = Math.Min(sorted[i].End, i + 1 < sorted.Length ? sorted[i + 1].Start : _cursor);
            sorted[i] = sorted[i] with { End = Math.Round(end, 6) };
        }
        return [.. sorted.Where(c => c.Text.Length > 0 && c.End > c.Start)];
    }

    private static AudioClip Limit(AudioClip clip, double end) =>
        clip with { Duration = Math.Round(Math.Min(clip.Duration, end - clip.Time), 6) };
}

/// <summary>The object that a script gets for one scene. Each call adds to the timeline at the cursor.</summary>
public sealed class SceneRecorder
{
    private readonly Recorder _recorder;

    internal SceneRecorder(Recorder recorder, string name, double start, Node camera)
    {
        _recorder = recorder;
        Name = name;
        Start = start;
        Cursor = start;
        CameraNode = camera;
        Camera = new CameraHandle(camera, this, recorder.Engine);
    }

    internal Node CameraNode { get; }

    /// <summary>
    /// The camera of the scene. An animation of its x and y moves the view across the scene, and an animation of
    /// its zoom makes the scene larger around the point that the camera looks at.
    /// </summary>
    public CameraHandle Camera { get; }

    internal string Name { get; }
    internal double Start { get; }
    internal double Cursor { get; private set; }
    internal double FadeIn { get; init; }
    internal double FadeOut { get; init; }
    internal int ScriptLine { get; init; }
    internal double MoveTime { get; init; }
    internal string Title { get; init; } = "";
    internal string Effect { get; init; } = "";
    internal double Target { get; init; }
    /// <summary>The transition from the scene before this one, and the transition to the scene after this one.</summary>
    internal (string Name, double Time) Arrive { get; init; }
    internal (string Name, double Time) Leave { get; init; }
    internal List<Node> Nodes { get; } = [];
    internal List<AudioClip> NodeAudio { get; } = [];
    internal List<Caption> Captions { get; } = [];
    internal List<Note> Notes { get; } = [];

    public NodeHandle Text(string text, JsValue? options = null) => Text(null, text, options);

    public NodeHandle Rect(JsValue? options = null) => Rect(null, options);

    /// <summary>Adds a picture that covers the frame: it has the width or the height of the frame, and its other side is larger.</summary>
    internal void Cover(string path)
    {
        var options = new JsObject(_recorder.Engine);
        options.Set("x", Width / 2.0);
        options.Set("y", Height / 2.0);
        var node = Image(path, options).Node;
        var scale = Math.Max(Width / node.Width, Height / node.Height);
        node.Tracks[Limelight.Core.Node.WidthTrack] = new Track(node.Width * scale);
        node.Tracks[Limelight.Core.Node.HeightTrack] = new Track(node.Height * scale);
    }

    /// <summary>
    /// Adds a group. A group draws nothing. Its nodes have a position and a rotation relative to the group, and the
    /// group draws them from the farthest to the nearest.
    /// </summary>
    public GroupHandle Group(JsValue? options = null) => Group(null, options);

    /// <summary>The width of the frame in pixels.</summary>
    public int Width => _recorder.Width;

    /// <summary>The height of the frame in pixels.</summary>
    public int Height => _recorder.Height;

    /// <summary>Adds a row: a group that puts its nodes side by side, from the left to the right.</summary>
    public GroupHandle Row(JsValue? options = null, JsValue? body = null) => Container("row", null, options, body);

    /// <summary>Adds a column: a group that puts its nodes one below the other.</summary>
    public GroupHandle Column(JsValue? options = null, JsValue? body = null) => Container("column", null, options, body);

    /// <summary>Adds a grid: a group that puts its nodes in rows of a given number of columns.</summary>
    public GroupHandle Grid(JsValue? options = null, JsValue? body = null) => Container("grid", null, options, body);

    /// <summary>
    /// Makes a layout container. The body gets the container and adds nodes to it. When the body ends, each node
    /// of the container gets its position, and the container gets its size.
    /// </summary>
    internal GroupHandle Container(string kind, Node? parent, JsValue? options, JsValue? body)
    {
        if (body is not Function)
            throw new ScriptException($"{kind}() needs a body that adds the nodes, for example s.{kind}({{ gap: 20 }}, c => {{ c.text(\"One\"); c.text(\"Two\"); }}).");
        string Choice(string name, string fallback, params string[] values) => ScriptHost.Text(options, name, fallback) is var value && values.Contains(value)
            ? value
            : throw new ScriptException($"The {name} \"{ScriptHost.Text(options, name, fallback)}\" is not valid. Use {string.Join(", ", values)}.");
        var layout = new LayoutOptions(kind,
            ScriptHost.Number(options, "gap", 0), ScriptHost.Number(options, "padding", 0),
            Choice("align", "center", "start", "center", "end"), Choice("justify", "start", "start", "center", "end", "between"),
            ScriptHost.Number(options, "width", 0), ScriptHost.Number(options, "height", 0), (int)ScriptHost.Number(options, "columns", 2));
        if (layout.Gap < 0 || layout.Padding < 0 || layout.Columns < 1)
            throw new ScriptException($"The gap and the padding of {kind}() must be zero or more, and the columns must be 1 or more.");

        var handle = Group(parent, options);
        var back = options is not null && options.IsObject() && options.AsObject().Get("background") is { } look && look.IsObject()
            ? Add(NodeKind.Rect, "", look, parent: handle.Node).Node
            : null;
        _recorder.Engine.Invoke(body, handle);
        var children = Nodes.Where(n => n.Parent == handle.Node && n != back).ToArray();
        Layout.Apply(handle.Node, children, back, Nodes, layout, Cursor);
        return handle;
    }

    internal NodeHandle Text(Node? parent, string text, JsValue? options) => Add(NodeKind.Text, text, options, parent: parent);

    /// <summary>
    /// Adds a text as a group of parts: one text node for each letter, each word or each line. The parts are at the
    /// places that the letters of one text node have, thus the picture is the same, and each part has its own animation.
    /// </summary>
    public PartsHandle Split(string text, JsValue? options = null) => Split(null, text, options);

    private static readonly string[] PartOptions = ["size", "fill", "bold", "font", "mono", "shadow", "gradient", "gradientAngle", "radial"];
    private static readonly string[] TextOnlyOptions = [.. PartOptions, "by", "align", "width", "lineHeight", "spans"];

    internal PartsHandle Split(Node? parent, string text, JsValue? options)
    {
        var by = ScriptHost.Text(options, "by", "letter");
        if (by is not ("letter" or "word" or "line")) throw new ScriptException($"The \"by\" option of split() is \"{by}\". Use letter, word or line.");
        var align = ScriptHost.Text(options, "align", "center");
        if (align is not ("left" or "center" or "right")) throw new ScriptException($"The align option of split() is \"{align}\". Use left, center or right.");
        double size = ScriptHost.Number(options, "size", 48), lineHeight = ScriptHost.Number(options, "lineHeight", 1.25), wrap = ScriptHost.Number(options, "width", 0);

        // The group has the options of a node, and each part has the options of a text.
        var place = new JsObject(_recorder.Engine);
        var look = new JsObject(_recorder.Engine);
        if (options is not null && options.IsObject())
            foreach (var (key, value) in options.AsObject().GetOwnProperties())
                if (PartOptions.Contains(key.ToString())) look.Set(key, value.Value);
                else if (!TextOnlyOptions.Contains(key.ToString())) place.Set(key, value.Value);
        var group = Add(NodeKind.Group, text, place, parent: parent).Node;

        using var font = Fonts.For(new Node
        {
            Kind = NodeKind.Text, Size = size, Bold = ScriptHost.Flag(options, "bold", false), Mono = ScriptHost.Flag(options, "mono", false),
            Font = ScriptHost.Text(options, "font", "") is { Length: > 0 } file ? _recorder.AssetPath(file) : "",
        });
        var lines = text.Replace("\r\n", "\n").Split('\n').SelectMany(line => Wrap(line, wrap, font)).ToArray();
        var parts = new List<NodeHandle>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var width = font.MeasureText(line);
            var left = align switch { "left" => 0, "right" => -width, _ => -width / 2 };
            var y = (i - (lines.Length - 1) / 2.0) * size * lineHeight;
            foreach (var (start, length) in Pieces(line, by))
            {
                // The place of a part comes from the width of the text before it, thus the parts keep the spaces
                // between the letters that the typeface gives.
                var before = font.MeasureText(line[..start]);
                var own = font.MeasureText(line.Substring(start, length));
                var settings = new JsObject(_recorder.Engine);
                foreach (var (key, value) in look.GetOwnProperties()) settings.Set(key, value.Value);
                settings.Set("x", left + before + own / 2);
                settings.Set("y", y);
                var part = Add(NodeKind.Text, line.Substring(start, length), settings, parent: group);
                part.Node.Part = true;
                parts.Add(part);
            }
        }
        return new PartsHandle(this, group, _recorder.Engine, parts);
    }

    /// <summary>The lines of one line of text that is not wider than a width. A width of zero gives the line as it is.</summary>
    private static IEnumerable<string> Wrap(string line, double width, SKFont font)
    {
        if (width <= 0 || font.MeasureText(line) <= width) return [line];
        var lines = new List<string>();
        var current = "";
        foreach (var word in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var longer = current.Length == 0 ? word : current + " " + word;
            if (current.Length > 0 && font.MeasureText(longer) > width)
            {
                lines.Add(current);
                current = word;
            }
            else current = longer;
        }
        if (current.Length > 0) lines.Add(current);
        return lines;
    }

    /// <summary>The start and the length of each part of a line: the line, each word, or each letter that is not a space.</summary>
    private static IEnumerable<(int Start, int Length)> Pieces(string line, string by)
    {
        if (by == "line")
        {
            if (line.Trim().Length > 0) yield return (0, line.Length);
            yield break;
        }
        if (by == "word")
        {
            for (var i = 0; i < line.Length;)
            {
                while (i < line.Length && line[i] == ' ') i++;
                var start = i;
                while (i < line.Length && line[i] != ' ') i++;
                if (i > start) yield return (start, i - start);
            }
            yield break;
        }
        // A letter can be more than one character, such as a letter with a mark or an emoji.
        var letters = System.Globalization.StringInfo.ParseCombiningCharacters(line);
        for (var i = 0; i < letters.Length; i++)
        {
            var length = (i + 1 < letters.Length ? letters[i + 1] : line.Length) - letters[i];
            if (!string.IsNullOrWhiteSpace(line.Substring(letters[i], length))) yield return (letters[i], length);
        }
    }

    /// <summary>
    /// Adds code that changes from one version to the next. Each line is its own node, thus a line that is in two
    /// versions moves to its new place while the removed lines fade out and the new lines fade in.
    /// </summary>
    public CodeChangeHandle CodeChange(JsValue versions, JsValue? options = null) => CodeChange(null, versions, options);

    internal CodeChangeHandle CodeChange(Node? parent, JsValue versions, JsValue? options)
    {
        if (!versions.IsArray() || versions.AsArray().Length < 2)
            throw new ScriptException("codeChange() needs a list of two versions of the code or more.");
        var texts = versions.AsArray().Select(version => TypeConverter.ToString(version).Replace("\r\n", "\n")).ToArray();
        var group = Group(parent, options);
        return new CodeChangeHandle(this, group.Node, _recorder.Engine, texts, options);
    }

    /// <summary>Adds one line of code to a group, with the spans of that line.</summary>
    internal NodeHandle CodeLine(Node parent, string line, IReadOnlyList<TextSpan> spans, JsValue? options, double y, double opacity)
    {
        var settings = new JsObject(_recorder.Engine);
        foreach (var name in (string[])["size", "fill", "lineHeight", "bold", "font"])
            if (options is not null && options.IsObject() && options.AsObject().Get(name) is { } value && !value.IsUndefined())
                settings.Set(name, value);
        settings.Set("x", 0);
        settings.Set("y", y);
        settings.Set("align", "left");
        settings.Set("opacity", opacity);
        return Add(NodeKind.Text, line, settings, parent: parent, spans: spans);
    }

    /// <summary>
    /// Adds a text node of code in the monospace typeface, aligned to the left, with syntax colors for a language.
    /// </summary>
    public NodeHandle Code(string code, JsValue? options = null) => Code(null, code, options);

    internal NodeHandle Code(Node? parent, string code, JsValue? options)
    {
        var theme = new Dictionary<string, string>();
        if (options is not null && options.IsObject() && options.AsObject().Get("theme") is { } colors && colors.IsObject())
            foreach (var (key, value) in colors.AsObject().GetOwnProperties())
            {
                if (!Syntax.Theme.ContainsKey(key.ToString()))
                    throw new ScriptException($"The theme has no color with the name \"{key}\". Use {string.Join(", ", Syntax.Theme.Keys)}.");
                theme[key.ToString()] = TypeConverter.ToString(value.Value);
                Color(theme[key.ToString()]);
            }
        return Add(NodeKind.Text, code, options, parent: parent, code: (ScriptHost.Text(options, "language", "js"), theme));
    }

    internal NodeHandle Rect(Node? parent, JsValue? options) => Add(NodeKind.Rect, "", options, parent: parent);

    /// <summary>
    /// Adds a formula in the LaTeX language, such as E = mc^2. The formula is an image node: Limelight makes an SVG
    /// picture of the formula and shows it as an image.
    /// </summary>
    public NodeHandle Formula(string tex, JsValue? options = null) => Formula(null, tex, options);

    internal NodeHandle Formula(Node? parent, string tex, JsValue? options)
    {
        var size = ScriptHost.Number(options, "size", 64);
        var fill = ScriptHost.Text(options, "fill", "#ffffff");
        if (size <= 0) throw new ScriptException("formula() needs a size of more than zero.");
        Color(fill);
        string file;
        // The first formula loads the formula library, and can download it.
        using (_recorder.TimeLimit.Pause()) file = Limelight.Core.Formula.ToSvgFile(tex, size, fill, ScriptHost.Flag(options, "inline", false));
        return Image(parent, file, options);
    }

    /// <summary>
    /// Adds a terminal that plays a session: a list of steps, or a file that the asciinema program recorded. The
    /// terminal is a group with a panel and one text node for each line, thus the text is sharp at each size. The
    /// call moves the cursor to the end of the session.
    /// </summary>
    public GroupHandle Terminal(JsValue session, JsValue? options = null) => Terminal(null, session, options);

    internal GroupHandle Terminal(Node? parent, JsValue session, JsValue? options)
    {
        int columns = (int)ScriptHost.Number(options, "columns", 80), rows = (int)ScriptHost.Number(options, "rows", 14);
        double size = ScriptHost.Number(options, "size", 28), speed = ScriptHost.Number(options, "speed", 1), typeSpeed = ScriptHost.Number(options, "typeSpeed", 18);
        if (columns < 10 || rows < 1 || size <= 0 || speed <= 0 || typeSpeed <= 0)
            throw new ScriptException("terminal() needs 10 columns or more, 1 row or more, and a size, a speed and a typeSpeed of more than zero.");
        var lines = session.IsString()
            ? TerminalSession.FromCast(_recorder.AssetPath(session.AsString()), columns, speed, ScriptHost.Number(options, "maxIdle", 2))
            : TerminalSession.FromSteps(session, columns, ScriptHost.Text(options, "prompt", "$ "), typeSpeed);

        // A letter of the code typeface is 0.6 of the text size wide.
        double letter = size * 0.6, lineHeight = size * 1.45, padding = size * 0.9, bar = size * 1.7;
        double width = columns * letter + padding * 2, height = bar + rows * lineHeight + padding * 1.4;
        double left = -width / 2 + padding, top = -height / 2 + bar + padding * 0.5;

        JsObject Options(params (string Name, JsValue Value)[] values)
        {
            var result = new JsObject(_recorder.Engine);
            foreach (var (name, value) in values) result.Set(name, value);
            return result;
        }

        // A terminal of a scene is at the center of the frame, and a terminal in a group is at the center of the group.
        var place = parent is null ? Options(("x", Width / 2.0), ("y", Height / 2.0)) : Options();
        if (options is not null && options.IsObject())
            foreach (var (key, value) in options.AsObject().GetOwnProperties()) place.Set(key, value.Value);
        var group = Group(parent, place);
        var shadow = Options(("y", 18), ("blur", 50));
        Add(NodeKind.Rect, "", Options(("width", width), ("height", height), ("radius", 18), ("fill", ScriptHost.Text(options, "fill", "#0d1117")), ("stroke", "#30363d"), ("strokeWidth", 2), ("shadow", shadow)), parent: group.Node);
        // The three dots and the title are the top bar of a terminal window.
        string[] dots = ["#ff5f57", "#febc2e", "#28c840"];
        for (var i = 0; i < dots.Length; i++)
            Add(NodeKind.Ellipse, "", Options(("x", -width / 2 + padding + size * 0.3 + i * size * 0.85), ("y", -height / 2 + bar / 2), ("width", size * 0.5), ("height", size * 0.5), ("fill", dots[i])), parent: group.Node);
        if (ScriptHost.Text(options, "title", "") is { Length: > 0 } title)
            Add(NodeKind.Text, title, Options(("x", 0), ("y", -height / 2 + bar / 2), ("size", size * 0.8), ("fill", "#8b949e")), parent: group.Node);

        // The lines that the terminal shows now, from its top. An empty line has no node.
        var shown = new List<Node?>();
        var start = Cursor;
        void Set(Node node, string track, double time, double value)
        {
            node.Tracks[track].Add(new Segment(time, time, node.Latest[track], value, "linear"));
            node.Latest[track] = value;
        }

        foreach (var line in lines.Lines)
        {
            var at = start + line.At;
            if (line.ClearBefore)
            {
                foreach (var node in shown.OfType<Node>()) Set(node, Node.Opacity, at, 0);
                shown.Clear();
            }
            // A full terminal moves its lines up by one line, and its first line goes out.
            if (shown.Count == rows)
            {
                if (shown[0] is { } first) Set(first, Node.Opacity, at, 0);
                shown.RemoveAt(0);
                foreach (var node in shown.OfType<Node>()) Set(node, Node.Y, at, node.Latest[Node.Y] - lineHeight);
            }
            if (line.Text.Length == 0)
            {
                shown.Add(null);
                continue;
            }

            var text = Add(NodeKind.Text, line.Text, Options(("x", left), ("y", top + (shown.Count + 0.5) * lineHeight), ("size", size), ("mono", true), ("align", "left"),
                ("fill", ScriptHost.Text(options, "color", "#e6edf3")), ("opacity", 0), ("reveal", 0)), parent: group.Node, spans: line.Spans).Node;
            Set(text, Node.Opacity, at, 1);
            // The characters with the same time show together.
            for (var i = 0; i < line.Times.Count; i++)
                if (i + 1 == line.Times.Count || line.Times[i + 1] > line.Times[i])
                    Set(text, Node.Reveal, start + line.Times[i], (i + 1.0) / line.Times.Count);
            shown.Add(text);
        }
        Advance(lines.Duration);
        return group;
    }

    /// <summary>
    /// Adds a rectangle that a shader draws. With no size, the rectangle is the full frame. With no position and no
    /// parent, it is at the center of the frame.
    /// </summary>
    public NodeHandle Shader(string code, JsValue? options = null) => Shader(null, code, options);

    internal NodeHandle Shader(Node? parent, string code, JsValue? options)
    {
        ShaderType.Compile(code);
        var all = new JsObject(_recorder.Engine);
        all.Set("width", Width);
        all.Set("height", Height);
        if (parent is null)
        {
            all.Set("x", Width / 2.0);
            all.Set("y", Height / 2.0);
        }
        if (options is not null && options.IsObject())
            foreach (var (key, value) in options.AsObject().GetOwnProperties()) all.Set(key, value.Value);
        return Add(NodeKind.Shader, code, all, parent: parent);
    }

    internal NodeHandle Ellipse(Node? parent, JsValue? options) => Add(NodeKind.Ellipse, "", options, parent: parent);

    /// <summary>
    /// Adds a line from (x1, y1) to (x2, y2). The progress property draws only a part of the line from its start,
    /// thus an animation of the progress makes the line grow.
    /// </summary>
    public NodeHandle Line(JsValue? options = null) => Line(null, options);

    internal NodeHandle Line(Node? parent, JsValue? options) => Add(NodeKind.Line, "", options, parent: parent);

    internal GroupHandle Group(Node? parent, JsValue? options) => new(this, Add(NodeKind.Group, "", options, parent: parent).Node, _recorder.Engine);

    /// <summary>Adds an image. With no size, the node has the size of the image. With one side, the other side keeps the shape.</summary>
    public NodeHandle Image(string path, JsValue? options = null) => Image(null, path, options);

    internal NodeHandle Image(Node? parent, string path, JsValue? options)
    {
        var source = _recorder.AssetPath(path);
        if (source.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        {
            var images = ScriptHost.SvgImages ?? throw new ScriptException("This program cannot read an SVG file. Use the limelight program to record the script.");
            // An SVG file has no pixels. The PNG has two pixels for each pixel of the node, thus the picture stays
            // sharp when an animation makes the node larger.
            var (natural, tall) = images.Size(source);
            double width = ScriptHost.Number(options, "width", double.NaN), height = ScriptHost.Number(options, "height", double.NaN);
            var shown = !double.IsNaN(width) ? width / natural : !double.IsNaN(height) ? height / tall : 1;
            var scale = Math.Clamp(shown * 2, 1, 4096 / Math.Max(natural, tall));
            return Add(NodeKind.Image, "", options, images.ToPng(source, scale), new MediaInfo((int)Math.Round(natural), (int)Math.Round(tall), 0), parent);
        }
        return Add(NodeKind.Image, "", options, source, MediaProbe.Image(source), parent);
    }

    /// <summary>Adds a video that starts its playback at the cursor.</summary>
    public NodeHandle Video(string path, JsValue? options = null) => Video(null, path, options);

    /// <summary>
    /// Reads the tests of a condition on the state: for each variable, a number, or an object with one test or
    /// more, such as { atLeast: 3 }. A jump and a node use a condition.
    /// </summary>
    private List<StateTest> StateTests(JsValue tests, string function)
    {
        var condition = new List<StateTest>();
        foreach (var (key, value) in tests.AsObject().GetOwnProperties())
        {
            _recorder.Declared(key.ToString(), function);
            // A number is a test for that value. An object has one test or more, such as { atLeast: 3 }.
            if (value.Value.IsNumber())
            {
                condition.Add(new StateTest(key.ToString(), "is", value.Value.AsNumber()));
                continue;
            }
            if (!value.Value.IsObject()) throw new ScriptException($"The condition of {function} needs a number or a test for \"{key}\", for example {{ {key}: {{ atLeast: 3 }} }}.");
            foreach (var (test, limit) in value.Value.AsObject().GetOwnProperties())
                condition.Add(StateTest.Tests.Contains(test.ToString()) && limit.Value.IsNumber()
                    ? new StateTest(key.ToString(), test.ToString(), limit.Value.AsNumber())
                    : throw new ScriptException($"The test \"{test}\" of {function} is not valid. Use {string.Join(", ", StateTest.Tests)} with a number."));
        }
        return condition;
    }

    /// <summary>
    /// Adds a scene that plays in a rectangle of this scene. The body adds the nodes of that scene, which has the
    /// size of the frame and its own time. The node starts at the cursor and has the time options of a video.
    /// </summary>
    public NodeHandle Embed(JsValue body, JsValue? options = null) => Embed(null, body, options);

    internal NodeHandle Embed(Node? parent, JsValue body, JsValue? options)
    {
        if (body is not Jint.Native.Function.Function function)
            throw new ScriptException("embed() needs a body, for example s.embed(inner => { inner.text(\"Hello\", { x: 960, y: 540 }); }, { width: 640 }).");
        var background = ScriptHost.Text(options, "background", "");
        if (background.Length > 0) Color(background);
        var inner = _recorder.RecordInner(function, _recorder.Location().Line, background);
        return Add(NodeKind.Embed, "", options, media: new MediaInfo(inner.Width, inner.Height, inner.Duration), parent: parent, inner: inner);
    }

    /// <summary>
    /// Adds particles: many small parts that leave the position of the node. They start at the cursor. The kind
    /// gives the settings, and each option of the script replaces one of them.
    /// </summary>
    public NodeHandle Particles(JsValue? options = null) => Particles(null, options);

    internal NodeHandle Particles(Node? parent, JsValue? options)
    {
        var kind = ScriptHost.Text(options, "kind", "confetti");
        var start = ParticleSettings.Of(kind);
        string[] colors = options is not null && options.IsObject() && options.AsObject().Get("colors") is { } list && list.IsArray()
            ? [.. list.AsArray().Select(color => TypeConverter.ToString(color))]
            : start.Colors;
        foreach (var color in colors) Color(color);
        var shape = ScriptHost.Text(options, "shape", start.Shape);
        if (shape is not ("rect" or "circle" or "line")) throw new ScriptException($"The shape \"{shape}\" of particles does not exist. Use rect, circle or line.");
        double Read(string name, double value) => ScriptHost.Number(options, name, value);
        var settings = new ParticleSettings(shape, (int)Read("count", start.Count), colors,
            Read("speedMin", start.SpeedMin), Read("speedMax", start.SpeedMax), Read("angle", start.Angle), Read("spread", start.Spread), Read("gravity", start.Gravity),
            Read("life", start.Life), Read("sizeMin", start.SizeMin), Read("sizeMax", start.SizeMax), Read("emit", start.Emit), Read("sway", start.Sway), Read("spin", start.Spin),
            (int)Read("seed", start.Seed));
        if (settings.Count is < 1 or > 5000 || colors.Length == 0 || settings.Life <= 0 || settings.Emit < 0 || settings.SpeedMax < settings.SpeedMin || settings.SizeMax < settings.SizeMin || settings.SizeMin <= 0)
            throw new ScriptException("particles() needs a count from 1 to 5000, one color or more, a life of more than zero, an emit time of zero or more, and a largest speed and size that are not less than the smallest.");

        // The node has the area in which the parts start. Snow starts on a line as wide as the frame, and falls in a loop.
        var place = new JsObject(_recorder.Engine);
        place.Set("width", kind == "snow" ? Width : 0);
        place.Set("height", 0);
        if (kind == "snow")
        {
            place.Set("x", Width / 2.0);
            place.Set("y", -20);
            place.Set("loop", true);
        }
        if (options is not null && options.IsObject())
            foreach (var (key, value) in options.AsObject().GetOwnProperties()) place.Set(key, value.Value);
        // The end is the time after which no part shows, thus the playback knows when the picture is still.
        place.Set("start", 0);
        place.Set("end", settings.Duration);
        return Add(NodeKind.Particles, settings.ToText(), place, parent: parent);
    }

    /// <summary>
    /// Adds an animation from a Lottie file. It starts at the cursor, and it has the start, end, loop and ambient
    /// options of a video.
    /// </summary>
    public NodeHandle Lottie(string path, JsValue? options = null) => Lottie(null, path, options);

    internal NodeHandle Lottie(Node? parent, string path, JsValue? options)
    {
        var source = _recorder.AssetPath(path);
        return Add(NodeKind.Lottie, "", options, source, Limelight.Core.Lottie.Probe(source), parent);
    }

    internal NodeHandle Video(Node? parent, string path, JsValue? options)
    {
        var source = _recorder.AssetPath(path);
        var handle = Add(NodeKind.Video, "", options, source, MediaProbe.Video(source), parent);
        if (ScriptHost.Flag(options, "audio", false))
            NodeAudio.Add(Clip(source, options, handle.Node.SourceStart, handle.Node.SourceEnd, handle.Node.Loop, double.PositiveInfinity));
        return handle;
    }

    /// <summary>
    /// Adds an audio clip that starts at the cursor. The file can be an audio file or a video file. The clip does not
    /// move the cursor, and it can continue into the subsequent scenes.
    /// </summary>
    public void Audio(string path, JsValue? options = null)
    {
        var source = _recorder.AssetPath(path);
        var sourceStart = ScriptHost.Number(options, "start", 0);
        var sourceEnd = ScriptHost.Number(options, "end", MediaProbe.Audio(source));
        if (sourceStart < 0 || sourceEnd <= sourceStart)
            throw new ScriptException("audio() needs a start of zero or more, and an end that is after the start.");
        var duration = ScriptHost.Number(options, "duration", double.PositiveInfinity);
        if (duration <= 0) throw new ScriptException("audio() needs a duration of more than zero.");
        _recorder.AddAudio(Clip(source, options, sourceStart, sourceEnd, ScriptHost.Flag(options, "loop", false), duration));
    }

    private AudioClip Clip(string source, JsValue? options, double sourceStart, double sourceEnd, bool loop, double duration)
    {
        var volume = ScriptHost.Number(options, "volume", 1);
        double fadeIn = ScriptHost.Number(options, "fadeIn", 0), fadeOut = ScriptHost.Number(options, "fadeOut", 0);
        if (volume < 0 || fadeIn < 0 || fadeOut < 0)
            throw new ScriptException("The volume, the fadeIn and the fadeOut must be zero or more.");
        var duck = ScriptHost.Number(options, "duck", _recorder.Duck);
        if (duck is < 0 or > 1) throw new ScriptException("The duck value must be from 0 to 1.");
        return new AudioClip(source, Cursor, sourceStart, sourceEnd,
            loop ? duration : Math.Min(duration, sourceEnd - sourceStart), loop, volume, fadeIn, fadeOut, Duck: duck);
    }

    public NodeHandle Ellipse(JsValue? options = null) => Ellipse(null, options);

    /// <summary>Starts all the given animations at the cursor, then moves the cursor to the end of the longest one.</summary>
    public void Play(params object[] animations)
    {
        double longest = 0;
        foreach (var item in animations)
        {
            if (item is not Animation animation)
                throw new ScriptException("play() accepts only animations. Make an animation with node.to().");
            animation.Apply(Cursor);
            longest = Math.Max(longest, animation.Duration);
        }
        Advance(longest);
    }

    /// <summary>Makes one animation that runs the given animations together. Its duration is the longest duration.</summary>
    public Animation All(params object[] animations)
    {
        var parts = Animations(animations, "all()");
        return new Animation(parts.Select(a => a.Duration).DefaultIfEmpty(0).Max(), start =>
        {
            foreach (var part in parts) part.Apply(start);
        });
    }

    /// <summary>Makes one animation that runs the given animations one after the other. Its duration is the sum of the durations.</summary>
    public Animation Sequence(params object[] animations)
    {
        var parts = Animations(animations, "sequence()");
        return new Animation(parts.Sum(a => a.Duration), start =>
        {
            foreach (var part in parts)
            {
                part.Apply(start);
                start += part.Duration;
            }
        });
    }

    private static Animation[] Animations(object[] items, string function) =>
    [
        .. items.Select(item => item as Animation
            ?? throw new ScriptException($"{function} accepts only animations. Make an animation with node.to()."))
    ];

    /// <summary>
    /// Starts the animations one after the other, with the given time between two starts. Then it moves the cursor
    /// to the end of the animation that ends last.
    /// </summary>
    public void Stagger(double seconds, params object[] animations)
    {
        if (seconds < 0) throw new ScriptException("stagger() needs a time of zero or more.");
        double longest = 0;
        for (var i = 0; i < animations.Length; i++)
        {
            // A list of animations is one step: its animations start together.
            var animation = animations[i] switch
            {
                Animation single => single,
                object[] list => All(list),
                _ => throw new ScriptException("stagger() accepts a time, then animations or lists of animations. Make an animation with node.to()."),
            };
            animation.Apply(Cursor + i * seconds);
            longest = Math.Max(longest, i * seconds + animation.Duration);
        }
        Advance(longest);
    }

    /// <summary>
    /// Runs a body and then puts the cursor back to the time before the body. The things of the body thus run
    /// while the script continues: a terminal types while a group turns, or while the voice speaks. A scene does
    /// not end before the end of its background bodies.
    /// </summary>
    public void Background(JsValue body)
    {
        if (body is not Jint.Native.Function.Function function)
            throw new ScriptException("background() needs a body, for example s.background(() => s.play(box.to({ rotation: 360 }, 4))).");
        var (start, marks) = (Cursor, _recorder.MarkCount);
        _recorder.Engine.Invoke(function);
        if (_recorder.MarkCount != marks)
            throw new ScriptException("A background body cannot have a wait for an input, a choice, a jump or a change of the state. The playback has one position, thus a mark belongs to the main sequence of the scene.");
        _backgroundEnd = Math.Max(_backgroundEnd, Cursor);
        Cursor = start;
    }

    private double _backgroundEnd;

    /// <summary>Moves the cursor to the end of the background bodies, if they end after it.</summary>
    internal void FinishBackground()
    {
        if (_backgroundEnd > Cursor) Cursor = _backgroundEnd;
        // The pulses go on to the end of the scene, which only now has its time.
        foreach (var pulse in _pulses) pulse(Cursor);
        _pulses.Clear();
        RunBakes();
    }

    /// <summary>
    /// Runs each bake function for each frame to the end of the scene. In a tick, the cursor is at the time of the
    /// frame, thus an animation that the tick plays starts at that time.
    /// </summary>
    private void RunBakes()
    {
        if (_bakes.Count == 0) return;
        var (end, step) = (Cursor, 1.0 / _recorder.Fps);
        var marks = _recorder.WaitMarks(Start, end);
        // A long scene has thousands of ticks, and their time is not the time of a script that has no end.
        using (_recorder.TimeLimit.Pause())
            foreach (var (from, tick, waits) in _bakes.ToArray())
            {
                var next = 0;
                while (next < marks.Length && marks[next] < from - 1e-6) next++;
                for (var frame = (int)Math.Ceiling(from * _recorder.Fps - 1e-6); frame * step <= end + 1e-6; frame++)
                {
                    Cursor = Math.Round(frame * step, 6);
                    _recorder.Engine.Invoke(tick, Cursor, step, false);
                    // The tick continues through each wait of the scene, thus the thing that it moves is alive in the wait.
                    for (; waits > 0 && next < marks.Length && marks[next] <= Cursor + 1e-6; next++) RunWait(tick, marks[next], waits, end, step);
                }
                // A wait at the end of the scene can be after the time of the last frame.
                for (; waits > 0 && next < marks.Length; next++) RunWait(tick, marks[next], waits, end, step);
            }
        // A track that got its first animation after a wait has no value for the loop of that wait. Now each
        // animation of the scene is known, thus each such track gets its value of the frame of the wait.
        foreach (var (loop, shown) in _loops)
            foreach (var track in Nodes.Append(CameraNode).SelectMany(node => node.Tracks.Values))
                if (track.Segments.Count > 0 && !track.Segments.Any(s => s.Start == loop.Base))
                    track.Add(new Segment(loop.Base, loop.Base, track.At(shown), track.At(shown), "linear"));
        _loops.Clear();
        _bakes.Clear();
        Cursor = end;
    }

    /// <summary>The loops of the waits of this scene, each with the time of the frame that shows in the wait.</summary>
    private readonly List<(WaitLoop Loop, double Shown)> _loops = [];

    /// <summary>
    /// Makes the loop for the wait at a mark: the tick runs for the length of the loop, at times after the end of
    /// each presentation. Before the loop, each track of the scene gets its value of the frame of the wait at the
    /// start of the loop. At the end of the loop, each value that changed goes back to that value.
    /// </summary>
    private void RunWait(Function tick, double mark, double length, double end, double step)
    {
        var loop = _recorder.AddWait(mark, length);
        // A mark at the end of a scene shows the last frame of the scene.
        var shown = FadeOut == 0 && Math.Abs(mark - end) < 1e-6 ? Math.Max(Start, mark - step) : mark;
        if (!_loops.Any(made => made.Loop == loop)) _loops.Add((loop, shown));
        var nodes = Nodes.Append(CameraNode).ToArray();
        var starts = new List<(Node Node, string Name, double Value, int Count)>();
        var written = nodes.ToDictionary(node => node, node => (new Dictionary<string, (double Time, double Value)>(node.Written), new Dictionary<string, double>(node.Latest)));
        foreach (var node in nodes)
            foreach (var (name, track) in node.Tracks)
            {
                var value = track.At(shown);
                // A track that the loop of a different tick did set at this base has its start value.
                if (track.Segments.Count > 0 && !track.Segments.Any(s => s.Start == loop.Base)) track.Add(new Segment(loop.Base, loop.Base, value, value, "linear"));
                starts.Add((node, name, value, track.Segments.Count));
                node.Latest[name] = value;
            }

        var close = loop.Base + length - WaitClose;
        for (var time = loop.Base + step; time < close - 1e-6; time += step)
        {
            Cursor = Math.Round(time, 6);
            _recorder.Engine.Invoke(tick, Cursor, step, true);
        }
        foreach (var (node, name, value, count) in starts)
        {
            var track = node.Tracks[name];
            // Only a track that the loop changed needs the way back.
            if (track.Segments.Count == count) continue;
            if (!track.Segments.Any(s => s.Start == loop.Base)) track.Add(new Segment(loop.Base, loop.Base, value, value, "linear"));
            track.Add(new Segment(close, loop.Base + length, track.At(close), value, "easeInOutQuad"));
        }
        // The tick continues in the presentation with the values that it wrote before the wait.
        foreach (var (node, (before, latest)) in written)
        {
            node.Written.Clear();
            foreach (var (name, value) in before) node.Written[name] = value;
            foreach (var (name, value) in latest) node.Latest[name] = value;
        }
    }

    /// <summary>A timeline with the size of the presentation and no scene, for the geometry of a node.</summary>
    internal Timeline Frame => _frame ??= _recorder.Frame();
    private Timeline? _frame;

    private readonly List<(double From, Function Tick, double Waits)> _bakes = [];

    /// <summary>The time at the end of a wait loop in which each value goes back to its value at the start of the loop.</summary>
    private const double WaitClose = 0.8;
    private readonly List<(string Text, double Start, double End, Lazy<double[]> Levels, Lazy<double[]> Words, Lazy<(double[] Open, double[] Round)> Shapes)> _spoken = [];

    /// <summary>
    /// Runs a function for each frame from the cursor to the end of the scene, when the scene ends. The function
    /// gets the time of the frame and the time between two frames. At that moment each animation of the scene is
    /// known, thus the function can read the place of a node at the time and write values with set().
    /// </summary>
    public void Bake(JsValue tick, JsValue? options = null)
    {
        if (tick is not Function function)
            throw new ScriptException("bake() needs a function, for example s.bake((time, step) => eye.set({ x: target.at(time).x }, time)).");
        var waits = ScriptHost.Number(options, "waits", 0);
        if (waits != 0 && waits < 2) throw new ScriptException("The waits option of bake() is the length of the loop for a wait in seconds: 2 or more, or 0 for no loop.");
        _bakes.Add((Cursor, function, waits));
    }

    /// <summary>Runs a body with the cursor at a time, then puts the cursor back. The things of the body start at that time.</summary>
    public void At(double time, JsValue body)
    {
        if (body is not Function function) throw new ScriptException("at() needs a time and a body, for example s.at(2.5, () => s.play(box.to({ x: 900 }, 1))).");
        if (time < Start) throw new ScriptException("The time of at() is before the start of the scene. A time is in seconds of the presentation: use the time that a tick gets.");
        var before = Cursor;
        Cursor = Math.Round(time, 6);
        _recorder.Engine.Invoke(function);
        Cursor = before;
    }

    /// <summary>The time of the cursor, in seconds of the presentation.</summary>
    public double Now => Cursor;

    /// <summary>The loudness of the speech at a time, from 0 (no sentence sounds) to 1.</summary>
    public double Loudness(double time)
    {
        foreach (var sentence in _spoken)
        {
            if (time < sentence.Start || time >= sentence.End) continue;
            var levels = sentence.Levels.Value;
            var index = (int)((time - sentence.Start) * _recorder.Fps);
            return index < levels.Length ? levels[index] : 0;
        }
        return 0;
    }

    /// <summary>
    /// The shape of the mouth for the speech at a time: how far it is open, and how round it is, each from 0 to 1.
    /// The shape is an estimate from the letters of each word and the loudness.
    /// </summary>
    public JsValue Mouth(double time)
    {
        var result = new JsObject(_recorder.Engine);
        double open = 0, round = 0.2;
        foreach (var sentence in _spoken)
        {
            if (time < sentence.Start || time >= sentence.End) continue;
            var index = (int)((time - sentence.Start) * _recorder.Fps);
            if (index < sentence.Shapes.Value.Open.Length) (open, round) = (sentence.Shapes.Value.Open[index], sentence.Shapes.Value.Round[index]);
        }
        result.Set("open", open);
        result.Set("round", round);
        return result;
    }

    /// <summary>The sentences that the say calls of the scene made until now: the text, the start, the end, and the start of each word.</summary>
    public JsValue Spoken()
    {
        var list = new List<JsValue>();
        foreach (var sentence in _spoken)
        {
            var item = new JsObject(_recorder.Engine);
            item.Set("text", sentence.Text);
            item.Set("start", sentence.Start);
            item.Set("end", sentence.End);
            var words = SpeechTiming.Words(sentence.Text);
            item.Set("words", new JsArray(_recorder.Engine, [.. words.Select((word, i) =>
            {
                var entry = new JsObject(_recorder.Engine);
                entry.Set("text", word);
                entry.Set("start", Math.Round(sentence.Start + sentence.Words.Value[Math.Min(i, sentence.Words.Value.Length - 1)], 3));
                return (JsValue)entry;
            })]));
            list.Add(item);
        }
        return new JsArray(_recorder.Engine, [.. list]);
    }

    /// <summary>The properties that follow the voice: for each one, its node, and its values for no sound and for a loud sound.</summary>
    private readonly List<(Node Node, string Track, double Low, double High)> _followers = [];
    private readonly List<Action<double>> _pulses = [];

    /// <summary>
    /// Makes properties of a node follow the voice: each property is at its first value while no sentence sounds,
    /// and it goes to its second value with the loudness of the voice. The mouth of a character uses this.
    /// </summary>
    public void Voice(NodeHandle node, JsValue ranges)
    {
        if (!ranges.IsObject()) throw new ScriptException("voice() needs a node and an object of ranges, for example s.voice(mouth, { height: [8, 60] }).");
        foreach (var (key, value) in ranges.AsObject().GetOwnProperties())
        {
            var name = key.ToString();
            if (!node.Node.Tracks.ContainsKey(name) || Limelight.Core.Node.ColorTracks.Contains(name))
                throw new ScriptException($"The property \"{name}\" of this node cannot follow the voice. Use {string.Join(", ", node.Node.Tracks.Keys.Where(k => !Limelight.Core.Node.ColorTracks.Contains(k)))}.");
            if (!value.Value.IsArray() || value.Value.AsArray().Length != 2)
                throw new ScriptException($"The range of \"{name}\" in voice() is a list of two numbers: the value for no sound, and the value for a loud sound.");
            var range = value.Value.AsArray();
            _followers.Add((node.Node, name, TypeConverter.ToNumber(range[0]), TypeConverter.ToNumber(range[1])));
        }
    }

    /// <summary>Gives each property that follows the voice its values for one sentence, from the loudness of the sentence in each frame.</summary>
    private void Follow(double start, double[] levels)
    {
        var step = 1.0 / _recorder.Fps;
        foreach (var (node, track, low, high) in _followers)
        {
            var before = low;
            for (var i = 0; i <= levels.Length; i++)
            {
                // After the last frame of the sentence, the property goes back to its value for no sound.
                var value = i < levels.Length ? low + (high - low) * levels[i] : low;
                if (value != before) node.Tracks[track].Add(new Segment(Math.Round(start + i * step, 6), Math.Round(start + (i + 1) * step, 6), before, value, "linear"));
                before = value;
            }
            node.Latest[track] = low;
        }
    }

    /// <summary>
    /// Makes nodes do a short change and come back, again and again to the end of the scene: a blink of the eyes,
    /// or a breath. The time between two changes is between two limits, and it looks random, but it is a function
    /// of the seed.
    /// </summary>
    public void Pulse(JsValue nodes, JsValue properties, JsValue? options = null)
    {
        var handles = nodes.IsArray() ? nodes.AsArray().Select(n => n.ToObject() as NodeHandle).ToArray() : [nodes.ToObject() as NodeHandle];
        if (handles.Length == 0 || handles.Any(h => h is null) || !properties.IsObject())
            throw new ScriptException("pulse() needs a node or a list of nodes, and an object of properties, for example s.pulse([leftEye, rightEye], { height: 4 }, { every: [2, 6] }).");
        double seconds = ScriptHost.Number(options, "seconds", 0.16), least = 2, most = 6;
        if (options is not null && options.IsObject() && options.AsObject().Get("every") is { } every && !every.IsUndefined())
        {
            if (every.IsArray() && every.AsArray().Length == 2) (least, most) = (TypeConverter.ToNumber(every.AsArray()[0]), TypeConverter.ToNumber(every.AsArray()[1]));
            else if (every.IsNumber()) least = most = every.AsNumber();
            else throw new ScriptException("The \"every\" option of pulse() is a number of seconds, or a list of the shortest and the longest time.");
        }
        var easing = ScriptHost.Text(options, "easing", "easeInOutQuad");
        var seed = (int)ScriptHost.Number(options, "seed", 1);
        if (seconds <= 0 || least < 0 || most < least) throw new ScriptException("pulse() needs a duration of more than zero, and times between two changes of zero or more.");
        Easing.Named(easing);
        var targets = new List<(Node Node, string Track, double Own, double Target)>();
        foreach (var handle in handles)
            foreach (var (key, value) in properties.AsObject().GetOwnProperties())
            {
                var name = key.ToString();
                if (!handle!.Node.Tracks.ContainsKey(name) || Limelight.Core.Node.ColorTracks.Contains(name))
                    throw new ScriptException($"The property \"{name}\" of a node of pulse() cannot change with time.");
                targets.Add((handle.Node, name, handle.Node.Latest[name], TypeConverter.ToNumber(value.Value)));
            }

        var first = Cursor;
        _pulses.Add(end =>
        {
            var time = first;
            for (var count = 0; count < 10000; count++)
            {
                // A number from 0 to 1 that is a function of the seed and of the count of the changes.
                var value = unchecked((uint)(count * 374761393 + seed * 668265263));
                value = (value ^ (value >> 13)) * 1274126177u;
                time += least + (most - least) * ((value ^ (value >> 16)) / 4294967296.0);
                if (time + seconds > end) break;
                foreach (var (node, track, own, target) in targets)
                {
                    node.Tracks[track].Add(new Segment(time, time + seconds / 2, own, target, easing));
                    node.Tracks[track].Add(new Segment(time + seconds / 2, time + seconds, target, own, easing));
                }
                time += seconds;
            }
        });
    }

    /// <summary>
    /// Adds a sprite: a group of pictures that shows one of them. The "frame" property is the place of that picture
    /// in the list, from zero, and an animation changes it.
    /// </summary>
    public GroupHandle Sprite(JsValue paths, JsValue? options = null) => Sprite(null, paths, options);

    private static readonly string[] PictureOptions = ["width", "height", "radius", "stroke", "strokeWidth", "anchor", "shadow"];

    internal GroupHandle Sprite(Node? parent, JsValue paths, JsValue? options)
    {
        if (!paths.IsArray() || paths.AsArray().Length == 0)
            throw new ScriptException("sprite() needs a list of picture files, for example s.sprite([\"closed.png\", \"open.png\"], { x: 400, y: 300 }).");
        var place = new JsObject(_recorder.Engine);
        var look = new JsObject(_recorder.Engine);
        if (options is not null && options.IsObject())
            foreach (var (key, value) in options.AsObject().GetOwnProperties())
                (PictureOptions.Contains(key.ToString()) ? look : place).Set(key, value.Value);
        var group = Group(parent, place);
        group.Node.Sprite = true;
        group.Node.Tracks[Limelight.Core.Node.Frame] = new Track(ScriptHost.Number(options, "frame", 0));
        foreach (var path in paths.AsArray()) Image(group.Node, TypeConverter.ToString(path), look);
        return group;
    }

    public void Wait(double seconds)
    {
        if (seconds < 0) throw new ScriptException("wait() needs a duration of zero or more.");
        Advance(seconds);
    }

    // The round removes the binary error that a sum of decimal durations collects.
    private void Advance(double seconds) => Cursor = Math.Round(Cursor + seconds, 6);

    public void WaitForInput() => _recorder.AddMark(new Mark(MarkKind.Hold, Cursor));

    /// <summary>
    /// Asks the viewer a question and sets a hold mark. The show command gives the answer to the program that
    /// reads its output. The window player and the MP4 have no answer: the mark is a wait for an input there.
    /// </summary>
    public void Ask(string name, JsValue? options = null)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Length > 40 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new ScriptException("ask() needs a name of 1 to 40 letters, digits, \"-\" or \"_\", such as ask(\"layout\", { options: [\"Rows\", \"Grid\"] }).");
        var list = options is not null && options.IsObject() && options.AsObject().Get("options") is { } given && given.IsArray()
            ? given.AsArray().Select(o => o.ToString().Trim()).ToArray()
            : [];
        var scale = (int)ScriptHost.Number(options, "scale", 0);
        var text = ScriptHost.Flag(options, "text", false);
        var html = ScriptHost.Text(options, "html", "").Trim();
        if ((list.Length > 0 ? 1 : 0) + (scale != 0 ? 1 : 0) + (text ? 1 : 0) + (html.Length > 0 ? 1 : 0) != 1)
            throw new ScriptException("ask() needs one kind of answer: options: [\"Rows\", \"Grid\"], scale: 5, text: true, or html: \"<input name=...>\".");
        if (html.Length > 20000) throw new ScriptException("The html of ask() must be 20000 characters or less.");
        if (html.Length > 0 && !html.Contains("name=", StringComparison.OrdinalIgnoreCase))
            throw new ScriptException("The html of ask() needs a control with a name, such as <input name=\"days\" type=\"number\">. The answer has the value of each control with a name.");
        if (list.Length is 1 or > 8 || list.Any(o => o.Length == 0) || list.Distinct().Count() != list.Length)
            throw new ScriptException("The options of ask() must be 2 to 8 different texts.");
        if (scale is not 0 and (< 2 or > 10)) throw new ScriptException("The scale of ask() must be from 2 to 10.");
        var many = ScriptHost.Flag(options, "many", false);
        if (many && list.Length == 0) throw new ScriptException("The many option of ask() is only for a question with options.");
        _recorder.AddQuestion(new Question(name, Cursor, ScriptHost.Text(options, "prompt", "").Trim(), list, many, scale, _recorder.Location().Line, html));
        WaitForInput();
    }

    /// <summary>
    /// Says a sentence. The call makes the speech, adds it as an audio clip at the cursor, shows the sentence as a
    /// caption for the duration of the speech, and moves the cursor to the end of the speech plus a pause. A body
    /// runs at the start of the sentence, thus its animations run while the sentence sounds. If the body is longer
    /// than the sentence, the cursor is at the end of the body.
    /// </summary>
    public void Say(string text, JsValue? first = null, JsValue? second = null)
    {
        var options = first is not null && first.IsObject() && first is not Function ? first : null;
        var body = first is Function ? first : second is Function ? second : null;
        var (sentence, cues) = SpeechTiming.Parse(text.Trim());
        text = sentence;
        if (text.Length == 0) throw new ScriptException("say() needs a sentence.");
        // An option that is a function is the function of a cue.
        var functions = options is null ? [] : options.AsObject().GetOwnProperties()
            .Where(p => p.Value.Value is Function).ToDictionary(p => p.Key.ToString(), p => (Function)p.Value.Value);
        foreach (var cue in cues)
            if (!functions.ContainsKey(cue.Name))
                throw new ScriptException($"say() has the cue {{{cue.Name}}} in its sentence, but its options have no function with the name \"{cue.Name}\".");
        if (functions.Keys.FirstOrDefault(name => cues.All(c => c.Name != name)) is { } unused)
            throw new ScriptException($"say() has the function \"{unused}\" in its options, but its sentence has no cue {{{unused}}}.");
        var pause = ScriptHost.Number(options, "pause", 0.3);
        var volume = ScriptHost.Number(options, "volume", 1);
        if (pause < 0 || volume < 0) throw new ScriptException("The pause and the volume of say() must be zero or more.");

        _recorder.Sentences.Add(text);
        var settings = _recorder.Speech with { Voice = _recorder.VoicePath(ScriptHost.Text(options, "voice", _recorder.Speech.Voice)) };
        var start = Cursor;
        double duration;
        string? audio;
        double[] words = [];
        // The sound of the speech file. A WAV file is the usual case, and Limelight reads it with no other program.
        WavFile.Sound Sound() => WavFile.Read(audio!)
            ?? new WavFile.Sound(AudioMixer.Decode(new AudioClip(audio!, start, 0, duration, duration, false, 1, 0, 0, Speech: true)), AudioMix.SampleRate, AudioMix.Channels);
        // The speech engine can need many seconds, and a first use can download a voice. The work on the speech
        // file is not the time of the script also: a talk has hundreds of sentences.
        using (_recorder.TimeLimit.Pause())
        {
            audio = Speech.Say(text, settings);
            if (audio is not null)
            {
                var wav = WavFile.Read(audio);
                duration = Math.Round(wav?.Duration ?? MediaProbe.Audio(audio), 3);
                _recorder.AddAudio(new AudioClip(audio, start, 0, duration, duration, false, volume, 0, 0, Speech: true));
                if (cues.Count > 0)
                {
                    wav ??= Sound();
                    words = SpeechTiming.WordStarts(text, wav.Samples, wav.SampleRate, wav.Channels);
                }
            }
            else
            {
                duration = Speech.Estimate(text);
                if (cues.Count > 0) words = SpeechTiming.WordStarts(text, duration);
            }
        }
        Captions.Add(new Caption(text, start, start + duration));
        // The loudness and the word times of the sentence, for the mouth of a character. Limelight reads the sound
        // again only if a script asks, thus a talk does not keep the sound of each sentence in memory.
        var sound = audio is null ? null : new Lazy<WavFile.Sound>(Sound);
        var levels = new Lazy<double[]>(() => sound is not null
            ? SpeechLevels.Of(sound.Value.Samples, sound.Value.SampleRate, sound.Value.Channels, _recorder.Fps)
            : SpeechLevels.Of(text, duration, _recorder.Fps));
        var wordStarts = new Lazy<double[]>(() => sound is not null
            ? SpeechTiming.WordStarts(text, sound.Value.Samples, sound.Value.SampleRate, sound.Value.Channels)
            : SpeechTiming.WordStarts(text, duration));
        _spoken.Add((text, start, start + duration, levels, wordStarts,
            new Lazy<(double[] Open, double[] Round)>(() => SpeechLevels.Shapes(text, wordStarts.Value, levels.Value, _recorder.Fps))));
        if (_followers.Count > 0) Follow(start, levels.Value);

        body?.Call();
        // The function of a cue runs with the cursor at the time of its word, as the body runs at the start of the sentence.
        var latest = Cursor;
        foreach (var cue in cues)
        {
            Cursor = Math.Round(start + words[Math.Min(cue.Word, words.Length - 1)], 3);
            functions[cue.Name].Call();
            latest = Math.Max(latest, Cursor);
        }
        Cursor = latest;
        var end = Math.Round(start + duration + pause, 6);
        if (Cursor < end) Advance(end - Cursor);
    }

    /// <summary>
    /// Starts a caption at the cursor. It does not move the cursor. With no duration, the caption shows until the
    /// subsequent caption or the end of the scene. An empty text stops the current caption.
    /// </summary>
    public void Caption(string text, JsValue? seconds = null)
    {
        var duration = seconds is not null && seconds.IsNumber() ? seconds.AsNumber() : double.PositiveInfinity;
        if (duration <= 0) throw new ScriptException("caption() needs a duration of more than zero.");
        Captions.Add(new Caption(text.Trim(), Cursor, Cursor + duration));
    }

    /// <summary>
    /// Starts a note for the presenter at the cursor. It does not move the cursor. The note shows in the presenter
    /// view until the subsequent note or the end of the scene. An empty text stops the current note.
    /// </summary>
    public void Note(string text) => Notes.Add(new Note(text.Trim(), Cursor, Cursor, _recorder.WaitsAt(Cursor)));

    /// <summary>
    /// Sets a choice mark at the cursor. The argument gives a scene name for each key. A key is one letter or one
    /// digit. The playback stops at the mark until the presenter presses one of the keys.
    /// </summary>
    public void Choice(JsValue keys)
    {
        if (!keys.IsObject()) throw new ScriptException("choice() needs an object of keys and scene names, for example { 1: \"details\" }.");
        var choices = new Dictionary<string, string>();
        var changes = new Dictionary<string, IReadOnlyList<StateChange>>();
        foreach (var (key, value) in keys.AsObject().GetOwnProperties())
        {
            var name = key.ToString().ToLowerInvariant();
            if (name.Length != 1 || !char.IsAsciiLetterOrDigit(name[0]))
                throw new ScriptException($"The key \"{key}\" of choice() is not valid. A key is one letter or one digit.");
            // A key gives a scene name, or an object with the scene and the changes of the state for that key.
            if (value.Value.IsObject())
            {
                var options = value.Value.AsObject();
                choices[name] = options.Get("scene").IsString() ? options.Get("scene").AsString() : throw new ScriptException($"The key \"{key}\" of choice() needs a scene, for example {{ scene: \"details\", add: {{ score: 1 }} }}.");
                changes[name] =
                [
                    .. options.Get("set").IsObject() ? _recorder.Changes(options.Get("set"), add: false, "choice()") : [],
                    .. options.Get("add").IsObject() ? _recorder.Changes(options.Get("add"), add: true, "choice()") : [],
                ];
            }
            else
            {
                choices[name] = TypeConverter.ToString(value.Value);
            }
        }
        if (choices.Count == 0) throw new ScriptException("choice() needs one key or more.");
        _recorder.AddMark(new Mark(MarkKind.Choice, Cursor, Choices: choices, ChoiceChanges: changes.Values.Any(c => c.Count > 0) ? changes : null));
    }

    /// <summary>
    /// Sets a jump mark at the cursor. The playback goes from the mark to the start of the scene. With a condition,
    /// such as { if: { score: { atLeast: 3 } } }, the playback goes there only if each test passes.
    /// </summary>
    public void GoTo(string scene, JsValue? options = null)
    {
        List<StateTest>? condition = null;
        if (options is not null && options.IsObject() && options.AsObject().Get("if") is { } tests && tests.IsObject())
            condition = StateTests(tests, "goTo()");
        _recorder.AddMark(new Mark(MarkKind.Jump, Cursor, Target: scene, Condition: condition));
    }

    /// <summary>Sets a state mark at the cursor that gives variables of the state new values: s.setState({ score: 0 }).</summary>
    public void SetState(JsValue values) => _recorder.AddMark(new Mark(MarkKind.State, Cursor, Changes: _recorder.Changes(values, add: false, "setState()")));

    /// <summary>Sets a state mark at the cursor that adds numbers to variables of the state: s.addState({ score: 1 }).</summary>
    public void AddState(JsValue values) => _recorder.AddMark(new Mark(MarkKind.State, Cursor, Changes: _recorder.Changes(values, add: true, "addState()")));

    /// <summary>
    /// Records the calls of the body as a loop. The playback does the loop again and again until the presenter gives
    /// an input. Then the playback completes the loop and continues.
    /// </summary>
    public void LoopUntilInput(JsValue body)
    {
        var start = Cursor;
        body.Call();
        if (Cursor <= start)
            throw new ScriptException("loopUntilInput() needs a body that has a duration. Add a play() or a wait() to the body.");
        _recorder.AddMark(new Mark(MarkKind.Loop, Cursor, start));
    }

    internal static SKColor Color(string text) => ScriptHost.Color(text);

    /// <summary>Reads the spans option of a text node: a list of objects with start, end, fill and bold.</summary>
    private static TextSpan[] Spans(JsValue? options, string text)
    {
        if (options is null || !options.IsObject() || options.AsObject().Get("spans") is not { } list || !list.IsArray()) return [];
        if (ScriptHost.Number(options, "width", 0) > 0)
            throw new ScriptException("A text node with spans cannot have a width, because a line that goes on to a new line changes the positions in the text.");
        var spans = list.AsArray().Select(item =>
        {
            var (start, end) = ((int)ScriptHost.Number(item, "start", -1), (int)ScriptHost.Number(item, "end", -1));
            if (start < 0 || end <= start || end > text.Length)
                throw new ScriptException($"A span needs a start and an end in the text, with the end after the start. The text has {text.Length} characters.");
            var fill = ScriptHost.Text(item, "fill", "");
            if (fill.Length > 0) Color(fill);
            return new TextSpan(start, end, fill.Length > 0 ? fill : null, ScriptHost.Flag(item, "bold", false));
        }).OrderBy(span => span.Start).ToArray();
        for (var i = 1; i < spans.Length; i++)
            if (spans[i].Start < spans[i - 1].End) throw new ScriptException("Two spans of a text node cannot hold the same character.");
        return spans;
    }

    /// <summary>Reads the shadow option: an object with x, y, blur, color and opacity, each with a default.</summary>
    private static Shadow? Shadow(JsValue? options)
    {
        if (options is null || !options.IsObject() || options.AsObject().Get("shadow") is not { } value || !value.IsObject()) return null;
        var color = ScriptHost.Text(value, "color", "#000000");
        Color(color);
        return new Shadow(ScriptHost.Number(value, "x", 0), ScriptHost.Number(value, "y", 12), Math.Max(0, ScriptHost.Number(value, "blur", 30)),
            color, Math.Clamp(ScriptHost.Number(value, "opacity", 0.5), 0, 1));
    }

    private NodeHandle Add(NodeKind kind, string text, JsValue? options, string source = "", MediaInfo? media = null, Node? parent = null,
        (string Language, Dictionary<string, string> Theme)? code = null, IReadOnlyList<TextSpan>? spans = null, Timeline? inner = null)
    {
        // A text reads the marks of a rich text. A code node, a text in the code typeface and a text with its own spans do not.
        var marked = false;
        if (kind == NodeKind.Text && code is null && spans is null && RichText.HasMarks(text) && ScriptHost.Flag(options, "rich", true)
            && !ScriptHost.Flag(options, "mono", false) && !(options is not null && options.IsObject() && options.AsObject().HasProperty("spans")))
        {
            var (plain, rich) = RichText.Parse(text);
            foreach (var span in rich)
                if (span.Fill is { } color) Color(color);
            (text, spans, marked) = (plain, rich.Count > 0 ? rich : null, rich.Count > 0);
        }
        // Only a group has a clip: it cuts the nodes of the group.
        var clip = options is not null && options.IsObject() && options.AsObject().Get("clip") is { } cut && cut.IsObject() ? cut : null;
        if (clip is not null && kind != NodeKind.Group)
            throw new ScriptException("Only a group has a clip. Put the node into a group: s.group({ clip: { width: 600, height: 300 } }).");
        double width = ScriptHost.Number(options, "width", double.NaN), height = ScriptHost.Number(options, "height", double.NaN);
        if (media is not null)
        {
            var shape = (double)media.Width / media.Height;
            if (double.IsNaN(width)) width = double.IsNaN(height) ? media.Width : height * shape;
            if (double.IsNaN(height)) height = width / shape;
        }

        var sourceStart = ScriptHost.Number(options, "start", 0);
        var sourceEnd = ScriptHost.Number(options, "end", media?.Duration ?? 0);
        if (kind == NodeKind.Video && (sourceStart < 0 || sourceEnd <= sourceStart))
            throw new ScriptException("video() needs a start of zero or more, and an end that is after the start.");

        var fill = ScriptHost.Text(options, "fill", "#ffffff");
        if (fill != Node.NoFill) Color(fill);
        var stroke = ScriptHost.Text(options, "stroke", "");
        if (stroke.Length > 0) Color(stroke);
        double x1 = ScriptHost.Number(options, "x1", 0), y1 = ScriptHost.Number(options, "y1", 0);
        var points = new List<(double X, double Y)> { (ScriptHost.Number(options, "x2", x1) - x1, ScriptHost.Number(options, "y2", y1) - y1) };
        if (kind == NodeKind.Line && options is not null && options.IsObject() && options.AsObject().Get("points") is { } list && list.IsArray())
        {
            var absolute = list.AsArray().Select(point => point.IsArray() && point.AsArray().Length == 2
                ? (X: TypeConverter.ToNumber(point.AsArray()[0]), Y: TypeConverter.ToNumber(point.AsArray()[1]))
                : throw new ScriptException("Each point of a line is a list of two numbers, for example points: [[0, 0], [100, 0], [100, 50]].")).ToArray();
            if (absolute.Length < 2) throw new ScriptException("A line needs two points or more.");
            (x1, y1) = absolute[0];
            points = [.. absolute.Skip(1).Select(point => (point.X - x1, point.Y - y1))];
        }
        var anchor = ScriptHost.Text(options, "anchor", "center");
        var (anchorX, anchorY) = anchor switch
        {
            "center" => (0, 0),
            "left" => (-1, 0),
            "right" => (1, 0),
            "top" => (0, -1),
            "bottom" => (0, 1),
            "top-left" => (-1, -1),
            "top-right" => (1, -1),
            "bottom-left" => (-1, 1),
            "bottom-right" => (1, 1),
            _ => throw new ScriptException($"The anchor \"{anchor}\" is not valid. Use center, left, right, top, bottom, top-left, top-right, bottom-left or bottom-right."),
        };

        var (line, origin) = _recorder.Location();
        var node = new Node
        {
            Line = line,
            Origin = origin,
            Id = ScriptHost.Text(options, "id", ""),
            Kind = kind,
            Parent = parent,
            Camera = parent is null && !ScriptHost.Flag(options, "fixed", false) ? CameraNode : null,
            Text = text,
            Width = double.IsNaN(width) ? (kind == NodeKind.Text ? 0 : 100) : width,
            Height = double.IsNaN(height) ? 100 : height,
            Start = Cursor,
            Source = source,
            SourceStart = sourceStart,
            SourceEnd = sourceEnd,
            Loop = ScriptHost.Flag(options, "loop", false),
            Ambient = ScriptHost.Flag(options, "ambient", false),
            Size = ScriptHost.Number(options, "size", 48),
            Fill = fill,
            Only = ScriptHost.Text(options, "only", "") switch
            {
                "" => NodeOnly.Both,
                "live" => NodeOnly.Live,
                "video" => NodeOnly.Video,
                var other => throw new ScriptException($"The only \"{other}\" is not valid. Use live or video."),
            },
            Gradient = ScriptHost.Colors(options, "gradient"),
            GradientAngle = ScriptHost.Number(options, "gradientAngle", 90),
            Radial = ScriptHost.Flag(options, "radial", false),
            Shadow = Shadow(options),
            BackdropBlur = ScriptHost.Number(options, "backdropBlur", 0),
            Blend = ScriptHost.Text(options, "blend", "normal") switch
            {
                "normal" => "",
                var mode when Node.Blends.Contains(mode) => mode,
                var other => throw new ScriptException($"The blend \"{other}\" does not exist. Use normal, {string.Join(", ", Node.Blends)}."),
            },
            Effect = Effects.Read(ScriptHost.Text(options, "effect", "")),
            When = options is not null && options.IsObject() && options.AsObject().Get("when") is { } when && when.IsObject() ? StateTests(when, "the when option") : null,
            Inner = inner,
            Clip = clip is null ? null : new ClipShape(ScriptHost.Number(clip, "radius", 0), ScriptHost.Flag(clip, "ellipse", false)),
            Radius = ScriptHost.Number(options, "radius", 0),
            Stroke = stroke,
            StrokeWidth = ScriptHost.Number(options, kind == NodeKind.Line ? "thickness" : "strokeWidth", kind == NodeKind.Line || stroke.Length > 0 ? 4 : 0),
            Points = points,
            AnchorX = anchorX,
            AnchorY = anchorY,
            Arrow = ScriptHost.Flag(options, "arrow", false),
            Font = kind == NodeKind.Text && ScriptHost.Text(options, "font", "") is { Length: > 0 } font ? _recorder.AssetPath(font) : "",
            Bold = ScriptHost.Flag(options, "bold", false),
            Spans = spans ?? (code is { } syntax ? Syntax.Spans(text, syntax.Language, syntax.Theme) : kind == NodeKind.Text ? Spans(options, text) : []),
            // The lines of a code change and of a terminal come with their spans, and they are code.
            Mono = ScriptHost.Flag(options, "mono", code is not null || spans is not null && !marked),
            Align = (kind == NodeKind.Text ? ScriptHost.Text(options, "align", code is not null ? "left" : "center") : "center") switch
            {
                "center" => TextAlign.Center,
                "left" => TextAlign.Left,
                "right" => TextAlign.Right,
                var other => throw new ScriptException($"The align \"{other}\" is not valid. Use left, center or right."),
            },
            LineHeight = ScriptHost.Number(options, "lineHeight", code is not null ? 1.5 : 1.25),
        };
        foreach (var property in node.Tracks.Keys.ToArray())
            node.Tracks[property] = new Track(ScriptHost.Number(options, property, node.Tracks[property].Initial));
        // The strength of an effect is a track, thus an animation brings the effect in and out.
        if (node.Effect.Length > 0) node.Tracks[Effects.Track] = new Track(ScriptHost.Number(options, "effectValue", 1));
        // The shape that cuts a group has its own tracks, thus an animation changes its place and its size.
        if (clip is not null)
        {
            double clipWidth = ScriptHost.Number(clip, "width", 0), clipHeight = ScriptHost.Number(clip, "height", 0);
            if (clipWidth < 0 || clipHeight < 0) throw new ScriptException("The clip of a group needs a width and a height of zero or more.");
            node.Tracks[Node.ClipX] = new Track(ScriptHost.Number(clip, "x", 0));
            node.Tracks[Node.ClipY] = new Track(ScriptHost.Number(clip, "y", 0));
            node.Tracks[Node.ClipWidth] = new Track(clipWidth);
            node.Tracks[Node.ClipHeight] = new Track(clipHeight);
        }
        // The size and the color are options with their own rules, and their tracks start at those values.
        var type = NodeType.For(kind);
        if (type.HasSize)
        {
            node.Tracks[Node.WidthTrack] = new Track(node.Width);
            node.Tracks[Node.HeightTrack] = new Track(node.Height);
            var edge = stroke.Length > 0 ? Color(stroke) : SKColors.White;
            node.Tracks[Node.StrokeRed] = new Track(edge.Red);
            node.Tracks[Node.StrokeGreen] = new Track(edge.Green);
            node.Tracks[Node.StrokeBlue] = new Track(edge.Blue);
        }
        if (type.HasFill)
        {
            var color = fill == Node.NoFill ? SKColors.White : Color(fill);
            node.Tracks[Node.FillRed] = new Track(color.Red);
            node.Tracks[Node.FillGreen] = new Track(color.Green);
            node.Tracks[Node.FillBlue] = new Track(color.Blue);
        }
        if (kind == NodeKind.Line)
        {
            node.Tracks[Node.X] = new Track(x1);
            node.Tracks[Node.Y] = new Track(y1);
        }
        Nodes.Add(node);
        return new NodeHandle(node, this, _recorder.Engine);
    }
}

/// <summary>The object that a script gets for one node.</summary>
public class NodeHandle
{
    private readonly Node _node;

    internal Node Node => _node;

    private readonly Engine _engine;
    private protected readonly SceneRecorder _scene;

    private protected Engine Engine => _engine;

    internal NodeHandle(Node node, SceneRecorder scene, Engine engine)
    {
        _node = node;
        _scene = scene;
        _engine = engine;
    }

    /// <summary>
    /// The box of one line of a text node, as an object with the x and the y of its center, its width and its
    /// height. A rectangle that gets this object covers the line.
    /// </summary>
    public JsValue LineBox(int index)
    {
        var (block, widths) = Measure();
        if (index < 0 || index >= block.Lines.Count)
            throw new ScriptException($"lineBox({index}) is not valid, because the text has {block.Lines.Count} lines. The first line is 0.");
        var y = _node.Tracks[Node.Y].Initial - block.Height / 2 + (index + 0.5) * block.LineHeight;
        return Box(widths[index], block.LineHeight, y);
    }

    /// <summary>
    /// The box of the node in the space of its parent, as an object with the x and the y of its center, its width
    /// and its height. A rectangle with the same parent that gets this object covers the node.
    /// </summary>
    public JsValue Box() => Box(Layout.Box(_node, _scene.Nodes, _node.Start));

    /// <summary>
    /// The box of the node in the space of the scene. A line between two nodes of different groups uses these boxes.
    /// The box does not follow a scale or a rotation of a group.
    /// </summary>
    public JsValue SceneBox()
    {
        var box = Layout.Box(_node, _scene.Nodes, _node.Start);
        for (var parent = _node.Parent; parent is not null; parent = parent.Parent)
            box.Offset((float)parent.Tracks[Node.X].Initial, (float)parent.Tracks[Node.Y].Initial);
        return Box(box);
    }

    private JsValue Box(SkiaSharp.SKRect rect)
    {
        var box = new JsObject(_engine);
        box.Set("x", rect.MidX);
        box.Set("y", rect.MidY);
        box.Set("width", rect.Width);
        box.Set("height", rect.Height);
        return box;
    }

    /// <summary>The value of the reveal property that shows the given number of lines of a text node.</summary>
    public double RevealFor(int lines)
    {
        var (block, _) = Measure();
        var total = block.Lines.Sum(line => line.Length);
        return total == 0 ? 1 : Math.Clamp((double)block.Lines.Take(lines).Sum(line => line.Length) / total, 0, 1);
    }

    private (TextBlock Block, float[] Widths) Measure()
    {
        if (_node.Kind != NodeKind.Text) throw new ScriptException("Only a text node has lines and a measured box.");
        using var font = Fonts.For(_node);
        var block = TextLayout.Of(_node, font);
        return (block, [.. block.Lines.Select(line => font.MeasureText(line))]);
    }

    private JsValue Box(double width, double height, double y)
    {
        var x = _node.Tracks[Node.X].Initial + _node.Align switch
        {
            TextAlign.Left => width / 2,
            TextAlign.Right => -width / 2,
            _ => 0,
        };
        var box = new JsObject(_engine);
        box.Set("x", x);
        box.Set("y", y);
        box.Set("width", width);
        box.Set("height", height);
        return box;
    }

    /// <summary>The name of the track for a property name of the script.</summary>
    private protected virtual string Property(string name) => name;

    /// <summary>The number of straight parts for each second of a move along a curve.</summary>
    private const int PathParts = 30;

    /// <summary>
    /// Makes an animation that moves the node along a smooth curve. The curve starts at the position of the node
    /// and goes through each point. The node has the same speed on all of the curve, and the easing changes that speed.
    /// </summary>
    public Animation Along(JsValue points, double duration = 1, string easing = "easeInOutCubic")
    {
        if (!points.IsArray() || points.AsArray().Length == 0)
            throw new ScriptException("along() needs a list of points, for example [{ x: 400, y: 200 }, { x: 800, y: 500 }].");
        if (duration <= 0) throw new ScriptException("along() needs a duration of more than zero.");
        var ease = Easing.Named(easing);
        var through = points.AsArray().Select(point => point.IsObject() && point.AsObject() is var o && o.Get("x").IsNumber() && o.Get("y").IsNumber()
            ? (X: o.Get("x").AsNumber(), Y: o.Get("y").AsNumber())
            : throw new ScriptException("Each point of along() needs an x and a y, for example { x: 400, y: 200 }.")).ToArray();

        return new Animation(duration, start =>
        {
            (double X, double Y)[] all = [(_node.Latest[Node.X], _node.Latest[Node.Y]), .. through];
            // Many points on the curve, each with its distance from the start of the curve.
            var curve = new List<(double X, double Y, double Length)> { (all[0].X, all[0].Y, 0) };
            for (var i = 0; i < all.Length - 1; i++)
            {
                var (p0, p1, p2, p3) = (all[Math.Max(0, i - 1)], all[i], all[i + 1], all[Math.Min(all.Length - 1, i + 2)]);
                for (var step = 1; step <= 40; step++)
                {
                    double t = step / 40.0, x = Spline(p0.X, p1.X, p2.X, p3.X, t), y = Spline(p0.Y, p1.Y, p2.Y, p3.Y, t);
                    curve.Add((x, y, curve[^1].Length + Math.Sqrt(Math.Pow(x - curve[^1].X, 2) + Math.Pow(y - curve[^1].Y, 2))));
                }
            }

            (double X, double Y) At(double part)
            {
                var length = part * curve[^1].Length;
                var index = Math.Clamp(curve.FindIndex(c => c.Length >= length), 1, curve.Count - 1);
                var (a, b) = (curve[index - 1], curve[index]);
                var along = b.Length > a.Length ? (length - a.Length) / (b.Length - a.Length) : 0;
                return (a.X + (b.X - a.X) * along, a.Y + (b.Y - a.Y) * along);
            }

            // The move is a sequence of short straight parts, thus a bundle and the renderer need no curve.
            var parts = Math.Max(2, (int)Math.Ceiling(duration * PathParts));
            var from = At(0);
            for (var i = 1; i <= parts; i++)
            {
                var to = At(Math.Clamp(ease((double)i / parts), 0, 1));
                double t0 = start + duration * (i - 1) / parts, t1 = start + duration * i / parts;
                _node.Tracks[Node.X].Add(new Segment(t0, t1, from.X, to.X, "linear"));
                _node.Tracks[Node.Y].Add(new Segment(t0, t1, from.Y, to.Y, "linear"));
                from = to;
            }
            (_node.Latest[Node.X], _node.Latest[Node.Y]) = all[^1];
        });

        // The value of a Catmull-Rom curve between the second point and the third point.
        static double Spline(double a, double b, double c, double d, double t) =>
            0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
    }

    /// <summary>Makes an animation that changes the given properties to new values during the duration.</summary>
    /// <summary>
    /// The place of the node in the frame at a time: the x and the y of its position, its rotation in degrees and
    /// its scale, with its groups, the camera of its scene and each animation that the script made until now.
    /// </summary>
    public JsValue At(double time)
    {
        var result = new JsObject(_engine);
        var matrix = Geometry.Projection(_scene.Frame, Geometry.World(_node, time)) ?? SkiaSharp.SKMatrix.Identity;
        var (origin, right) = (matrix.MapPoint(0, 0), matrix.MapPoint(1, 0));
        result.Set("x", Math.Round(origin.X, 3));
        result.Set("y", Math.Round(origin.Y, 3));
        result.Set("rotation", Math.Round(Math.Atan2(right.Y - origin.Y, right.X - origin.X) * 180 / Math.PI, 3));
        result.Set("scale", Math.Round(Math.Sqrt(Math.Pow(right.X - origin.X, 2) + Math.Pow(right.Y - origin.Y, 2)), 4));
        return result;
    }

    /// <summary>
    /// Changes a point of the frame into a point of the space of this node at a time: the space in which the nodes
    /// of a group have their positions. A character uses it to turn an arm to a thing in the frame.
    /// </summary>
    public JsValue ToLocal(double x, double y, double time)
    {
        var result = new JsObject(_engine);
        var matrix = Geometry.Projection(_scene.Frame, Geometry.World(_node, time)) ?? SkiaSharp.SKMatrix.Identity;
        var point = matrix.TryInvert(out var inverse) ? inverse.MapPoint((float)x, (float)y) : new SkiaSharp.SKPoint((float)x, (float)y);
        result.Set("x", Math.Round(point.X, 3));
        result.Set("y", Math.Round(point.Y, 3));
        return result;
    }

    /// <summary>
    /// Writes values of properties at a time. A tick of a character writes a value for each frame, and the value
    /// changes in a straight line between two frames. After a longer time with no write, the value stays and then
    /// changes at the time of the write, thus an event that writes a value one time gives a step.
    /// </summary>
    public void Set(JsValue properties, double time)
    {
        if (!properties.IsObject()) throw new ScriptException("set() needs an object of properties and a time, for example node.set({ rotation: 30 }, time).");
        foreach (var (key, value) in properties.AsObject().GetOwnProperties())
        {
            var name = Property(key.ToString());
            if (!_node.Tracks.ContainsKey(name) || Node.ColorTracks.Contains(name))
                throw new ScriptException($"The property \"{name}\" of this node cannot change with time. Use {string.Join(", ", _node.Tracks.Keys.Where(k => !Node.ColorTracks.Contains(k)))}.");
            var target = TypeConverter.ToNumber(value.Value);
            if (double.IsNaN(target) || double.IsInfinity(target)) throw new ScriptException($"set() got a value for \"{name}\" that is not a number.");
            if (_node.Written.TryGetValue(name, out var before))
            {
                // A value that did not change needs no segment. The next change then starts at this time.
                var near = time - before.Time <= 1.5 / _scene.Frame.Fps;
                if (target != before.Value) _node.Tracks[name].Add(new Segment(near ? before.Time : time, Math.Max(before.Time, time), before.Value, target, "linear"));
            }
            else if (target != _node.Latest[name])
                _node.Tracks[name].Add(new Segment(time, time, _node.Latest[name], target, "linear"));
            _node.Written[name] = (time, target);
            _node.Latest[name] = target;
        }
    }

    /// <summary>
    /// Makes an animation that starts at the given values and ends at the values that the node has now. The node
    /// shows the given values from the start of its scene, if no earlier animation changed them.
    /// </summary>
    public Animation From(JsValue properties, double duration = 0.5, string easing = "easeOutCubic")
    {
        if (!properties.IsObject()) throw new ScriptException("from() needs an object of properties, for example { opacity: 0, y: 600 }.");
        if (duration < 0) throw new ScriptException("from() needs a duration of zero or more.");
        Easing.Named(easing);
        var starts = new Dictionary<string, double>();
        foreach (var (key, value) in properties.AsObject().GetOwnProperties())
        {
            var name = Property(key.ToString());
            if (!_node.Tracks.ContainsKey(name) || Node.ColorTracks.Contains(name))
                throw new ScriptException($"The property \"{name}\" of this node cannot start from a value. Use {string.Join(", ", _node.Tracks.Keys.Where(k => !Node.ColorTracks.Contains(k)))}.");
            starts[name] = TypeConverter.ToNumber(value.Value);
        }
        return From(starts, duration, easing);
    }

    internal Animation From(Dictionary<string, double> starts, double duration, string easing) => new(duration, start =>
    {
        foreach (var (name, from) in starts)
        {
            var end = _node.Latest[name];
            // A track with no animation gets the value as its first value, thus the node has it before the animation.
            if (_node.Tracks[name].Segments.Count == 0) _node.Tracks[name] = new Track(from);
            else _node.Tracks[name].Add(new Segment(start, start, end, from, "linear"));
            _node.Tracks[name].Add(new Segment(start, start + duration, from, end, easing));
        }
    });

    public Animation To(JsValue properties, double duration = 0, string easing = "easeInOutCubic")
    {
        if (!properties.IsObject()) throw new ScriptException("to() needs an object of properties, for example { opacity: 1 }.");
        if (duration < 0) throw new ScriptException("to() needs a duration of zero or more.");
        Easing.Named(easing);
        var targets = new Dictionary<string, double>();
        foreach (var (key, value) in properties.AsObject().GetOwnProperties())
        {
            var name = Property(key.ToString());
            var type = NodeType.For(_node.Kind);
            var names = _node.Tracks.Keys.Where(k => !Node.ColorTracks.Contains(k)).Concat(type.HasFill ? ["fill"] : []).Concat(type.HasSize ? ["stroke"] : []);
            if (name is "fill" && type.HasFill || name is "stroke" && type.HasSize)
            {
                // A color changes as three numbers: its red, green and blue parts.
                var color = SceneRecorder.Color(TypeConverter.ToString(value.Value));
                targets[name == "fill" ? Node.FillRed : Node.StrokeRed] = color.Red;
                targets[name == "fill" ? Node.FillGreen : Node.StrokeGreen] = color.Green;
                targets[name == "fill" ? Node.FillBlue : Node.StrokeBlue] = color.Blue;
                continue;
            }
            if (!_node.Tracks.ContainsKey(name) || Node.ColorTracks.Contains(name))
                throw new ScriptException($"The property \"{name}\" of this node cannot change with time. Use {string.Join(", ", names)}.");
            targets[name] = TypeConverter.ToNumber(value.Value);
        }
        return ToValues(targets, duration, easing);
    }

    internal Animation ToValues(Dictionary<string, double> targets, double duration, string easing) => new(duration, start =>
    {
        foreach (var (name, target) in targets)
        {
            _node.Tracks[name].Add(new Segment(start, start + duration, _node.Latest[name], target, easing));
            _node.Latest[name] = target;
        }
    });
}

/// <summary>
/// The object that a script gets for code that changes. It is a group, and each line of the code is a node of the
/// group. The top of the first version stays at its place while the code gets longer or shorter.
/// </summary>
public sealed class CodeChangeHandle : NodeHandle
{
    private readonly string[] _versions;
    private readonly JsValue? _options;
    private readonly string _language;
    private readonly string _mark;
    private readonly double _lineHeight;
    private readonly double _top;
    private readonly float _width;
    private List<(string Text, NodeHandle Node)> _lines = [];
    private List<NodeHandle> _marks = [];
    private int _version;

    internal CodeChangeHandle(SceneRecorder scene, Node node, Engine engine, string[] versions, JsValue? options) : base(node, scene, engine)
    {
        _versions = versions;
        _options = options;
        _language = ScriptHost.Text(options, "language", "js");
        _mark = ScriptHost.Text(options, "mark", "#2c4a2c");
        if (_mark != Limelight.Core.Node.NoFill) ScriptHost.Color(_mark);
        var size = ScriptHost.Number(options, "size", 48);
        _lineHeight = size * ScriptHost.Number(options, "lineHeight", 1.5);

        // The first version is centered on the position of the group, as a code node is.
        var first = Lines(versions[0]);
        _top = -first.Count * _lineHeight / 2;
        using var font = new SkiaSharp.SKFont(Fonts.Mono(ScriptHost.Flag(options, "bold", false)), (float)size);
        _width = versions.SelectMany(version => version.Split('\n')).Select(line => font.MeasureText(line)).DefaultIfEmpty(0).Max();
        for (var i = 0; i < first.Count; i++)
            _lines.Add((first[i].Text, scene.CodeLine(node, first[i].Text, first[i].Spans, options, Row(i), 1)));
    }

    /// <summary>
    /// Makes the animation from the current version to the next version. A line that is in the two versions moves
    /// to its new place. The other lines of the current version fade out, and the new lines fade in with a mark
    /// behind them.
    /// </summary>
    public Animation Next(double seconds = 0.8)
    {
        if (seconds < 0) throw new ScriptException("next() needs a duration of zero or more.");
        if (_version + 1 >= _versions.Length)
            throw new ScriptException($"next() has no more versions. The code has {_versions.Length} versions.");
        var next = Lines(_versions[++_version]);

        // The longest list of lines that are in the two versions in the same sequence.
        var kept = Common([.. _lines.Select(line => line.Text)], [.. next.Select(line => line.Text)]);
        var parts = new List<object>();
        var result = new List<(string Text, NodeHandle Node)>();
        // The marks of the change before this one go away, because their lines are not new now.
        parts.AddRange(_marks.Select(mark => mark.To(Target(("opacity", 0)), seconds * 0.5)));
        _marks = [];
        for (var i = 0; i < _lines.Count; i++)
            if (!kept.Any(pair => pair.Old == i)) parts.Add(_lines[i].Node.To(Target(("opacity", 0)), seconds * 0.5));
        for (var i = 0; i < next.Count; i++)
        {
            var match = kept.FindIndex(pair => pair.New == i);
            if (match >= 0)
            {
                var line = _lines[kept[match].Old];
                parts.Add(line.Node.To(Target(("y", Row(i))), seconds));
                result.Add(line);
                continue;
            }
            if (_mark != Limelight.Core.Node.NoFill)
            {
                var mark = _scene.Rect(Node, Options(("x", _width / 2), ("y", Row(i)), ("width", _width + 24), ("height", _lineHeight), ("radius", 6), ("fill", _mark), ("opacity", 0)));
                parts.Add(mark.To(Target(("opacity", 1)), seconds * 0.5).Delay(seconds * 0.5));
                _marks.Add(mark);
            }
            var added = _scene.CodeLine(Node, next[i].Text, next[i].Spans, _options, Row(i), 0);
            parts.Add(added.To(Target(("opacity", 1)), seconds * 0.5).Delay(seconds * 0.5));
            result.Add((next[i].Text, added));
        }
        _lines = result;
        return _scene.All([.. parts]);
    }

    private double Row(int index) => _top + (index + 0.5) * _lineHeight;

    /// <summary>The lines of a version, each with the spans of the syntax colors for that line.</summary>
    private List<(string Text, IReadOnlyList<TextSpan> Spans)> Lines(string code)
    {
        var spans = Syntax.Spans(code, _language, Theme());
        var lines = new List<(string, IReadOnlyList<TextSpan>)>();
        var start = 0;
        foreach (var line in code.Split('\n'))
        {
            int from = start, to = start + line.Length;
            lines.Add((line, [.. spans.Where(span => span.End > from && span.Start < to)
                .Select(span => span with { Start = Math.Max(span.Start, from) - from, End = Math.Min(span.End, to) - from })]));
            start = to + 1;
        }
        return lines;
    }

    private Dictionary<string, string> Theme()
    {
        var theme = new Dictionary<string, string>();
        if (_options is not null && _options.IsObject() && _options.AsObject().Get("theme") is { } colors && colors.IsObject())
            foreach (var (key, value) in colors.AsObject().GetOwnProperties()) theme[key.ToString()] = TypeConverter.ToString(value.Value);
        return theme;
    }

    /// <summary>The pairs of positions of the lines that are in the two lists in the same sequence.</summary>
    private static List<(int Old, int New)> Common(string[] old, string[] next)
    {
        var length = new int[old.Length + 1, next.Length + 1];
        for (var i = old.Length - 1; i >= 0; i--)
            for (var j = next.Length - 1; j >= 0; j--)
                length[i, j] = old[i] == next[j] ? length[i + 1, j + 1] + 1 : Math.Max(length[i + 1, j], length[i, j + 1]);

        var pairs = new List<(int, int)>();
        for (int i = 0, j = 0; i < old.Length && j < next.Length;)
        {
            if (old[i] == next[j]) pairs.Add((i++, j++));
            else if (length[i + 1, j] >= length[i, j + 1]) i++;
            else j++;
        }
        return pairs;
    }

    private JsValue Target(params (string Name, double Value)[] values) => Options([.. values.Select(v => (v.Name, (object)v.Value))]);

    private JsValue Options(params (string Name, object Value)[] values)
    {
        var options = new JsObject(Engine);
        foreach (var (name, value) in values)
            options.Set(name, value is string text ? (JsValue)text : Convert.ToDouble(value));
        return options;
    }
}

/// <summary>The object that a script gets for the camera of a scene. The zoom of the camera is its scale.</summary>
public sealed class CameraHandle : NodeHandle
{
    private static readonly string[] Names = ["x", "y", "zoom", "rotation"];

    internal CameraHandle(Node node, SceneRecorder scene, Engine engine) : base(node, scene, engine)
    {
    }

    private protected override string Property(string name) => name switch
    {
        "zoom" => Node.Scale,
        _ when Names.Contains(name) => name,
        _ => throw new ScriptException($"The property \"{name}\" is not a property of the camera. Use {string.Join(", ", Names)}."),
    };
}

/// <summary>The object that a script gets for one group. It makes nodes that belong to the group.</summary>
public sealed class GroupHandle : NodeHandle
{
    internal GroupHandle(SceneRecorder scene, Node node, Engine engine) : base(node, scene, engine)
    {
    }

    public NodeHandle Text(string text, JsValue? options = null) => _scene.Text(Node, text, options);

    public NodeHandle Code(string code, JsValue? options = null) => _scene.Code(Node, code, options);

    public CodeChangeHandle CodeChange(JsValue versions, JsValue? options = null) => _scene.CodeChange(Node, versions, options);

    public NodeHandle Rect(JsValue? options = null) => _scene.Rect(Node, options);

    public NodeHandle Ellipse(JsValue? options = null) => _scene.Ellipse(Node, options);

    public NodeHandle Shader(string code, JsValue? options = null) => _scene.Shader(Node, code, options);

    public NodeHandle Formula(string tex, JsValue? options = null) => _scene.Formula(Node, tex, options);

    public GroupHandle Terminal(JsValue session, JsValue? options = null) => _scene.Terminal(Node, session, options);

    public PartsHandle Split(string text, JsValue? options = null) => _scene.Split(Node, text, options);

    public NodeHandle Lottie(string path, JsValue? options = null) => _scene.Lottie(Node, path, options);

    public NodeHandle Particles(JsValue? options = null) => _scene.Particles(Node, options);

    public NodeHandle Embed(JsValue body, JsValue? options = null) => _scene.Embed(Node, body, options);

    public GroupHandle Sprite(JsValue paths, JsValue? options = null) => _scene.Sprite(Node, paths, options);

    public NodeHandle Line(JsValue? options = null) => _scene.Line(Node, options);

    public NodeHandle Image(string path, JsValue? options = null) => _scene.Image(Node, path, options);

    public NodeHandle Video(string path, JsValue? options = null) => _scene.Video(Node, path, options);

    public GroupHandle Group(JsValue? options = null) => _scene.Group(Node, options);

    public GroupHandle Row(JsValue? options = null, JsValue? body = null) => _scene.Container("row", Node, options, body);

    public GroupHandle Column(JsValue? options = null, JsValue? body = null) => _scene.Container("column", Node, options, body);

    public GroupHandle Grid(JsValue? options = null, JsValue? body = null) => _scene.Container("grid", Node, options, body);
}

/// <summary>A text that the script divided into parts. It is a group, and each part is a text node.</summary>
public sealed class PartsHandle : NodeHandle
{
    private readonly IReadOnlyList<NodeHandle> _parts;
    private readonly Engine _owner;

    internal PartsHandle(SceneRecorder scene, Node node, Engine engine, IReadOnlyList<NodeHandle> parts) : base(node, scene, engine)
    {
        _parts = parts;
        _owner = engine;
    }

    /// <summary>The parts, in the sequence of the text.</summary>
    public JsValue Parts => JsValue.FromObject(_owner, _parts.ToArray());

    /// <summary>
    /// Makes an animation that brings each part in, one after the other. Each part starts at the given values and
    /// ends at its own values. The x and the y are distances from the place of the part.
    /// </summary>
    public Animation In(JsValue? from = null, JsValue? options = null) => Each(from, options, arrive: true);

    /// <summary>
    /// Makes an animation that sends each part out, one after the other. Each part ends at the given values. The x
    /// and the y are distances from the place of the part.
    /// </summary>
    public Animation Out(JsValue? to = null, JsValue? options = null) => Each(to, options, arrive: false);

    private Animation Each(JsValue? values, JsValue? options, bool arrive)
    {
        var name = arrive ? "in" : "out";
        double each = ScriptHost.Number(options, "each", 0.04), seconds = ScriptHost.Number(options, "seconds", 0.5);
        var easing = ScriptHost.Text(options, "easing", arrive ? "easeOutCubic" : "easeInCubic");
        var order = ScriptHost.Text(options, "order", "start");
        if (each < 0 || seconds < 0) throw new ScriptException($"{name}() needs an \"each\" time and a \"seconds\" time of zero or more.");
        Easing.Named(easing);
        var count = _parts.Count;
        // The place of each part in the sequence of the starts.
        Func<int, double> rank = order switch
        {
            "start" => i => i,
            "end" => i => count - 1 - i,
            "center" => i => Math.Abs(i - (count - 1) / 2.0),
            "edges" => i => (count - 1) / 2.0 - Math.Abs(i - (count - 1) / 2.0),
            "random" => i => (i * 7919 + 13) % Math.Max(1, count),
            _ => throw new ScriptException($"The order \"{order}\" of {name}() does not exist. Use start, end, center, edges or random."),
        };
        var given = new Dictionary<string, double>();
        if (values is not null && values.IsObject())
            foreach (var (key, value) in values.AsObject().GetOwnProperties()) given[key.ToString()] = TypeConverter.ToNumber(value.Value);
        if (given.Count == 0) given[Node.Opacity] = 0;
        foreach (var key in given.Keys)
            if (key is "layer" or "width" or "height" or "progress" || !Node.Is(key))
                throw new ScriptException($"The property \"{key}\" of {name}() cannot change for a part. Use x, y, z, opacity, scale, rotation, rotationX, rotationY, blur or reveal.");

        var animations = _parts.Select((part, i) =>
        {
            var targets = given.ToDictionary(p => p.Key, p => p.Key is Node.X or Node.Y ? part.Node.Tracks[p.Key].Initial + p.Value : p.Value);
            var delay = rank(i) * each;
            var animation = arrive ? part.From(targets, seconds, easing) : part.ToValues(targets, seconds, easing);
            return (Animation: animation, Delay: delay);
        }).ToArray();
        var total = animations.Length == 0 ? 0 : animations.Max(a => a.Delay) + seconds;
        return new Animation(total, start =>
        {
            foreach (var (animation, delay) in animations) animation.Apply(start + delay);
        });
    }
}

public sealed class Animation
{
    private readonly Action<double> _apply;

    internal Animation(double duration, Action<double> apply)
    {
        Duration = duration;
        _apply = apply;
    }

    internal double Duration { get; }

    internal void Apply(double start) => _apply(start);

    /// <summary>Makes the same animation with a wait before its start. The wait is a part of its duration.</summary>
    public Animation Delay(double seconds)
    {
        if (seconds < 0) throw new ScriptException("delay() needs a time of zero or more.");
        return new Animation(Duration + seconds, start => _apply(start + seconds));
    }
}

/// <summary>
/// Stops a script that runs for too long, for example a script with a loop that has no end. The time in which
/// Limelight makes speech does not count, because that time is not the time of the script.
/// </summary>
internal sealed class ScriptTimeLimit(TimeSpan limit) : Constraint
{
    private readonly System.Diagnostics.Stopwatch _watch = new();

    public override void Reset() => _watch.Restart();

    public override void Check()
    {
        if (_watch.Elapsed > limit)
            throw new ScriptException($"The script ran for more than {limit.TotalSeconds:0} seconds. Look for a loop that has no end.");
    }

    /// <summary>Stops the clock of the limit until the result is disposed.</summary>
    public IDisposable Pause()
    {
        _watch.Stop();
        return new Resume(_watch);
    }

    private sealed class Resume(System.Diagnostics.Stopwatch watch) : IDisposable
    {
        public void Dispose() => watch.Start();
    }
}
