using System.Globalization;
using System.Text;

namespace Limelight.Core;

/// <summary>Writes the chapters of a presentation: one chapter for each scene, with the title of the scene.</summary>
public static class Chapters
{
    /// <summary>
    /// The chapters as lines of a time and a title, such as "1:05 Why a script". A video service reads these lines
    /// from the description of a video.
    /// </summary>
    public static string ToText(Timeline timeline)
    {
        var hours = timeline.Duration >= 3600;
        // The first chapter starts at zero, thus it includes a thumbnail at the start of the MP4.
        return string.Concat(timeline.Scenes.Select((scene, index) =>
        {
            var seconds = index == 0 ? 0 : (int)Math.Floor(scene.Start);
            var time = hours ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}" : $"{seconds / 60}:{seconds % 60:00}";
            return $"{time} {scene.Label}\n";
        }));
    }

    /// <summary>The chapters in the metadata format of ffmpeg, which the encoder writes into the MP4.</summary>
    public static string ToFfmetadata(Timeline timeline)
    {
        var text = new StringBuilder(";FFMETADATA1\n");
        foreach (var scene in timeline.Scenes)
        {
            var start = ReferenceEquals(scene, timeline.Scenes[0]) ? 0 : scene.Start;
            text.Append("[CHAPTER]\nTIMEBASE=1/1000\n")
                .Append(CultureInfo.InvariantCulture, $"START={(long)Math.Round(start * 1000)}\n")
                .Append(CultureInfo.InvariantCulture, $"END={(long)Math.Round(scene.End * 1000)}\n")
                .Append("title=").Append(Escape(scene.Label)).Append('\n');
        }
        return text.ToString();
    }

    /// <summary>A text with a backslash before each character that has a function in the metadata format.</summary>
    private static string Escape(string text)
    {
        var result = new StringBuilder();
        foreach (var character in text.ReplaceLineEndings(" "))
        {
            if (character is '=' or ';' or '#' or '\\') result.Append('\\');
            result.Append(character);
        }
        return result.ToString();
    }
}
