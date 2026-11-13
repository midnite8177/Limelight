using System.Globalization;
using System.Text;
using SkiaSharp;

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

    /// <summary>The size of the text of a caption in a frame, in pixels.</summary>
    public static float TextSize(Timeline timeline) => timeline.Height / 22f;

    /// <summary>
    /// The lines of a caption and the box that they show in, at the bottom center of the frame. A caption that is
    /// wider than 90 % of the frame goes on to a new line.
    /// </summary>
    public static (TextBlock Lines, SKRect Box) Layout(Timeline timeline, Caption caption, SKFont font)
    {
        var size = TextSize(timeline);
        var block = TextLayout.Balanced(caption.Text, font, timeline.Width * 0.9f, size * 1.3f);
        float padding = size * 0.5f, bottom = timeline.Height - size * 1.2f, center = timeline.Width / 2f;
        var top = bottom - block.Lines.Count * block.LineHeight - padding;
        return (block, new SKRect(center - block.Width / 2 - padding, top, center + block.Width / 2 + padding, bottom));
    }

    private static string Stamp(double seconds, char separator)
    {
        var milliseconds = (long)Math.Round(seconds * 1000);
        return string.Create(CultureInfo.InvariantCulture,
            $"{milliseconds / 3600000:00}:{milliseconds / 60000 % 60:00}:{milliseconds / 1000 % 60:00}{separator}{milliseconds % 1000:000}");
    }
}
