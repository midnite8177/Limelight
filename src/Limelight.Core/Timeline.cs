namespace Limelight.Core;

/// <summary>
/// A loop that plays while the live presentation waits at a mark. The values of the loop are in the tracks of the
/// nodes, at times after the end of each presentation: from the base time, for the length of the loop. At the base
/// time, each node has the value that it has in the frame of the wait, and the loop ends at those values.
/// </summary>
/// <param name="Mark">The time of the hold mark or the choice mark.</param>
/// <param name="Base">The time in the tracks at which the loop starts.</param>
/// <param name="Length">The duration of the loop in seconds.</param>
public sealed record WaitLoop(double Mark, double Base, double Length)
{
    /// <summary>The first base time. No presentation is this long.</summary>
    public const double FirstBase = 1_000_000;

    /// <summary>The time between the base times of two loops.</summary>
    public const double Space = 1000;
}

/// <summary>The shape that cuts the content of a group: a rectangle with a corner radius, or an ellipse.</summary>
public sealed record ClipShape(double Radius, bool Ellipse);

public enum NodeKind { Text, Rect, Ellipse, Image, Video, Group, Line, Shader, Lottie, Particles, Embed }

/// <summary>The output that a node shows in: the two outputs, only the live presentation, or only the linear MP4.</summary>
public enum NodeOnly { Both, Live, Video }

public enum MarkKind { Hold, Loop, Choice, Jump, State }

/// <summary>A change of one variable of the state of a live presentation: a new value, or a number to add.</summary>
public sealed record StateChange(string Name, bool Add, double Value)
{
    public double Apply(double current) => Add ? current + Value : Value;
}

/// <summary>A test of one variable of the state. The test is is, not, atLeast, atMost, moreThan or lessThan.</summary>
public sealed record StateTest(string Name, string Test, double Value)
{
    public static readonly IReadOnlyList<string> Tests = ["is", "not", "atLeast", "atMost", "moreThan", "lessThan"];

    public bool Passes(double current) => Test switch
    {
        "is" => current == Value,
        "not" => current != Value,
        "atLeast" => current >= Value,
        "atMost" => current <= Value,
        "moreThan" => current > Value,
        _ => current < Value,
    };
}

/// <summary>
/// A time where the playback waits for an input from the presenter. At a hold mark, the playback stops. At a loop
/// mark, the playback goes back to the loop start, and it continues after the mark only when the input came.
///
/// At a choice mark, the playback stops until the presenter presses one of the keys of the mark, then it goes to
/// the scene of that key. At a jump mark, the playback goes to the target scene immediately.
///
/// A state mark changes variables of the state when the playback passes it, and it does not stop the playback.
/// A key of a choice mark can also change variables, and a jump mark can have a condition: the playback then goes
/// to the target scene only if each test of the condition passes.
/// </summary>
public sealed record Mark(
    MarkKind Kind,
    double Time,
    double? LoopStart = null,
    IReadOnlyDictionary<string, string>? Choices = null,
    string? Target = null,
    IReadOnlyList<StateChange>? Changes = null,
    IReadOnlyDictionary<string, IReadOnlyList<StateChange>>? ChoiceChanges = null,
    IReadOnlyList<StateTest>? Condition = null,
    // True for a state mark at the end of its scene. Its time is also the start of the scene that follows, but
    // it is not a part of that scene.
    bool AtEnd = false);

/// <summary>
/// A text for the presenter, from a start time to an end time. Only the presenter view shows it. The audience does
/// not see it, and the MP4 does not hold it.
/// </summary>
/// <param name="AfterWait">
/// True if the script made the note after a hold mark or a choice mark at the same time. The note is then for the
/// part after the wait, and the note before it stays while the playback waits.
/// </param>
public sealed record Note(string Text, double Start, double End, bool AfterWait = false);

/// <summary>
/// A question to the viewer of a presentation that plays for one person. The playback waits at its time, as at a
/// hold mark. A question has one kind: a list of options, a scale of numbers, a short text, or a form in HTML.
/// </summary>
/// <param name="Name">The name of the question, which the answer has.</param>
/// <param name="Time">The time of the hold mark of the question.</param>
/// <param name="Prompt">The text of the question for the viewer.</param>
/// <param name="Options">The options, or an empty list.</param>
/// <param name="Many">True if the viewer can select more than one option.</param>
/// <param name="Scale">The largest number of a scale that starts at 1, or zero.</param>
/// <param name="Line">The line of the script that made the question, or zero.</param>
/// <param name="Html">The HTML of a form that the script made for the question, or an empty text.</param>
public sealed record Question(string Name, double Time, string Prompt, IReadOnlyList<string> Options, bool Many = false, int Scale = 0, int Line = 0, string Html = "")
{
    /// <summary>The kind of the answer: options, scale, text, or html for a form of the script.</summary>
    public string Kind => Html.Length > 0 ? "html" : Options.Count > 0 ? "options" : Scale > 0 ? "scale" : "text";
}

/// <summary>A shadow below a node: its offset and its blur in pixels, its color, and its opacity from 0 to 1.</summary>
public sealed record Shadow(double X, double Y, double Blur, string Color, double Opacity);

/// <summary>One change of a property value between two times.</summary>
public sealed record Segment(double Start, double End, double From, double To, string Easing)
{
    public Func<double, double> Ease { get; } = Limelight.Core.Easing.Named(Easing);
}

/// <summary>A property value that changes with time.</summary>
public sealed class Track(double initial)
{
    private readonly List<Segment> _segments = [];

    public double Initial { get; } = initial;

    public IReadOnlyList<Segment> Segments => _segments;

    /// <summary>
    /// Adds a segment. The segments stay in the sequence of their start times. A cue of a say call adds a segment
    /// at the time of its word, which can be before a segment that the script added earlier.
    /// </summary>
    public void Add(Segment segment)
    {
        var index = _segments.Count;
        while (index > 0 && _segments[index - 1].Start > segment.Start) index--;
        _segments.Insert(index, segment);
        _latestEnd = null;
    }

    /// <summary>For each segment, the latest end time of it and of all the segments before it.</summary>
    private double[]? _latestEnd;

    public double At(double time)
    {
        var value = Initial;
        // A track that a character writes for each frame has thousands of segments. The search jumps over the
        // segments that ended before the time: the first segment that can change the result is the first one
        // whose latest end is after the time.
        var ends = _latestEnd;
        if (ends is null)
        {
            ends = new double[_segments.Count];
            for (var i = 0; i < ends.Length; i++) ends[i] = Math.Max(i > 0 ? ends[i - 1] : double.NegativeInfinity, _segments[i].End);
            _latestEnd = ends;
        }
        int low = 0, high = ends.Length;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (ends[middle] <= time) low = middle + 1;
            else high = middle;
        }
        if (low > 0) value = _segments[low - 1].To;
        for (var index = low; index < _segments.Count; index++)
        {
            var s = _segments[index];
            if (time < s.Start) break;
            if (time >= s.End || s.End <= s.Start) { value = s.To; continue; }
            var u = (time - s.Start) / (s.End - s.Start);
            return s.From + (s.To - s.From) * s.Ease(u);
        }
        return value;
    }
}

public sealed class Node
{
    public const string X = "x", Y = "y", Z = "z", Opacity = "opacity", Scale = "scale";
    public const string Rotation = "rotation", RotationX = "rotationX", RotationY = "rotationY";
    public const string WidthTrack = "width", HeightTrack = "height", Progress = "progress";
    public const string FillRed = "fillRed", FillGreen = "fillGreen", FillBlue = "fillBlue";
    public const string StrokeRed = "strokeRed", StrokeGreen = "strokeGreen", StrokeBlue = "strokeBlue";
    public const string Reveal = "reveal", Blur = "blur", ShaderValue = "value", Layer = "layer";

    /// <summary>The tracks that hold the parts of a color. A script changes them through the fill and the stroke.</summary>
    public static readonly IReadOnlySet<string> ColorTracks = new HashSet<string> { FillRed, FillGreen, FillBlue, StrokeRed, StrokeGreen, StrokeBlue };

    /// <summary>The value of the fill option for a node that has only an outline.</summary>
    public const string NoFill = "none";

    /// <summary>True if a name is the name of a property that each node has and that an animation changes.</summary>
    public static bool Is(string name) => name is X or Y or Z or Opacity or Scale or Rotation or RotationX or RotationY or Blur or Layer or Reveal;

    public required NodeKind Kind { get; init; }

    /// <summary>
    /// The group that holds the node, or null. The position and the rotation of a node in a group are relative to
    /// the group, and the group draws its nodes from the farthest to the nearest.
    /// </summary>
    public Node? Parent { get; init; }

    /// <summary>
    /// The camera of the scene, for a node that is not in a group and that follows the camera. A node with no camera
    /// keeps its place in the frame while the camera moves.
    /// </summary>
    public Node? Camera { get; init; }

    /// <summary>The line of the script whose code made the node, or zero. A bundle does not hold it.</summary>
    public int Line { get; init; }

    /// <summary>The file and the line that made the node, if that code is in a file that the script imports. If not, an empty text.</summary>
    public string Origin { get; init; } = "";

    /// <summary>
    /// The name that the node shares with a node of the scene before its scene, or an empty text. A node with such
    /// a name moves from the place of that other node at the start of its scene.
    /// </summary>
    public string Id { get; init; } = "";

    /// <summary>The text of a text node, or the shader code of a shader node.</summary>
    public string Text { get; init; } = "";
    /// <summary>The width of the node. For a text node, it is the width where the text goes on to a new line, or zero.</summary>
    public double Width { get; init; }
    public double Height { get; init; }
    public double Size { get; init; } = 48;
    public string Fill { get; init; } = "#ffffff";

    /// <summary>The full path of the font file of a text node. An empty value selects the default typeface.</summary>
    public string Font { get; init; } = "";

    public bool Bold { get; init; }

    /// <summary>
    /// The output that the node shows in. Text for the presenter, such as the key of a choice, shows only in the
    /// live presentation.
    /// </summary>
    public NodeOnly Only { get; init; }

    /// <summary>
    /// The colors of a gradient fill, from its start to its end. With less than two colors, the node has its fill color.
    /// </summary>
    public IReadOnlyList<string> Gradient { get; init; } = [];

    /// <summary>The direction of a gradient in degrees: 0 goes from the left to the right, and 90 from the top to the bottom.</summary>
    public double GradientAngle { get; init; }

    /// <summary>True for a gradient that goes from the center of the node to its edge.</summary>
    public bool Radial { get; init; }

    /// <summary>The shadow of the node, or null.</summary>
    public Shadow? Shadow { get; init; }

    /// <summary>The blur, in pixels, of the picture below a rectangle, for a panel of frosted glass.</summary>
    public double BackdropBlur { get; init; }

    /// <summary>The radius of the corners of a rectangle, in pixels.</summary>
    public double Radius { get; init; }

    /// <summary>The color of the outline of a rectangle or an ellipse. An empty value gives no outline.</summary>
    public string Stroke { get; init; } = "";

    /// <summary>The width of the outline, and the thickness of a line node, in pixels.</summary>
    public double StrokeWidth { get; init; }

    /// <summary>
    /// The points of a line node after its start, relative to its position, which is its start. A line from one
    /// point to a different point has one entry.
    /// </summary>
    public IReadOnlyList<(double X, double Y)> Points { get; init; } = [];

    /// <summary>
    /// The point of a rectangle, an ellipse, an image or a video that is at its position: -1 is the left edge or the
    /// top edge, 0 is the center, and 1 is the right edge or the bottom edge. The scale and the rotation use that point.
    /// </summary>
    public int AnchorX { get; init; }
    public int AnchorY { get; init; }

    /// <summary>True if a line node has an arrow head at its end.</summary>
    public bool Arrow { get; init; }

    /// <summary>The parts of a text node that have their own color or weight. They do not overlap.</summary>
    public IReadOnlyList<TextSpan> Spans { get; init; } = [];

    /// <summary>True if a text node with no font file uses the monospace typeface, for code.</summary>
    public bool Mono { get; init; }

    /// <summary>
    /// The way the colors of the node mix with the picture below it: add, screen, multiply, overlay, lighten or
    /// darken. An empty text is the usual way, in which the node covers the picture.
    /// </summary>
    public string Blend { get; init; } = "";

    /// <summary>The names of the blend modes.</summary>
    public static readonly IReadOnlyList<string> Blends = ["add", "screen", "multiply", "overlay", "lighten", "darken"];

    /// <summary>The time and the value of the last value that a script wrote to each track with the set function.</summary>
    internal Dictionary<string, (double Time, double Value)> Written { get; } = [];

    /// <summary>
    /// True for a group that shows only one of its nodes: the node whose place in the group is the value of the
    /// "frame" track. The mouth of a character is such a group of pictures.
    /// </summary>
    public bool Sprite { get; set; }

    public const string Frame = "frame";

    /// <summary>
    /// The condition on the state of a live presentation for the node, or null. The node shows only if each test
    /// passes. A group with a condition shows or hides all its nodes.
    /// </summary>
    public IReadOnlyList<StateTest>? When { get; init; }

    /// <summary>The timeline of the scene that an embed node plays, with that one scene. Null for each other node.</summary>
    public Timeline? Inner { get; init; }

    /// <summary>
    /// The effect that a shader draws from the picture of the node: a name, shader code, or an empty text. The
    /// "effect" track of the node holds its strength.
    /// </summary>
    public string Effect { get; init; } = "";

    /// <summary>
    /// The shape that cuts the content of a group, or null. The shape is a rectangle around the clipX and the clipY
    /// of the group with its clipWidth and its clipHeight, which are tracks of the group.
    /// </summary>
    public ClipShape? Clip { get; init; }

    public const string ClipX = "clipX", ClipY = "clipY", ClipWidth = "clipWidth", ClipHeight = "clipHeight";

    /// <summary>
    /// True for a text node that is one letter, one word or one line of a text that the script divided into parts.
    /// The group of the parts holds the full text.
    /// </summary>
    public bool Part { get; set; }

    /// <summary>
    /// The side of a text node that is at its position. With left, x is the left edge of each line. With right, x is
    /// the right edge. The text is always centered on y.
    /// </summary>
    public TextAlign Align { get; init; }

    /// <summary>The distance between the lines of a text node, as a multiple of its size.</summary>
    public double LineHeight { get; init; } = 1.25;

    /// <summary>The time in the timeline where the script made the node. A video node starts its playback there.</summary>
    public double Start { get; init; }

    /// <summary>The full path of the file of an image node or a video node.</summary>
    public string Source { get; init; } = "";

    /// <summary>The part of the source that a video node plays, in seconds of the source.</summary>
    public double SourceStart { get; init; }
    public double SourceEnd { get; init; }

    /// <summary>True if a video node starts its part again at the end. If false, the last frame stays.</summary>
    public bool Loop { get; init; }

    /// <summary>
    /// True if a video node continues to play while the playback waits at a mark. The node then follows the elapsed
    /// clock, which is the time of the timeline plus the drift.
    /// </summary>
    public bool Ambient { get; init; }

    /// <summary>The number of frames in the source part of a video node.</summary>
    public int SourceFrameCount(int fps) => Math.Max(1, (int)Math.Round((SourceEnd - SourceStart) * fps));

    /// <summary>The index of the frame of the source part that a video node shows at a time.</summary>
    public int SourceFrame(double time, int fps)
    {
        var count = SourceFrameCount(fps);
        var index = Math.Max(0, (int)Math.Round((time - Start) * fps));
        return Loop ? index % count : Math.Min(index, count - 1);
    }

    /// <summary>The box that a layout container gave to its group node, around the position of the node. Only the script host uses it.</summary>
    internal SkiaSharp.SKRect? LayoutBox { get; set; }

    /// <summary>The value of each property after the last animation that the script made. The script host uses it as the start value of the next animation.</summary>
    internal Dictionary<string, double> Latest => _latest ??= Tracks.ToDictionary(p => p.Key, p => p.Value.Initial);

    private Dictionary<string, double>? _latest;
    private Dictionary<string, Track>? _tracks;

    /// <summary>The properties of the node that an animation can change. A node has only the properties of its kind.</summary>
    public Dictionary<string, Track> Tracks => _tracks ??= NodeType.For(Kind).NewTracks();

    public double Value(string property, double time) => Tracks[property].At(time);
}

public sealed record Scene(string Name, double Start, double End, IReadOnlyList<Node> Nodes)
{
    /// <summary>The line of the script where the scene starts, or zero. A bundle does not hold it.</summary>
    public int Line { get; init; }

    /// <summary>The title of the scene for a person, or an empty text. The chapter marks and the handout show it.</summary>
    public string Title { get; init; } = "";

    /// <summary>The effect that a shader draws from the picture of all the nodes of the scene, or an empty text.</summary>
    public string Effect { get; init; } = "";

    /// <summary>The time that the presenter plans to talk in the scene, in seconds, or zero for no plan.</summary>
    public double Target { get; init; }

    /// <summary>The title of the scene, or its name if it has no title.</summary>
    public string Label => Title.Length > 0 ? Title : Name;

    /// <summary>
    /// The transition from the scene before this one: dissolve, push, wipe or zoom, or an empty text for none. The
    /// transition shows the last frame of that scene together with the start of this scene.
    /// </summary>
    public string Transition { get; init; } = "";

    /// <summary>The duration of the transition at the start of this scene, in seconds.</summary>
    public double TransitionTime { get; init; }

    /// <summary>The names of the transitions.</summary>
    public static readonly IReadOnlyList<string> Transitions = ["dissolve", "push", "wipe", "zoom"];

    /// <summary>The time at the start of the scene in which the scene fades in from the background color.</summary>
    public double FadeIn { get; init; }

    /// <summary>The time at the end of the scene in which the scene fades out to the background color.</summary>
    public double FadeOut { get; init; }

    /// <summary>
    /// The camera of the scene: a node that draws nothing. Its x and y are the point of the scene at the center of
    /// the frame, its scale is the zoom, and its width and height are the size of the frame.
    /// </summary>
    public Node? Camera { get; init; }

    /// <summary>The opacity of the full scene at a time, from its fade in and its fade out.</summary>
    /// <param name="frame">
    /// The duration of one frame. The last frame of a scene starts one frame before the end of the scene. The fade
    /// out ends at that frame, thus the last frame of a video shows nothing of the scene.
    /// </param>
    public double Opacity(double time, double frame = 0)
    {
        var fadeIn = FadeIn > 0 ? (time - Start) / FadeIn : 1;
        var fadeOut = FadeOut > 0 ? (End - frame - time) / Math.Max(FadeOut - frame, 1e-9) : 1;
        return Math.Clamp(Math.Min(fadeIn, fadeOut), 0, 1);
    }
}

/// <summary>The full record of a presentation. A frame is a function of the timeline and a time.</summary>
/// <summary>
/// The thumbnail of a presentation: one picture that stands for it. It is not a scene, and it adds no time.
/// </summary>
/// <param name="Own">A timeline with one scene that the script made for the thumbnail, or null.</param>
/// <param name="At">The time of the picture: in the timeline of the thumbnail, or in the presentation if the thumbnail is a frame of a scene.</param>
/// <param name="Picture">The path of a picture file with the thumbnail, for a presentation from a bundle.</param>
/// <param name="Line">The line of the script that made the thumbnail, or zero.</param>
/// <param name="Video">The seconds for which the MP4 shows the thumbnail before the first scene, or zero.</param>
public sealed record Thumbnail(Timeline? Own, double At, string Picture = "", int Line = 0, double Video = 0);

public sealed record Timeline(
    int Width,
    int Height,
    int Fps,
    string Background,
    IReadOnlyList<Scene> Scenes,
    IReadOnlyList<Mark> Marks)
{
    /// <summary>
    /// The distance from the viewer to the plane of the frame, in pixels. A small distance gives a strong
    /// perspective. Zero selects two times the height of the frame.
    /// </summary>
    public double Perspective { get; init; }

    /// <summary>
    /// The part of the time of one frame in which the shutter is open, from 0 (no motion blur) to 1. A node that
    /// moves in that time shows as a blur along its move in the MP4.
    /// </summary>
    public double MotionBlur { get; init; }

    /// <summary>The loops that play while the live presentation waits at a mark. A character makes them with its tick.</summary>
    public IReadOnlyList<WaitLoop> Waits { get; init; } = [];

    /// <summary>The loop for the wait at a mark, or null.</summary>
    public WaitLoop? WaitAt(double mark) => Waits.FirstOrDefault(wait => Math.Abs(wait.Mark - mark) < 1e-6);

    /// <summary>True for a timeline with no background: its frames are clear where no node draws. The scene of an embed node has it.</summary>
    public bool Clear { get; init; }

    /// <summary>The thumbnail of the presentation, or null if the script made none.</summary>
    public Thumbnail? Thumbnail { get; init; }

    /// <summary>The colors of a gradient background, or an empty list for the one background color.</summary>
    public IReadOnlyList<string> BackgroundGradient { get; init; } = [];

    /// <summary>The direction of the gradient background in degrees.</summary>
    public double BackgroundAngle { get; init; }

    public IReadOnlyList<AudioClip> Audio { get; init; } = [];

    /// <summary>
    /// The variables of the state of a live presentation, with their start values. A choice changes them, a jump
    /// reads them, and a text shows the value of a variable at the place of its name in braces. The MP4 shows the
    /// start values.
    /// </summary>
    public IReadOnlyDictionary<string, double> State { get; init; } = new Dictionary<string, double>();

    /// <summary>A text with the value of each variable at the place of its name in braces, such as {score}.</summary>
    public static string StateText(string text, IReadOnlyDictionary<string, double> state)
    {
        if (state.Count == 0 || !text.Contains('{')) return text;
        foreach (var (name, value) in state)
            text = text.Replace("{" + name + "}", value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
        return text;
    }

    /// <summary>
    /// A text with the value of each variable at the place of its name in braces, and the spans of the text at
    /// their new places. A value has a different length than its name, thus each span after it moves, and a span
    /// around the name is around the value.
    /// </summary>
    public static (string Text, IReadOnlyList<TextSpan> Spans) StateText(string text, IReadOnlyList<TextSpan> spans, IReadOnlyDictionary<string, double> state)
    {
        if (state.Count == 0 || !text.Contains('{')) return (text, spans);
        var result = new System.Text.StringBuilder();
        // For each position in the text, its position in the result.
        var places = new int[text.Length + 1];
        for (var i = 0; i < text.Length;)
        {
            places[i] = result.Length;
            var close = text[i] == '{' ? text.IndexOf('}', i) : -1;
            if (close > 0 && state.TryGetValue(text[(i + 1)..close], out var value))
            {
                for (var inside = i; inside <= close; inside++) places[inside] = result.Length;
                result.Append(value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                i = close + 1;
            }
            else
            {
                result.Append(text[i]);
                i++;
            }
        }
        places[text.Length] = result.Length;
        return (result.ToString(), [.. spans.Select(span => span with { Start = places[Math.Clamp(span.Start, 0, text.Length)], End = places[Math.Clamp(span.End, 0, text.Length)] }).Where(span => span.End > span.Start)]);
    }

    /// <summary>The language of the timeline, such as "de", or an empty text if the presentation has no languages.</summary>
    public string Language { get; init; } = "";

    /// <summary>The languages of the presentation. One run of the script gives the timeline of one language.</summary>
    public IReadOnlyList<string> Languages { get; init; } = [];

    /// <summary>The texts that have no text in the language of the timeline, each with its line in the script.</summary>
    public IReadOnlyList<(int Line, string Text)> Untranslated { get; init; } = [];

    /// <summary>The sentences of the say calls, in the sequence of the script. The record command shows them to the author.</summary>
    public IReadOnlyList<string> Sentences { get; init; } = [];

    /// <summary>The folder with the recordings of the voice of the author.</summary>
    public string Recordings { get; init; } = "";

    /// <summary>The loudness that the encoder gives to the audio of the MP4, in LUFS, or zero for no change.</summary>
    public double Loudness { get; init; }

    /// <summary>The captions in the sequence of their start times. Only one caption shows at a time.</summary>
    public IReadOnlyList<Caption> Captions { get; init; } = [];

    public Caption? CaptionAt(double time) => Captions.FirstOrDefault(c => c.Start <= time && time < c.End);

    /// <summary>The notes for the presenter in the sequence of their start times. Only one note shows at a time.</summary>
    public IReadOnlyList<Note> Notes { get; init; } = [];

    /// <summary>
    /// True if the script tells that more scenes come after the last scene. The show command then does not show
    /// the end to the viewer: it shows that the next scene is not ready.
    /// </summary>
    public bool More { get; init; }

    /// <summary>The questions to the viewer. Each one is at a hold mark.</summary>
    public IReadOnlyList<Question> Questions { get; init; } = [];

    /// <summary>The question at the time of a hold mark, or null.</summary>
    public Question? QuestionAt(double time) => Questions.FirstOrDefault(q => Math.Abs(q.Time - time) < 1e-6);

    /// <summary>The note at a time.</summary>
    /// <param name="waiting">True if the playback waits at a hold mark or a choice mark at that time.</param>
    public Note? NoteAt(double time, bool waiting = false) => waiting && Notes.Any(n => n.Start == time && n.AfterWait)
        ? Notes.FirstOrDefault(n => n.Start < time && n.End == time)
        : Notes.FirstOrDefault(n => n.Start <= time && time < n.End) ?? (waiting ? Notes.FirstOrDefault(n => n.Start < time && n.End == time) : null);

    public double Duration => Scenes.Count == 0 ? 0 : Scenes[^1].End;

    /// <summary>The number of frames at the start of the MP4 that show the thumbnail.</summary>
    public int LeadFrames => (int)Math.Round((Thumbnail?.Video ?? 0) * Fps);

    /// <summary>
    /// The timeline with the times of the MP4. An MP4 that starts with the thumbnail has each scene, mark, caption,
    /// note and audio clip later by the time of the thumbnail. The nodes keep their times, thus this timeline is
    /// for the data about the MP4 and not for its frames.
    /// </summary>
    public Timeline ForVideo()
    {
        if (LeadFrames == 0) return this;
        var lead = (double)LeadFrames / Fps;
        return this with
        {
            Scenes = [.. Scenes.Select(s => s with { Start = s.Start + lead, End = s.End + lead })],
            Marks = [.. Marks.Select(m => m with { Time = m.Time + lead, LoopStart = m.LoopStart + lead })],
            Captions = [.. Captions.Select(c => c with { Start = c.Start + lead, End = c.End + lead })],
            Notes = [.. Notes.Select(n => n with { Start = n.Start + lead, End = n.End + lead })],
            Questions = [.. Questions.Select(q => q with { Time = q.Time + lead })],
            Audio = [.. Audio.Select(a => a with { Time = a.Time + lead })],
        };
    }

    /// <summary>
    /// The number of frames. A duration that is not at a frame border gets one more frame, thus the video is never
    /// shorter than the timeline.
    /// </summary>
    public int FrameCount => (int)Math.Ceiling(Duration * Fps - 1e-6);

    /// <summary>
    /// The time of the frame that shows while the playback waits at a hold mark or a choice mark. A mark at the end
    /// of a scene shows the last frame of that scene, not the first frame of the scene that follows.
    /// </summary>
    public double WaitTime(Mark mark) =>
        mark.Kind is MarkKind.Hold or MarkKind.Choice && mark.Time > 0 && Scenes.Any(s => s.End == mark.Time)
            ? Math.Round(mark.Time - 1.0 / Fps, 6)
            : mark.Time;

    /// <summary>
    /// The time before a mark from which the picture does not change until the mark. A script puts a wait before a
    /// hold mark, thus a viewer of the MP4 has the time to read. A live presentation does not need that wait,
    /// because the presenter decides when to continue.
    ///
    /// The picture changes while an animation runs, while a scene fades in, while a sentence sounds or its caption
    /// changes, and while a video plays that follows the time of the timeline.
    /// </summary>
    public double StillTime(Mark mark)
    {
        if (Scenes.FirstOrDefault(s => s.Start < mark.Time && mark.Time <= s.End) is not { } scene) return mark.Time;
        var still = scene.Start + Math.Max(scene.FadeIn, scene.TransitionTime);
        void Changes(double until) => still = Math.Max(still, until);

        var nodes = scene.Camera is null ? scene.Nodes : scene.Nodes.Append(scene.Camera);
        foreach (var node in nodes)
        {
            foreach (var segment in node.Tracks.Values.SelectMany(track => track.Segments).Where(s => s.Start < mark.Time)) Changes(segment.End);
            // A video that plays its part one time shows its last frame after the part. A video in a loop always changes.
            if (node.Kind is NodeKind.Video or NodeKind.Lottie or NodeKind.Particles or NodeKind.Embed && !node.Ambient && node.Start < mark.Time)
                Changes(node.Loop ? mark.Time : node.Start + node.SourceEnd - node.SourceStart);
        }
        foreach (var caption in Captions.Where(c => c.Start < mark.Time && c.End > scene.Start))
            Changes(caption.End < mark.Time ? caption.End : caption.Start);
        foreach (var clip in Audio.Where(a => a.Speech && a.Time < mark.Time && a.Time + a.Duration > scene.Start)) Changes(clip.Time + clip.Duration);
        return Math.Min(still, mark.Time);
    }

    public Scene? SceneAt(double time)
    {
        foreach (var scene in Scenes)
            if (time >= scene.Start && time < scene.End) return scene;
        return Scenes.Count > 0 && time >= Duration ? Scenes[^1] : null;
    }
}

public static class Easing
{
    /// <summary>How far a back easing goes past its end value, and the constants of the bounce.</summary>
    private const double Back = 1.70158, BounceGain = 7.5625, BounceStep = 2.75;

    private static readonly Dictionary<string, Func<double, double>> Functions = new()
    {
        ["linear"] = u => u,
        ["easeInQuad"] = u => u * u,
        ["easeOutQuad"] = u => 1 - (1 - u) * (1 - u),
        ["easeInOutQuad"] = u => u < 0.5 ? 2 * u * u : 1 - Math.Pow(-2 * u + 2, 2) / 2,
        ["easeInCubic"] = u => u * u * u,
        ["easeOutCubic"] = u => 1 - Math.Pow(1 - u, 3),
        ["easeInOutCubic"] = u => u < 0.5 ? 4 * u * u * u : 1 - Math.Pow(-2 * u + 2, 3) / 2,
        // The value goes back a small distance before it moves to its end.
        ["easeInBack"] = u => (Back + 1) * u * u * u - Back * u * u,
        // The value goes past its end and comes back.
        ["easeOutBack"] = u => 1 + (Back + 1) * Math.Pow(u - 1, 3) + Back * Math.Pow(u - 1, 2),
        // The value swings around its end as a spring does, and each swing is smaller.
        ["spring"] = u => u >= 1 ? 1 : 1 - Math.Exp(-6 * u) * Math.Cos(13 * u) * (1 - u),
        // The value swings fast around its end, as a rubber band does.
        ["easeOutElastic"] = u => u is <= 0 or >= 1 ? Math.Clamp(u, 0, 1) : Math.Pow(2, -10 * u) * Math.Sin((u * 10 - 0.75) * (2 * Math.PI / 3)) + 1,
        // The value hits its end and bounces back, as a ball on a floor does.
        ["easeOutBounce"] = u =>
            u < 1 / BounceStep ? BounceGain * u * u
            : u < 2 / BounceStep ? BounceGain * (u -= 1.5 / BounceStep) * u + 0.75
            : u < 2.5 / BounceStep ? BounceGain * (u -= 2.25 / BounceStep) * u + 0.9375
            : BounceGain * (u -= 2.625 / BounceStep) * u + 0.984375,
    };

    /// <summary>The names of the easing functions.</summary>
    public static IReadOnlyCollection<string> Names => Functions.Keys;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Func<double, double>> Curves = new();

    /// <summary>
    /// The easing function of a name, or of a curve that a script defines: cubicBezier(x1, y1, x2, y2) or steps(count).
    /// The text of a curve is the easing of a segment, thus a bundle keeps it.
    /// </summary>
    public static Func<double, double> Named(string name)
    {
        if (Functions.TryGetValue(name, out var function)) return function;
        if (Curves.TryGetValue(name, out var curve)) return curve;
        if (Curve(name) is { } made) return Curves[name] = made;
        throw new ScriptException($"The easing \"{name}\" does not exist. Use {string.Join(", ", Functions.Keys)}, cubicBezier(x1, y1, x2, y2) or steps(count).");
    }

    /// <summary>The text of a cubic Bezier curve from (0, 0) to (1, 1) with two control points.</summary>
    public static string CubicBezier(double x1, double y1, double x2, double y2)
    {
        if (x1 is < 0 or > 1 || x2 is < 0 or > 1 || double.IsNaN(y1) || double.IsNaN(y2))
            throw new ScriptException("cubicBezier() needs four numbers. The first and the third are from 0 to 1, because the time of the curve only goes forward.");
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"cubicBezier({x1:0.####}, {y1:0.####}, {x2:0.####}, {y2:0.####})");
    }

    /// <summary>The text of an easing that goes to its end in a number of equal steps.</summary>
    public static string Steps(double count) => count >= 1 && count == Math.Floor(count) && count <= 1000
        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"steps({count:0})")
        : throw new ScriptException("steps() needs a full number of steps from 1 to 1000.");

    private static Func<double, double>? Curve(string text)
    {
        var open = text.IndexOf('(');
        if (open < 0 || !text.EndsWith(')')) return null;
        var numbers = text[(open + 1)..^1].Split(',').Select(part => double.TryParse(part.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : double.NaN).ToArray();
        if (numbers.Any(double.IsNaN)) return null;
        switch (text[..open])
        {
            case "steps" when numbers is [>= 1 and <= 1000 and var count]:
                return u => u >= 1 ? 1 : Math.Floor(Math.Max(0, u) * count) / count;
            case "cubicBezier" when numbers is [>= 0 and <= 1 and var x1, var y1, >= 0 and <= 1 and var x2, var y2]:
                return u =>
                {
                    if (u <= 0) return 0;
                    if (u >= 1) return 1;
                    // The curve gives x and y for a parameter. The search finds the parameter whose x is the time.
                    static double At(double t, double a, double b) => 3 * (1 - t) * (1 - t) * t * a + 3 * (1 - t) * t * t * b + t * t * t;
                    double low = 0, high = 1;
                    for (var i = 0; i < 40; i++)
                    {
                        var middle = (low + high) / 2;
                        if (At(middle, x1, x2) < u) low = middle;
                        else high = middle;
                    }
                    return At((low + high) / 2, y1, y2);
                };
            default:
                return null;
        }
    }
}

public sealed class ScriptException(string message, Exception? inner = null) : Exception(message, inner);
