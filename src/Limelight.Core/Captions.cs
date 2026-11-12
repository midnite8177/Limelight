using System.Globalization;
using System.Text;

namespace Limelight.Core;

/// <summary>A line of text for the audience that shows from a start time to an end time.</summary>
public sealed record Caption(string Text, double Start, double End);

/// <summary>Writes the captions of a timeline in the SRT format and in the WebVTT format.</summary>
public static class Captions
{
    public static string ToSrt(Timeline timeline)
    {
        var text = new StringBuilder();
        for (var i = 0; i < timeline.Captions.Count; i++)
        {
            var caption = timeline.Captions[i];
            text.Append(i + 1).Append('\n')
                .Append(Stamp(caption.Start, ',')).Append(" --> ").Append(Stamp(caption.End, ',')).Append('\n')
                .Append(caption.Text).Append("\n\n");
        }
        return text.ToString();
    }

    public static string ToVtt(Timeline timeline)
    {
        var text = new StringBuilder("WEBVTT\n\n");
        foreach (var caption in timeline.Captions)
            text.Append(Stamp(caption.Start, '.')).Append(" --> ").Append(Stamp(caption.End, '.')).Append('\n')
                .Append(caption.Text).Append("\n\n");
        return text.ToString();
    }

    private static string Stamp(double seconds, char separator)
    {
        var milliseconds = (long)Math.Round(seconds * 1000);
        return string.Create(CultureInfo.InvariantCulture,
            $"{milliseconds / 3600000:00}:{milliseconds / 60000 % 60:00}:{milliseconds / 1000 % 60:00}{separator}{milliseconds % 1000:000}");
    }
}
