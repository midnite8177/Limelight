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
        NodeKind Kind, int? Parent, string? Text, double Width, double Height, double Size, string? Fill, double Start,
        string? Source, double SourceEnd, bool Loop, bool Ambient, string? Font, bool Bold, bool Mono, TextAlign Align, double LineHeight,
        NodeOnly Only, double Radius, string? Stroke, double StrokeWidth, double[]? Points, int AnchorX, int AnchorY, bool Arrow, bool Fixed,
        string[]? Gradient, double GradientAngle, bool Radial, Shadow? Shadow, double BackdropBlur, List<TextSpan>? Spans,
        Dictionary<string, TrackData> Tracks, string? Blend = null, ClipShape? Clip = null, string? Effect = null,
        SceneData? Inner = null, string? InnerBackground = null, bool Sprite = false, List<StateTest>? When = null);
    private sealed record SceneData(string Name, double Start, double End, double FadeIn, double FadeOut, Dictionary<string, TrackData>? Camera, List<NodeData> Nodes,
        string? Transition = null, double TransitionTime = 0, string? Title = null, double Target = 0, string? Effect = null);
    private sealed record ClipData(string Source, double Time, double SourceEnd, double Duration, bool Loop, double Volume, double FadeIn, double FadeOut,
        bool Speech = false, double Duck = 1);
    private sealed record TimelineData(
        int Version, int Width, int Height, int Fps, string Background, string[]? BackgroundGradient, double BackgroundAngle, double Perspective,
        List<SceneData> Scenes, List<Mark>? Marks, List<ClipData>? Audio, List<Caption>? Captions, List<Note>? Notes = null, double Loudness = 0, Dictionary<string, double>? State = null, string? Thumbnail = null, List<WaitLoop>? Waits = null, List<Question>? Questions = null);

    private const string ThumbnailFile = "thumbnail.png";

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
    public static void WriteFile(Timeline timeline, string file)
    {
        var folder = Directory.CreateTempSubdirectory("limelight-bundle").FullName;
        try
        {
            Write(timeline, folder);
            // An earlier Limelight wrote a bundle as a folder. The file replaces that folder, but no other folder.
            if (Directory.Exists(file))
            {
                if (!File.Exists(Path.Combine(file, TimelineFile)))
                    throw new ScriptException($"Limelight cannot write the bundle \"{file}\", because a folder has that name.");
                Directory.Delete(file, recursive: true);
            }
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

        var partial = $"{folder}.{Guid.NewGuid():N}.partial";
        ZipFile.ExtractToDirectory(file, partial);
        // A folder that has the timeline file is complete, because the move puts the full folder in place in one
        // step. A different process can make that folder first. This process then uses it and never deletes it,
        // because the other process reads from it.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Move(partial, folder);
                break;
            }
            catch (IOException) when (File.Exists(Path.Combine(folder, TimelineFile)))
            {
                Directory.Delete(partial, recursive: true);
                break;
            }
            catch (IOException) when (attempt == 0 && Directory.Exists(folder))
            {
                // The folder is a part of an extraction that stopped early.
                Directory.Delete(folder, recursive: true);
            }
        }
        return folder;
    }

    /// <summary>
    /// Writes the bundle. Each video part becomes an H.264 file at the size of its node and at the frame rate of the
    /// timeline, with only the frames of the part. Each audio part becomes an Opus file. The live player decodes the
    /// two with no ffmpeg.
    /// </summary>
    /// <param name="timeline">The timeline to write.</param>
    /// <param name="folder">The folder of the bundle.</param>
    public static void Write(Timeline timeline, string folder)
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

        NodeData Node(Node node, IReadOnlyList<Node> nodes)
        {
            string? source = null;
            if (node.Kind is NodeKind.Image or NodeKind.Lottie)
            {
                source = Prepare($"image|{node.Source}", Path.GetExtension(node.Source), path => File.Copy(node.Source, path, overwrite: true));
            }
            else if (node.Kind == NodeKind.Video)
            {
                var (width, height) = VideoSource.FrameSize(node);
                source = Prepare($"video|{node.Source}|{N(node.SourceStart)}|{N(node.SourceEnd)}|{width}x{height}", H264Video.Extension,
                    path => H264Video.Encode(node, timeline.Fps, path));
            }
            var font = node.Font.Length == 0 ? null
                : Prepare($"font|{node.Font}", Path.GetExtension(node.Font), path => File.Copy(node.Font, path, overwrite: true));
            return new NodeData(node.Kind, node.Parent is null ? null : nodes.Index().First(n => n.Item == node.Parent).Index, node.Kind is NodeKind.Text or NodeKind.Shader or NodeKind.Particles ? node.Text : null, node.Width, node.Height, node.Size,
                source is null ? node.Fill : null, node.Start, source, node.SourceEnd - node.SourceStart, node.Loop, node.Ambient, font, node.Bold, node.Mono, node.Align, node.LineHeight,
                node.Only, node.Radius, node.Stroke.Length > 0 ? node.Stroke : null, node.StrokeWidth,
                node.Kind == NodeKind.Line ? [.. node.Points.SelectMany(point => (double[])[point.X, point.Y])] : null, node.AnchorX, node.AnchorY, node.Arrow,
                node.Parent is null && node.Camera is null,
                node.Gradient.Count > 0 ? [.. node.Gradient] : null, node.GradientAngle, node.Radial, node.Shadow, node.BackdropBlur,
                node.Spans.Count > 0 ? [.. node.Spans] : null, Tracks(node), node.Blend.Length > 0 ? node.Blend : null, node.Clip, node.Effect.Length > 0 ? node.Effect : null,
                node.Inner is { } inner ? Scene(inner.Scenes[0]) : null, node.Inner is { Clear: false } filled ? filled.Background : null, node.Sprite, node.When is { Count: > 0 } when ? [.. when] : null);
        }

        // The scene of an embed node goes through this function also, thus its nodes and its files go into the bundle.
        SceneData Scene(Scene s) => new SceneData(s.Name, s.Start, s.End, s.FadeIn, s.FadeOut, s.Camera is null ? null : Tracks(s.Camera), [.. s.Nodes.Select(n => Node(n, s.Nodes))],
            s.Transition.Length > 0 ? s.Transition : null, s.TransitionTime, s.Title.Length > 0 ? s.Title : null, s.Target, s.Effect.Length > 0 ? s.Effect : null);

        static Dictionary<string, TrackData> Tracks(Node node) => node.Tracks.ToDictionary(p => p.Key, p => new TrackData(p.Value.Initial,
            p.Value.Segments.Count == 0 ? null : [.. p.Value.Segments.Select(s => new SegmentData(s.Start, s.End, s.From, s.To, s.Easing))]));

        ClipData Clip(AudioClip clip)
        {
            var source = Prepare($"audio|{clip.Source}|{N(clip.SourceStart)}|{N(clip.SourceEnd)}", AudioMixer.Extension, path => Tools.RunFfmpeg(
            [
                "-ss", N(clip.SourceStart), "-i", clip.Source, "-t", N(clip.SourceEnd - clip.SourceStart), "-vn",
                "-ac", N(AudioMix.Channels), "-ar", N(AudioMix.SampleRate), .. Encoders.ForOpus(), "-f", "ogg", path,
            ]));
            return new ClipData(source, clip.Time, clip.SourceEnd - clip.SourceStart, clip.Duration, clip.Loop, clip.Volume, clip.FadeIn, clip.FadeOut, clip.Speech, clip.Duck);
        }

        // The thumbnail is one picture, thus the bundle holds it as a picture file and not as nodes.
        string? thumbnail = null;
        if (Thumbnails.Png(timeline, Math.Max(timeline.Width, timeline.Height)) is { } png)
        {
            thumbnail = ThumbnailFile;
            File.WriteAllBytes(Path.Combine(folder, thumbnail), png);
        }

        var data = new TimelineData(1, timeline.Width, timeline.Height, timeline.Fps, timeline.Background,
            timeline.BackgroundGradient.Count > 0 ? [.. timeline.BackgroundGradient] : null, timeline.BackgroundAngle, timeline.Perspective,
            [.. timeline.Scenes.Select(Scene)],
            [.. timeline.Marks],
            [.. timeline.Audio.Select(Clip)],
            [.. timeline.Captions],
            timeline.Notes.Count > 0 ? [.. timeline.Notes] : null,
            timeline.Loudness,
            timeline.State.Count > 0 ? new Dictionary<string, double>(timeline.State) : null,
            thumbnail,
            timeline.Waits.Count > 0 ? [.. timeline.Waits] : null,
            timeline.Questions.Count > 0 ? [.. timeline.Questions] : null);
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

        static void Restore(Node node, Dictionary<string, TrackData> tracks)
        {
            foreach (var (name, track) in tracks)
            {
                var target = node.Tracks[name] = new Track(track.Initial);
                foreach (var s in track.Segments ?? []) target.Add(new Segment(s.Start, s.End, s.From, s.To, s.Easing));
            }
        }

        Node Camera(SceneData scene)
        {
            var camera = new Node { Kind = NodeKind.Group, Width = data.Width, Height = data.Height };
            camera.Tracks[Limelight.Core.Node.X] = new Track(data.Width / 2.0);
            camera.Tracks[Limelight.Core.Node.Y] = new Track(data.Height / 2.0);
            if (scene.Camera is not null) Restore(camera, scene.Camera);
            return camera;
        }

        Node Node(NodeData node, List<Node> earlier, Node camera)
        {
            var result = new Node
            {
                Kind = node.Kind,
                Camera = node.Parent is null && !node.Fixed ? camera : null,
                Gradient = node.Gradient ?? [],
                GradientAngle = node.GradientAngle,
                Radial = node.Radial,
                Shadow = node.Shadow,
                BackdropBlur = node.BackdropBlur,
                Blend = node.Blend ?? "",
                Effect = node.Effect ?? "",
                When = node.When,
                Inner = node.Inner is null ? null : new Timeline(data.Width, data.Height, data.Fps, node.InnerBackground ?? "#000000", [ReadScene(node.Inner)], [])
                {
                    Perspective = data.Perspective, Clear = node.InnerBackground is null,
                },
                Clip = node.Clip,
                Spans = node.Spans ?? [],
                Parent = node.Parent is { } parent ? earlier[parent] : null,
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
                Font = Source(node.Font),
                Bold = node.Bold,
                Mono = node.Mono,
                Align = node.Align,
                LineHeight = node.LineHeight,
                Only = node.Only,
                Radius = node.Radius,
                Stroke = node.Stroke ?? "",
                StrokeWidth = node.StrokeWidth,
                Points = [.. (node.Points ?? []).Chunk(2).Select(pair => (pair[0], pair[1]))],
                AnchorX = node.AnchorX,
                AnchorY = node.AnchorY,
                Arrow = node.Arrow,
            };
            Restore(result, node.Tracks);
            result.Sprite = node.Sprite;
            earlier.Add(result);
            return result;
        }

        Scene ReadScene(SceneData s)
        {
            var nodes = new List<Node>();
            var camera = Camera(s);
            return new Scene(s.Name, s.Start, s.End, [.. s.Nodes.Select(n => Node(n, nodes, camera))]) { FadeIn = s.FadeIn, FadeOut = s.FadeOut, Camera = camera, Transition = s.Transition ?? "", TransitionTime = s.TransitionTime, Title = s.Title ?? "", Target = s.Target, Effect = s.Effect ?? "" };
        }

        return new Timeline(data.Width, data.Height, data.Fps, data.Background,
            [.. data.Scenes.Select(ReadScene)],
            data.Marks ?? [])
        {
            Captions = data.Captions ?? [],
            Notes = data.Notes ?? [],
            Perspective = data.Perspective,
            Waits = data.Waits ?? [],
            Questions = data.Questions ?? [],
            Thumbnail = data.Thumbnail is null ? null : new Thumbnail(null, 0, Source(data.Thumbnail)),
            Loudness = data.Loudness,
            State = data.State ?? [],
            BackgroundGradient = data.BackgroundGradient ?? [],
            BackgroundAngle = data.BackgroundAngle,
            Audio = [.. (data.Audio ?? []).Select(c => new AudioClip(Source(c.Source), c.Time, 0, c.SourceEnd, c.Duration, c.Loop, c.Volume, c.FadeIn, c.FadeOut, c.Speech, c.Duck))],
        };
    }

    private static string N(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);
}
