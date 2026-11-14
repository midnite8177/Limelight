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
}
