using System.Globalization;
using System.Text;

namespace Limelight.Core;

/// <summary>
/// Writes a report of a presentation for a person or an LLM that examines a script: the size, each scene with its
/// line, its duration, its waits and its texts, the pace, and the result of the check.
/// </summary>
public static class Review
{
    /// <summary>The number of words that an audience reads in one second.</summary>
    public const double WordsForEachSecond = 3;

    /// <summary>A scene of the MP4 that is shorter than this shows too little time for its content.</summary>
    private const double ShortScene = 1.5;

    /// <summary>The times of the frames of the review sheet: one frame for each scene, and the frame at each wait.</summary>
    public static IReadOnlyList<double> SheetTimes(Timeline timeline) =>
    [
        .. timeline.Scenes.Select(s => ScenePictures.Time(timeline, s))
            .Concat(timeline.Marks.Where(m => m.Kind is MarkKind.Hold or MarkKind.Choice).Select(timeline.WaitTime))
            .Select(t => Math.Round(Math.Floor(t * timeline.Fps + 1e-9) / timeline.Fps, 6))
            .Distinct().Order(),
    ];

    public static string Text(Timeline timeline, IReadOnlyList<Finding> findings)
    {
        var text = new StringBuilder();
        text.AppendLine(F($"Frame {timeline.Width} x {timeline.Height}, {timeline.Fps} frames for each second. Duration {timeline.Duration:0.##} s."));
        text.AppendLine($"{Count(timeline.Scenes.Count, "scene")}, {Count(timeline.Marks.Count, "mark")}, {Count(timeline.Captions.Count, "caption")}, {Count(timeline.Notes.Count, "note")}, {Count(timeline.Audio.Count, "audio clip")}.");
        if (timeline.Languages.Count > 0)
            text.AppendLine($"Language {timeline.Language}, of {string.Join(", ", timeline.Languages)}.");
        if (timeline.Thumbnail is { } thumbnail)
            text.AppendLine(thumbnail.Own is { } own
                ? $"Thumbnail{(thumbnail.Line > 0 ? $" (line {thumbnail.Line})" : "")}: {Count(own.Scenes[0].Nodes.Count, "node")}. The thumbnail command writes its picture."
                : F($"Thumbnail{(thumbnail.Line > 0 ? $" (line {thumbnail.Line})" : "")}: the frame at {thumbnail.At:0.##} s. The thumbnail command writes its picture."));
        else
            text.AppendLine("No thumbnail. thumbnail() in the script makes one.");
        text.AppendLine();
        text.AppendLine("Scenes:");

        var pace = new List<string>();
        for (var i = 0; i < timeline.Scenes.Count; i++)
        {
            var scene = timeline.Scenes[i];
            var duration = scene.End - scene.Start;
            // A text that the script divided into parts is one text: its group holds the full text.
            var texts = scene.Nodes.Where(n => (n.Kind == NodeKind.Text && !n.Part || n.Kind == NodeKind.Group) && n.Text.Trim().Length > 0 && n.Only != NodeOnly.Live).ToArray();
            var words = texts.Sum(n => Words(n.Text));
            var marks = timeline.Marks.Where(m => m.Time > scene.Start && m.Time <= scene.End).OrderBy(m => m.Time).ToArray();
            var captions = timeline.Captions.Where(c => c.Start >= scene.Start && c.Start < scene.End).ToArray();
            var notes = timeline.Notes.Where(n => n.Start >= scene.Start && n.Start < scene.End).ToArray();

            text.AppendLine(F($"{i + 1}. \"{scene.Name}\"{(scene.Line > 0 ? $" (line {scene.Line})" : "")}: {scene.Start:0.##} to {scene.End:0.##} s, {duration:0.##} s."));
            text.AppendLine($"   {Count(scene.Nodes.Count, "node")}, {Count(texts.Length, "text")} with {Count(words, "word")}."
                + (marks.Length > 0 ? " Marks: " + string.Join(", ", marks.Select(m => F($"{m.Kind.ToString().ToLowerInvariant()} at {m.Time - scene.Start:0.##} s"))) + "." : " No mark."));
            if (captions.Length > 0)
                text.AppendLine($"   {Count(captions.Length, "caption")} with {Count(captions.Sum(c => Words(c.Text)), "word")}.");
            foreach (var note in notes) text.AppendLine($"   Note: {Short(note.Text, 100)}");

            // The MP4 does not wait at a mark, thus the duration of a scene is all the time that an audience has for it.
            var needed = words / WordsForEachSecond;
            if (words > 0 && duration + 0.5 < needed)
                pace.Add(F($"Scene \"{scene.Name}\" shows {words} words for {duration:0.#} s in the MP4. An audience needs about {needed:0.#} s to read them."));
            else if (duration < ShortScene && scene.Nodes.Count > 0)
                pace.Add(F($"Scene \"{scene.Name}\" is {duration:0.#} s long in the MP4, which is very short."));
        }

        text.AppendLine();
        text.AppendLine("Pace:");
        text.AppendLine(pace.Count == 0 ? "The review found no fault in the pace." : string.Join("\n", pace));
        if (timeline.Untranslated.Count > 0)
        {
            text.AppendLine();
            text.AppendLine($"Texts with no text in the language {timeline.Language}:");
            foreach (var (line, missing) in timeline.Untranslated) text.AppendLine($"Line {line}: {Short(missing, 80)}");
        }
        text.AppendLine();
        text.AppendLine("Check:");
        text.Append(Checker.Format(findings));
        return text.ToString();
    }

    private static int Words(string text) => text.Split((char[])[' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Length;

    private static string Count(int number, string noun) => $"{number} {noun}{(number == 1 ? "" : "s")}";

    private static string Short(string text, int length) => text.Length <= length ? text : text[..(length - 3)] + "...";

    private static string F(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
