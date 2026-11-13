using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>The size and the duration of a media file. An image has a duration of zero.</summary>
public sealed record MediaInfo(int Width, int Height, double Duration);

/// <summary>Changes an SVG file, which has shapes and no pixels, into a PNG file.</summary>
public interface ISvgImages
{
    /// <summary>The width and the height of the SVG file in its own units.</summary>
    (double Width, double Height) Size(string path);

    /// <summary>Writes a PNG of the SVG file with a number of pixels for each unit, and returns its path.</summary>
    string ToPng(string path, double scale);
}

public static class MediaProbe
{
    public static MediaInfo Image(string path)
    {
        using var codec = SKCodec.Create(path)
            ?? throw new ScriptException($"Limelight cannot read the image \"{path}\".");
        return new MediaInfo(codec.Info.Width, codec.Info.Height, 0);
    }

    /// <summary>The duration of the audio of a file. The file can be an audio file or a video file.</summary>
    public static double Audio(string path)
    {
        using var json = Probe(path, "a:0", "stream=codec_type:format=duration");
        if (json.RootElement.GetProperty("streams").GetArrayLength() == 0)
            throw new ScriptException($"The file \"{path}\" has no audio stream.");
        return Duration(json);
    }

    public static MediaInfo Video(string path)
    {
        using var json = Probe(path, "v:0", "stream=width,height:format=duration");
        var streams = json.RootElement.GetProperty("streams");
        if (streams.GetArrayLength() == 0)
            throw new ScriptException($"The file \"{path}\" has no video stream.");
        return new MediaInfo(streams[0].GetProperty("width").GetInt32(), streams[0].GetProperty("height").GetInt32(), Duration(json));
    }

    private static double Duration(JsonDocument json) =>
        json.RootElement.GetProperty("format").TryGetProperty("duration", out var value)
            ? double.Parse(value.GetString()!, CultureInfo.InvariantCulture)
            : 0;

    private static JsonDocument Probe(string path, string stream, string entries)
    {
        var start = new ProcessStartInfo(Tools.Ffprobe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in (string[])["-v", "error", "-select_streams", stream, "-show_entries", entries, "-of", "json", path])
            start.ArgumentList.Add(argument);

        string text;
        try
        {
            using var process = Process.Start(start)!;
            var errors = process.StandardError.ReadToEndAsync();
            text = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new ScriptException($"Limelight cannot read the file \"{path}\": {errors.Result.Trim()}");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException(Tools.Missing("ffprobe"), e);
        }

        return JsonDocument.Parse(text);
    }
}

/// <summary>
/// Gives the frames of a video file by index, at a fixed size and a fixed frame rate. An ffmpeg process decodes the
/// frames in sequence, thus a request for the next frame is fast. A request for an earlier frame or for a frame far
/// ahead starts the process again at that frame. The preview and the render use this for the assets of a script.
/// </summary>
public sealed class VideoSource : IFrameSource
{
    private readonly string _path;
    private readonly double _start;
    private readonly int _fps;
    private readonly byte[] _buffer;
    private readonly SKBitmap _bitmap;
    private Process? _process;
    private int _current = -1;

    public VideoSource(string path, double start, int width, int height, int fps)
    {
        _path = path;
        _start = start;
        _fps = fps;
        _bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        _buffer = new byte[width * height * 4];
    }

    /// <summary>The size of the frames that a video node needs. Even sides keep the scale filter of ffmpeg exact.</summary>
    public static (int Width, int Height) FrameSize(Node node) =>
        (Math.Max(2, (int)Math.Round(node.Width) / 2 * 2), Math.Max(2, (int)Math.Round(node.Height) / 2 * 2));

    /// <summary>Returns the frame at the index. The next call overwrites the returned bitmap.</summary>
    public SKBitmap Frame(int index)
    {
        if (index == _current) return _bitmap;
        if (_process is null || index < _current || index - _current > _fps * 2) Restart(index);

        var stream = _process!.StandardOutput.BaseStream;
        while (_current < index)
        {
            try
            {
                stream.ReadExactly(_buffer);
            }
            catch (EndOfStreamException)
            {
                // The source has no more frames, thus the last frame stays.
                _current = index;
                return _bitmap;
            }
            _current++;
        }
        Marshal.Copy(_buffer, 0, _bitmap.GetPixels(), _buffer.Length);
        return _bitmap;
    }

    private void Restart(int index)
    {
        Stop();
        var start = new ProcessStartInfo(Tools.Ffmpeg) { RedirectStandardOutput = true, UseShellExecute = false };
        string[] arguments =
        [
            "-v", "error", "-nostdin",
            "-ss", (_start + (double)index / _fps).ToString("0.######", CultureInfo.InvariantCulture),
            "-i", _path, "-an",
            "-vf", $"scale={_bitmap.Width}:{_bitmap.Height},fps={_fps}",
            "-f", "rawvideo", "-pix_fmt", "rgba", "-",
        ];
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        try
        {
            _process = Process.Start(start)!;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException(Tools.Missing("ffmpeg"), e);
        }
        _current = index - 1;
    }

    private void Stop()
    {
        if (_process is null) return;
        try
        {
            if (!_process.HasExited) _process.Kill();
        }
        catch (InvalidOperationException)
        {
            // The process ended between the check and the stop.
        }
        _process.Dispose();
        _process = null;
    }

    public void Dispose()
    {
        Stop();
        _bitmap.Dispose();
    }
}
