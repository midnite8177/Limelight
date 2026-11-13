using System.Text.RegularExpressions;

namespace Limelight.Core;

/// <summary>A place in a sentence where a say call starts a function: the name of the function, and the index of the word.</summary>
public sealed record SpeechCue(string Name, int Word);

/// <summary>
/// Finds the time of each word in the speech of a sentence. The speech programs do not give those times, thus this
/// is an estimate from the sound. The pauses in the sound are the places of the punctuation in the sentence, and
/// between two pauses each word gets a part of the time that agrees with its length.
/// </summary>
public static partial class SpeechTiming
{
    /// <summary>The length of one part of the sound that gets one loudness value, in seconds.</summary>
    private const double Window = 0.01;

    /// <summary>The shortest silence that is a pause between two parts of a sentence, in seconds.</summary>
    private const double ShortestPause = 0.12;

    /// <summary>The loudness, as a part of the largest loudness, below which the sound is silence.</summary>
    private const double SilenceLevel = 0.05;

    /// <summary>
    /// Divides the text of a say call into the sentence to speak and its cues. A cue is {word}, or {name|words} if
    /// the name of the function is not the word. The cue is at the first word in the braces.
    /// </summary>
    public static (string Sentence, IReadOnlyList<SpeechCue> Cues) Parse(string text)
    {
        var cues = new List<SpeechCue>();
        var sentence = new System.Text.StringBuilder();
        var last = 0;
        foreach (Match mark in CueMark().Matches(text))
        {
            sentence.Append(text, last, mark.Index - last);
            var spoken = (mark.Groups[2].Success ? mark.Groups[2].Value : mark.Groups[1].Value).Trim();
            // The cue is at the word that starts where the mark starts.
            cues.Add(new SpeechCue(mark.Groups[1].Value.Trim(), Words(sentence.ToString() + " ").Length));
            sentence.Append(spoken);
            last = mark.Index + mark.Length;
        }
        sentence.Append(text, last, text.Length - last);
        return (sentence.ToString(), cues);
    }

    /// <summary>The words of a sentence. A word is the text between two spaces.</summary>
    public static string[] Words(string sentence) => sentence.Split((char[])[' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The start time of each word for a sentence with no sound, from the duration of the sentence.</summary>
    public static double[] WordStarts(string sentence, double duration) => Spread(Words(sentence), 0, duration, pauses: true);

    /// <summary>The start time of each word in the sound of a sentence.</summary>
    /// <param name="samples">The sound, with the samples of all channels one after the other.</param>
    public static double[] WordStarts(string sentence, ReadOnlySpan<short> samples, int sampleRate, int channels)
    {
        var words = Words(sentence);
        var size = Math.Max(1, (int)(sampleRate * Window)) * channels;
        var loud = new double[samples.Length / size];
        for (var i = 0; i < loud.Length; i++)
        {
            double sum = 0;
            foreach (var sample in samples.Slice(i * size, size)) sum += (double)sample * sample;
            loud[i] = Math.Sqrt(sum / size);
        }
        var limit = loud.DefaultIfEmpty(0).Max() * SilenceLevel;
        int first = Array.FindIndex(loud, l => l > limit), end = Array.FindLastIndex(loud, l => l > limit) + 1;
        if (first < 0) return WordStarts(sentence, samples.Length / (double)channels / sampleRate);

        // The silences in the speech, each with its start and its end as an index of a loudness value.
        var silences = new List<(int Start, int End)>();
        for (var i = first; i < end; i++)
        {
            if (loud[i] > limit) continue;
            var start = i;
            while (i < end && loud[i] <= limit) i++;
            if ((i - start) * Window >= ShortestPause) silences.Add((start, i));
        }

        // The parts of the sentence between its punctuation marks. A part is a number of words.
        var parts = new List<int> { 0 };
        for (var i = 0; i < words.Length; i++)
        {
            parts[^1]++;
            if (i < words.Length - 1 && EndsPart().IsMatch(words[i])) parts.Add(0);
        }

        var starts = new double[words.Length];
        if (silences.Count < parts.Count - 1)
        {
            // The speech has less pauses than the sentence has punctuation marks, thus the pauses do not tell the parts.
            Spread(words, first * Window, end * Window, pauses: true).CopyTo(starts, 0);
            return starts;
        }

        // The longest silences are the pauses at the punctuation marks.
        var pauses = silences.OrderByDescending(s => s.End - s.Start).Take(parts.Count - 1).OrderBy(s => s.Start).ToArray();
        var word = 0;
        for (var p = 0; p < parts.Count; p++)
        {
            double from = (p == 0 ? first : pauses[p - 1].End) * Window, to = (p == parts.Count - 1 ? end : pauses[p].Start) * Window;
            Spread(words.AsSpan(word, parts[p]).ToArray(), from, to, pauses: false).CopyTo(starts, word);
            word += parts[p];
        }
        return starts;
    }

    /// <summary>Gives each word a start time between two times. A word gets a part of the time that agrees with its length.</summary>
    /// <param name="pauses">True to give time to the pause after a punctuation mark.</param>
    private static double[] Spread(string[] words, double from, double to, bool pauses)
    {
        var weights = words.Select(w => Weight(w) + (pauses && EndsPart().IsMatch(w) ? 1.5 : 0)).ToArray();
        var total = weights.Sum();
        var starts = new double[words.Length];
        double before = 0;
        for (var i = 0; i < words.Length; i++)
        {
            starts[i] = Math.Round(from + (total > 0 ? before / total : 0) * (to - from), 3);
            before += weights[i];
        }
        return starts;
    }

    /// <summary>The time that a voice needs for a word, in units: one for each syllable, and a small part for each letter.</summary>
    private static double Weight(string word)
    {
        var letters = word.Count(char.IsLetterOrDigit);
        return Math.Max(1, VowelGroup().Matches(word).Count) + letters * 0.15;
    }

    [GeneratedRegex(@"\{([^{}|]+)(?:\|([^{}]+))?\}")]
    private static partial Regex CueMark();

    [GeneratedRegex(@"[,;:.!?—–]$")]
    private static partial Regex EndsPart();

    [GeneratedRegex(@"[aeiouyAEIOUY]+")]
    private static partial Regex VowelGroup();
}
