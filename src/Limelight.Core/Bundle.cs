using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Limelight.Core;

/// <summary>
/// A folder that holds a presentation in the form that the live player needs: the timeline as data, and each asset
/// prepared for fast playback. The player reads a bundle with no script engine.
/// </summary>
public static class Bundle
{
    /// <summary>The name of the file in the bundle that holds the timeline.</summary>
    public const string TimelineFile = "presentation.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        WriteIndented = true,
    };

    private sealed record SegmentData(double Start, double End, double From, double To, string Easing);
    private sealed record TrackData(double Initial, List<SegmentData>? Segments);
    private sealed record NodeData(
        NodeKind Kind, string? Text, double Width, double Height, double Size, string? Fill, double Start,
        string? Source, double SourceEnd, bool Loop, bool Ambient, Dictionary<string, TrackData> Tracks);
    private sealed record SceneData(string Name, double Start, double End, List<NodeData> Nodes);
    private sealed record ClipData(string Source, double Time, double SourceEnd, double Duration, bool Loop, double Volume, double FadeIn, double FadeOut);
    private sealed record TimelineData(
        int Version, int Width, int Height, int Fps, string Background,
        List<SceneData> Scenes, List<Mark>? Marks, List<ClipData>? Audio);

    /// <summary>The extension of a bundle file.</summary>
    public const string Extension = ".limelight";

    /// <summary>True if the path is a bundle file or a bundle folder.</summary>
    public static bool IsBundle(string path) => File.Exists(Path.Combine(path, TimelineFile)) || IsBundleFile(path);

    private static bool IsBundleFile(string path)
    {
        if (!File.Exists(path) || !path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            using var archive = ZipFile.OpenRead(path);
            return archive.GetEntry(TimelineFile) is not null;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>
    /// Writes the bundle as one file. The file is a ZIP archive of the bundle folder with no compression, because the
    /// video and the audio in it are compressed already.
    /// </summary>
    public static void WriteFile(Timeline timeline, string file, bool withoutFfmpeg = false)
    {
        var folder = Directory.CreateTempSubdirectory("limelight-bundle").FullName;
        try
        {
            Write(timeline, folder, withoutFfmpeg);
            File.Delete(file);
            ZipFile.CreateFromDirectory(folder, file, CompressionLevel.NoCompression, includeBaseDirectory: false);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Extracts a bundle file to a folder in the temporary directory of the computer and returns the folder. A file
    /// that did not change since the last call uses the same folder again.
    /// </summary>
    private static string Extract(string file)
    {
        var info = new FileInfo(file);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}")))[..16];
        var folder = Path.Combine(Path.GetTempPath(), "limelight", key);
        if (File.Exists(Path.Combine(folder, TimelineFile))) return folder;

        // The timeline file goes last, thus a folder that has it is complete.
        var partial = folder + ".partial";
        if (Directory.Exists(partial)) Directory.Delete(partial, recursive: true);
        ZipFile.ExtractToDirectory(file, partial);
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Directory.Move(partial, folder);
        return folder;
    }

    /// <summary>
    /// Writes the bundle. Each video part becomes a video file at the size of its node and at the frame rate of the
    /// timeline, with only the frames of the part. Each audio part becomes a compressed audio file.
    /// </summary>
    /// <param name="timeline">The timeline to write.</param>
    /// <param name="folder">The folder of the bundle.</param>
    /// <param name="withoutFfmpeg">
    /// True to write a bundle that plays on a computer with no ffmpeg. Each video part is then a frame file and each
    /// audio part is a file of samples. These files are many times larger than compressed files.
    /// </param>
    public static void Write(Timeline timeline, string folder, bool withoutFfmpeg = false)
    {
        Directory.CreateDirectory(folder);
        var files = new Dictionary<string, string>();

        string Prepare(string key, string extension, Action<string> make)
        {
            if (files.TryGetValue(key, out var name)) return name;
            name = $"{files.Count + 1:000}{extension}";
            make(Path.Combine(folder, name));
            return files[key] = name;
        }

        NodeData Node(Node node)
        {
            string? source = null;
            if (node.Kind == NodeKind.Image)
            {
                source = Prepare($"image|{node.Source}", Path.GetExtension(node.Source), path => File.Copy(node.Source, path, overwrite: true));
            }
            else if (node.Kind == NodeKind.Video)
            {
                var (width, height) = VideoSource.FrameSize(node);
                var count = node.SourceFrameCount(timeline.Fps);
                var key = $"video|{node.Source}|{N(node.SourceStart)}|{N(node.SourceEnd)}|{width}x{height}";
                source = withoutFfmpeg
                    ? Prepare(key, FramePack.Extension, path =>
                    {
                        using var frames = new VideoSource(node.Source, node.SourceStart, width, height, timeline.Fps);
                        FramePack.Write(path, frames, width, height, count);
                    })
                    // The file has the exact frame count of the part, thus a loop of the file stays in step with the
                    // timeline. A keyframe at each half second keeps a seek fast.
                    : Prepare(key, ".mp4", path => Ffmpeg(
                        "-ss", N(node.SourceStart), "-i", node.Source, "-an",
                        "-vf", $"scale={width}:{height},fps={timeline.Fps},tpad=stop_mode=clone:stop=-1",
                        "-frames:v", N(count), "-c:v", "libx264", "-crf", "18", "-bf", "0",
                        "-g", N(Math.Max(1, timeline.Fps / 2)), "-pix_fmt", "yuv420p", path));
            }
            return new NodeData(node.Kind, node.Kind == NodeKind.Text ? node.Text : null, node.Width, node.Height, node.Size,
                source is null ? node.Fill : null, node.Start, source, node.SourceEnd - node.SourceStart, node.Loop, node.Ambient,
                node.Tracks.ToDictionary(p => p.Key, p => new TrackData(p.Value.Initial,
                    p.Value.Segments.Count == 0 ? null : [.. p.Value.Segments.Select(s => new SegmentData(s.Start, s.End, s.From, s.To, s.Easing))])));
        }

        ClipData Clip(AudioClip clip)
        {
            string[] codec = withoutFfmpeg ? ["-c:a", "pcm_s16le"] : ["-c:a", "aac", "-b:a", "192k"];
            var source = Prepare($"audio|{clip.Source}|{N(clip.SourceStart)}|{N(clip.SourceEnd)}", withoutFfmpeg ? ".wav" : ".m4a", path => Ffmpeg(
            [
                "-ss", N(clip.SourceStart), "-i", clip.Source, "-t", N(clip.SourceEnd - clip.SourceStart), "-vn",
                "-ac", N(AudioMix.Channels), "-ar", N(AudioMix.SampleRate), .. codec, path,
            ]));
            return new ClipData(source, clip.Time, clip.SourceEnd - clip.SourceStart, clip.Duration, clip.Loop, clip.Volume, clip.FadeIn, clip.FadeOut);
        }

        var data = new TimelineData(1, timeline.Width, timeline.Height, timeline.Fps, timeline.Background,
            [.. timeline.Scenes.Select(s => new SceneData(s.Name, s.Start, s.End, [.. s.Nodes.Select(Node)]))],
            [.. timeline.Marks],
            [.. timeline.Audio.Select(Clip)]);
        File.WriteAllText(Path.Combine(folder, TimelineFile), JsonSerializer.Serialize(data, Options));
    }

    /// <summary>Reads the timeline of a bundle file or a bundle folder.</summary>
    public static Timeline Read(string folder)
    {
        if (IsBundleFile(folder)) folder = Extract(folder);
        var path = Path.Combine(folder, TimelineFile);
        if (!File.Exists(path))
            throw new ScriptException($"\"{folder}\" is not a bundle, because it has no {TimelineFile} file.");

        TimelineData data;
        try
        {
            data = JsonSerializer.Deserialize<TimelineData>(File.ReadAllText(path), Options)
                ?? throw new JsonException("The file is empty.");
        }
        catch (JsonException e)
        {
            throw new ScriptException($"Limelight cannot read the bundle \"{folder}\": {e.Message}", e);
        }
        if (data.Version != 1)
            throw new ScriptException($"The bundle \"{folder}\" has version {data.Version}. This Limelight reads version 1. Compile the script again.");

        string Source(string? name) => name is null ? "" : Path.GetFullPath(name, Path.GetFullPath(folder));

        Node Node(NodeData node)
        {
            var result = new Node
            {
                Kind = node.Kind,
                Text = node.Text ?? "",
                Width = node.Width,
                Height = node.Height,
                Size = node.Size,
                Fill = node.Fill ?? "#ffffff",
                Start = node.Start,
                Source = Source(node.Source),
                SourceEnd = node.SourceEnd,
                Loop = node.Loop,
                Ambient = node.Ambient,
                Prepared = node.Kind == NodeKind.Video,
            };
            foreach (var (name, track) in node.Tracks)
            {
                var target = result.Tracks[name] = new Track(track.Initial);
                foreach (var s in track.Segments ?? []) target.Add(new Segment(s.Start, s.End, s.From, s.To, s.Easing));
            }
            return result;
        }

        return new Timeline(data.Width, data.Height, data.Fps, data.Background,
            [.. data.Scenes.Select(s => new Scene(s.Name, s.Start, s.End, [.. s.Nodes.Select(Node)]))],
            data.Marks ?? [])
        {
            Audio = [.. (data.Audio ?? []).Select(c => new AudioClip(Source(c.Source), c.Time, 0, c.SourceEnd, c.Duration, c.Loop, c.Volume, c.FadeIn, c.FadeOut))],
        };
    }

    private static void Ffmpeg(params string[] arguments)
    {
        var start = new ProcessStartInfo(Tools.Ffmpeg) { RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in (string[])["-v", "error", "-nostdin", "-y", .. arguments]) start.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(start)!;
            var errors = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new ScriptException($"ffmpeg failed to prepare an asset for the bundle:\n{errors.Trim()}");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException(Tools.Missing("ffmpeg"), e);
        }
    }

    private static string N(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
}
