namespace Limelight.Core;

/// <summary>
/// The loudness of a sentence in each frame, from 0 (no sound) to 1 (loud). The mouth of a character follows it.
/// </summary>
public static class SpeechLevels
{
    /// <summary>A level below this is silence, thus the mouth closes between two words.</summary>
    private const double Quiet = 0.12;

    /// <summary>The levels of the audio of a sentence: one value for each frame of its duration.</summary>
    public static double[] Of(ReadOnlySpan<short> samples, int sampleRate, int channels, int fps)
    {
        var window = Math.Max(1, sampleRate / fps) * channels;
        var count = (int)Math.Ceiling((double)samples.Length / window);
        var loud = new double[count];
        for (var i = 0; i < count; i++)
        {
            var part = samples.Slice(i * window, Math.Min(window, samples.Length - i * window));
            double sum = 0;
            foreach (var sample in part) sum += (double)sample * sample;
            loud[i] = Math.Sqrt(sum / Math.Max(1, part.Length));
        }
        if (count == 0) return [];

        // The loud frames of the sentence give the level 1, thus a quiet voice and a loud voice open the mouth as wide.
        var sorted = loud.Order().ToArray();
        var top = Math.Max(1, sorted[(int)(sorted.Length * 0.9)]);
        var levels = new double[count];
        double before = 0;
        for (var i = 0; i < count; i++)
        {
            var level = Math.Clamp(loud[i] / top, 0, 1);
            if (level < Quiet) level = 0;
            // The mouth opens fast and closes more slowly, thus it does not shake from frame to frame.
            before = level > before ? level : Math.Max(level, before - 0.34);
            levels[i] = Math.Round(before, 3);
        }
        return levels;
    }

    /// <summary>
    /// The levels of a sentence with no audio: the mouth opens for each word and closes between two words. The time
    /// of each word is an estimate from the lengths of the words.
    /// </summary>
    public static double[] Of(string sentence, double duration, int fps)
    {
        var count = (int)Math.Ceiling(duration * fps);
        var levels = new double[count];
        var starts = SpeechTiming.WordStarts(sentence, duration);
        for (var word = 0; word < starts.Length; word++)
        {
            var end = word + 1 < starts.Length ? starts[word + 1] : duration;
            // The mouth is open for the first two thirds of the time of the word.
            var open = starts[word] + (end - starts[word]) * 0.66;
            for (var i = (int)Math.Ceiling(starts[word] * fps); i < count && (double)i / fps < open; i++)
            {
                var part = ((double)i / fps - starts[word]) / Math.Max(1e-6, open - starts[word]);
                levels[i] = Math.Round(0.35 + 0.65 * Math.Sin(part * Math.PI), 3);
            }
        }
        return levels;
    }

    /// <summary>How far the mouth is open for a letter, and how round it is, each from 0 to 1.</summary>
    private static (double Open, double Round)? Shape(char letter) => char.ToLowerInvariant(letter) switch
    {
        'a' => (1, 0.15),
        'e' => (0.6, 0),
        'i' or 'y' => (0.45, 0),
        'o' => (0.85, 1),
        'u' => (0.5, 1),
        'w' => (0.3, 1),
        // The lips are together for these sounds.
        'm' or 'b' or 'p' => (0, 0.3),
        'f' or 'v' => (0.15, 0.2),
        'r' => (0.35, 0.6),
        >= 'a' and <= 'z' => (0.3, 0.2),
        // A letter of a different alphabet is a mouth that is half open.
        var other when char.IsLetter(other) => (0.5, 0.3),
        _ => null,
    };

    /// <summary>
    /// The shape of the mouth in each frame of a sentence: how far it is open, and how round it is. The speech
    /// program does not give the time of each sound. Thus the shape is an estimate: each word has the time from
    /// its start to the start of the word after it, its letters divide that time, and a vowel gets two times the
    /// time of each other letter. The loudness closes the mouth in a silence.
    /// </summary>
    /// <param name="starts">The start of each word, in seconds from the start of the sentence.</param>
    /// <param name="levels">The loudness of the sentence in each frame.</param>
    public static (double[] Open, double[] Round) Shapes(string sentence, double[] starts, double[] levels, int fps)
    {
        var (open, round) = (new double[levels.Length], new double[levels.Length]);
        var words = SpeechTiming.Words(sentence);
        var duration = (double)levels.Length / fps;
        // For each frame, the shape of the letter that sounds then.
        var shapes = new (double Open, double Round)?[levels.Length];
        for (var word = 0; word < words.Length && word < starts.Length; word++)
        {
            var letters = words[word].Select(Shape).OfType<(double Open, double Round)>().ToArray();
            if (letters.Length == 0) continue;
            double from = starts[word], to = word + 1 < starts.Length ? starts[word + 1] : duration;
            // A word does not take more time than its letters need, thus a pause after it has no shape.
            to = Math.Min(to, from + letters.Length * 0.11 + 0.12);
            var weights = letters.Select(letter => letter.Open >= 0.45 ? 2.0 : 1.0).ToArray();
            var total = weights.Sum();
            double at = from;
            for (var i = 0; i < letters.Length; i++)
            {
                var end = at + (to - from) * weights[i] / total;
                for (var frame = (int)Math.Ceiling(at * fps - 1e-6); frame < levels.Length && (double)frame / fps < end; frame++) shapes[frame] = letters[i];
                at = end;
            }
        }

        double before = 0, shape = 0.2;
        for (var i = 0; i < levels.Length; i++)
        {
            // With no letter at the frame, the loudness alone opens the mouth, as it does with no text.
            var target = levels[i] <= 0 ? 0 : shapes[i] is { } letter ? letter.Open * (0.45 + 0.55 * levels[i]) : levels[i] * 0.6;
            // The mouth opens fast and closes more slowly. The lips come together at once for an m, a b and a p.
            before = target > before || shapes[i] is { Open: 0 } ? target : Math.Max(target, before - 0.3);
            shape += ((shapes[i]?.Round ?? shape) - shape) * 0.6;
            (open[i], round[i]) = (Math.Round(before, 3), Math.Round(shape, 3));
        }
        return (open, round);
    }
}
