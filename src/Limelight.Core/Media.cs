using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>The size and the duration of a media file. An image has a duration of zero.</summary>
public sealed record MediaInfo(int Width, int Height, double Duration);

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
        var start = new ProcessStartInfo("ffprobe") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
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
            throw new ScriptException("Limelight cannot start ffprobe. Install ffmpeg and make sure that it is on PATH.", e);
        }

        return JsonDocument.Parse(text);
    }
}

/// <summary>
/// Gives the frames of a video file by index. An ffmpeg process decodes the frames in sequence, thus a request for
/// the next frame is fast. A request for an earlier frame or for a frame far ahead starts the process again at that
/// frame.
///
/// A prepared file is a video part from a bundle: it has the size and the frame rate that the node needs, and only
/// the frames of the part. For a prepared file with a loop, one process plays the file again and again, thus the
/// end of the loop has no delay.
/// </summary>
public sealed class VideoSource : IFrameSource
{
    private readonly string _path;
    private readonly double _start;
    private readonly int _fps;
    private readonly bool _prepared;
    private readonly int _loopFrames;
    private readonly byte[] _buffer;
    private readonly SKBitmap _bitmap;
    private Process? _process;
    private int _current = -1;

    /// <param name="path">The video file.</param>
    /// <param name="start">The time in the file of frame zero, in seconds.</param>
    /// <param name="width">The width of the frames that the source gives.</param>
    /// <param name="height">The height of the frames that the source gives.</param>
    /// <param name="fps">The frame rate of the frames that the source gives.</param>
    /// <param name="prepared">True if the file is a prepared file.</param>
    /// <param name="loopFrames">For a prepared file with a loop, the number of frames in the file. If not, zero.</param>
    public VideoSource(string path, double start, int width, int height, int fps, bool prepared = false, int loopFrames = 0)
    {
        _path = path;
        _start = start;
        _fps = fps;
        _prepared = prepared;
        _loopFrames = prepared ? loopFrames : 0;
        _bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        _buffer = new byte[width * height * 4];
    }

    /// <summary>The size of the frames that a video node needs. Even sides keep the scale filter of ffmpeg exact.</summary>
    public static (int Width, int Height) FrameSize(Node node) =>
        (Math.Max(2, (int)Math.Round(node.Width) / 2 * 2), Math.Max(2, (int)Math.Round(node.Height) / 2 * 2));

    /// <summary>Starts the ffmpeg process before the first request for a frame, thus that request has no delay.</summary>
    public void Warm()
    {
        if (_process is null) Restart(0);
    }

    /// <summary>Returns the frame at the index. The next call overwrites the returned bitmap.</summary>
    public SKBitmap Frame(int index)
    {
        if (index == _current) return _bitmap;

        var ahead = index - _current;
        if (ahead < 0 && _loopFrames > 0) ahead += _loopFrames;
        if (_process is null || ahead < 0 || ahead > _fps * 2)
        {
            Restart(index);
            ahead = 1;
        }

        for (; ahead > 0; ahead--)
        {
            if (Read()) continue;
            if (_loopFrames == 0) break;
            // A process that started in the middle of the loop came to the end of the file. The next process plays
            // the file from its start again and again.
            Restart(0);
            if (!Read()) break;
        }
        _current = index;
        Marshal.Copy(_buffer, 0, _bitmap.GetPixels(), _buffer.Length);
        return _bitmap;
    }

    /// <summary>Reads the next frame into the buffer. Returns false if the process has no more frames, and the last frame stays.</summary>
    private bool Read()
    {
        try
        {
            _process!.StandardOutput.BaseStream.ReadExactly(_buffer);
            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }

    private void Restart(int index)
    {
        Stop();
        var start = new ProcessStartInfo("ffmpeg") { RedirectStandardOutput = true, UseShellExecute = false };
        var time = (_start + (double)index / _fps).ToString("0.######", CultureInfo.InvariantCulture);
        // ffmpeg cannot seek and play in a loop in one process: each loop then starts at the seek time.
        string[] input = _loopFrames > 0 && index == 0 ? ["-stream_loop", "-1", "-i", _path] : ["-ss", time, "-i", _path];
        string[] filter = _prepared ? [] : ["-vf", $"scale={_bitmap.Width}:{_bitmap.Height},fps={_fps}"];
        foreach (var argument in (string[])["-v", "error", "-nostdin", .. input, "-an", .. filter, "-f", "rawvideo", "-pix_fmt", "rgba", "-"])
            start.ArgumentList.Add(argument);
        try
        {
            _process = Process.Start(start)!;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException("Limelight cannot start ffmpeg. Install ffmpeg and make sure that it is on PATH.", e);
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
