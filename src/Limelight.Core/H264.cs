using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using ICSharpCode.SharpZipLib.BZip2;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>Gives the frames of a video by index. The next call overwrites the returned bitmap.</summary>
public interface IFrameSource : IDisposable
{
    SKBitmap Frame(int index);
}

/// <summary>
/// Finds the OpenH264 library of Cisco, which decodes the video in a bundle. Limelight looks in its own folder, then
/// in its cache folder. If the library is in neither, Limelight downloads the binary that Cisco publishes and makes
/// sure that its SHA-256 hash is the published hash.
/// </summary>
public static class H264Library
{
    private const string Version = "2.7.0";

    private sealed record Binary(string File, string Sha256);

    private static readonly Dictionary<string, Binary> Binaries = new()
    {
        ["osx-arm64"] = new($"libopenh264-{Version}-mac-arm64.dylib", "2e1ae3cd10c08328ca03a1f304fd2a1a2a7e5658c6d5a8582101a963f7995ef0"),
        ["osx-x64"] = new($"libopenh264-{Version}-mac-x64.dylib", "31d38bcbe9348e9b44ca38dd08fa1e2af79ffce6521276449ef05e3cd39136f4"),
        ["linux-x64"] = new($"libopenh264-{Version}-linux64.8.so", "1522f873a482923c5ec018a4415e1866898197528828c50f90fd300c94620df3"),
        ["linux-arm64"] = new($"libopenh264-{Version}-linux-arm64.8.so", "9ac664b0154fd0868491c2a904397b8a05779874c0603b8b1f16ad15de1ffd82"),
        ["win-x64"] = new($"openh264-{Version}-win64.dll", "0ef5e7f3b38753b15c13afa0418d4d7805fa228e6adfd3e425bbf758cff1c288"),
        ["win-arm64"] = new($"openh264-{Version}-win-arm64.dll", "2f8f11a40d1450fd5c7afc1c5e38b9f6ba6c95c47582845b16c0bfe154ed75a4"),
    };

    private static readonly Lock Gate = new();

    public static IEnumerable<string> Platforms => Binaries.Keys;

    /// <summary>The name of the library file for a platform.</summary>
    public static string FileName(string platform) => For(platform).File;

    /// <summary>Returns the path of the library for a platform. Downloads the library into the cache folder if necessary.</summary>
    public static string Find(string? platform = null)
    {
        platform ??= Platform.Current;
        var binary = For(platform);

        var beside = Path.Combine(AppContext.BaseDirectory, binary.File);
        if (File.Exists(beside)) return beside;

        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Limelight", "openh264");
        var cached = Path.Combine(folder, binary.File);
        lock (Gate)
        {
            if (!File.Exists(cached)) Download(binary, folder, cached);
        }
        return cached;
    }

    private static Binary For(string platform) => Binaries.TryGetValue(platform, out var binary)
        ? binary
        : throw new ScriptException($"Limelight has no video decoder for the platform {platform}. The platforms are {string.Join(", ", Binaries.Keys)}.");

    private static void Download(Binary binary, string folder, string path)
    {
        var url = $"https://ciscobinary.openh264.org/{binary.File}.bz2";
        byte[] library;
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            using var compressed = client.GetStreamAsync(url).GetAwaiter().GetResult();
            using var memory = new MemoryStream();
            BZip2.Decompress(compressed, memory, isStreamOwner: false);
            library = memory.ToArray();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or BZip2Exception)
        {
            throw new ScriptException($"Limelight cannot download the video decoder from {url}: {e.Message} Put the file {binary.File} into {folder}.", e);
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(library));
        if (hash != binary.Sha256)
            throw new ScriptException($"The video decoder from {url} has the hash {hash}, but the hash must be {binary.Sha256}. Limelight did not keep the file.");

        Directory.CreateDirectory(folder);
        var partial = path + "." + Environment.ProcessId;
        File.WriteAllBytes(partial, library);
        File.Move(partial, path, overwrite: true);
    }
}

/// <summary>
/// Gives the frames of an H.264 file from a bundle by index, with the OpenH264 library. The file is a raw H.264
/// stream where an access unit delimiter starts each frame. A request for the next frame decodes one frame. All other
/// requests decode from the nearest keyframe before the frame, thus a loop that goes back to frame zero has no delay.
/// </summary>
public sealed unsafe class H264Video : IFrameSource
{
    /// <summary>The extension of a video file in a bundle.</summary>
    public const string Extension = ".h264";

    [StructLayout(LayoutKind.Sequential)]
    private struct DecodingParam
    {
        public nint FileNameRestructed;
        public uint CpuLoad;
        public byte TargetDqLayer;
        public int ErrorConcealment;
        public byte ParseOnly;
        public uint VideoPropertySize;
        public int VideoBitstreamType;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BufferInfo
    {
        public int BufferStatus;
        public ulong InTimeStamp;
        public ulong OutTimeStamp;
        public int Width;
        public int Height;
        public int Format;
        public int StrideLuma;
        public int StrideChroma;
        public byte* Y;
        public byte* U;
        public byte* V;
    }

    // The positions of the functions in the function table of the decoder, from codec_api.h of OpenH264.
    private const int InitializeSlot = 0, UninitializeSlot = 1, DecodeFrameNoDelaySlot = 3;
    private const int AccessUnitDelimiter = 9, KeyframeSlice = 5;

    private static readonly Lazy<nint> Library = new(() => NativeLibrary.Load(H264Library.Find()));

    private readonly string _path;
    private readonly byte[] _stream;
    private readonly List<(int Offset, bool Key)> _frames = [];
    private readonly SKBitmap _bitmap;
    private nint* _decoder;
    private int _current = -1;

    public H264Video(string path)
    {
        _path = path;
        _stream = File.ReadAllBytes(path);
        Index();
        if (_frames.Count == 0 || !_frames[0].Key)
            throw new ScriptException($"\"{path}\" is not a video file that this Limelight can read. Compile the script again.");

        nint* decoder;
        var create = (delegate* unmanaged[Cdecl]<nint**, int>)NativeLibrary.GetExport(Library.Value, "WelsCreateDecoder");
        if (create(&decoder) != 0 || decoder == null)
            throw new ScriptException("Limelight cannot start the video decoder.");
        _decoder = decoder;

        var param = new DecodingParam { ErrorConcealment = 0, VideoPropertySize = 8, VideoBitstreamType = 0 };
        if (((delegate* unmanaged[Cdecl]<nint*, DecodingParam*, int>)Slot(InitializeSlot))(_decoder, &param) != 0)
        {
            Destroy();
            throw new ScriptException("Limelight cannot start the video decoder.");
        }

        var info = Decode(0);
        _bitmap = new SKBitmap(new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        Convert(info);
        _current = 0;
    }

    public int Count => _frames.Count;

    /// <summary>
    /// Writes the source part of a video node as a file that this class reads. The file is a raw H.264 stream at the
    /// size of the node and at the given frame rate, with the exact frame count of the part, thus a loop of the file
    /// stays in step with the timeline. An access unit delimiter starts each frame, and a keyframe at each half
    /// second keeps a seek fast. The baseline profile is the profile that OpenH264 decodes fully.
    /// </summary>
    /// <param name="node">The video node.</param>
    /// <param name="fps">The frame rate of the timeline.</param>
    /// <param name="path">The file to write.</param>
    /// <param name="encoder">The ffmpeg encoder, or null for the best H.264 encoder of the ffmpeg on this computer.</param>
    public static void Encode(Node node, int fps, string path, string? encoder = null)
    {
        static string N(double value) => value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
        var (width, height) = VideoSource.FrameSize(node);
        Tools.RunFfmpeg(
            [
                "-ss", N(node.SourceStart), "-i", node.Source, "-an",
                "-vf", $"scale={width}:{height}:out_color_matrix=bt709:out_range=tv,fps={fps},tpad=stop_mode=clone:stop=-1",
                "-frames:v", N(node.SourceFrameCount(fps)),
                .. Encoders.ForBundle(width, height, fps, encoder),
                "-colorspace", "bt709", "-color_range", "tv", "-f", "h264", path,
            ]);
    }

    /// <summary>
    /// Returns a file from <see cref="Encode"/> for a video node of a script, from a cache folder. The preview uses
    /// it, thus a loop, a seek and a step back have no delay. The first call for a source part makes the file.
    /// </summary>
    public static string Cached(Node node, int fps)
    {
        var (width, height) = VideoSource.FrameSize(node);
        var source = new FileInfo(node.Source);
        var key = $"{source.FullName}|{source.Length}|{source.LastWriteTimeUtc.Ticks}|{node.SourceStart}|{node.SourceEnd}|{width}x{height}|{fps}";
        var folder = Path.Combine(Path.GetTempPath(), "limelight", "video");
        var path = Path.Combine(folder, System.Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)))[..24] + Extension);
        if (File.Exists(path)) return path;

        Directory.CreateDirectory(folder);
        var partial = $"{path}.{Guid.NewGuid():N}.partial";
        Encode(node, fps, partial);
        File.Move(partial, path, overwrite: true);
        return path;
    }

    public SKBitmap Frame(int index)
    {
        index = Math.Clamp(index, 0, _frames.Count - 1);
        if (index == _current) return _bitmap;

        var first = _current + 1;
        var key = index;
        while (!_frames[key].Key) key--;
        if (index < first || key >= first) first = key;

        BufferInfo info = default;
        for (var frame = first; frame <= index; frame++) info = Decode(frame);
        Convert(info);
        _current = index;
        return _bitmap;
    }

    private void* Slot(int slot) => ((void**)*_decoder)[slot];

    /// <summary>Finds the start of each frame, and which frames are keyframes.</summary>
    private void Index()
    {
        for (var i = 0; i + 3 < _stream.Length; i++)
        {
            if (_stream[i] != 0 || _stream[i + 1] != 0 || _stream[i + 2] != 1) continue;
            var type = _stream[i + 3] & 0x1f;
            // A start code has three bytes or four bytes. The frame starts at the first zero byte.
            if (type == AccessUnitDelimiter) _frames.Add((i > 0 && _stream[i - 1] == 0 ? i - 1 : i, false));
            else if (type == KeyframeSlice && _frames.Count > 0) _frames[^1] = (_frames[^1].Offset, true);
            i += 3;
        }
    }

    private BufferInfo Decode(int frame)
    {
        var start = _frames[frame].Offset;
        var end = frame + 1 < _frames.Count ? _frames[frame + 1].Offset : _stream.Length;
        BufferInfo info = default;
        byte** planes = stackalloc byte*[3];
        fixed (byte* data = &_stream[start])
        {
            var decode = (delegate* unmanaged[Cdecl]<nint*, byte*, int, byte**, BufferInfo*, int>)Slot(DecodeFrameNoDelaySlot);
            var state = decode(_decoder, data, end - start, planes, &info);
            if (state != 0 || info.BufferStatus != 1)
                throw new ScriptException($"Limelight cannot decode frame {frame} of \"{_path}\". The decoder state is {state}.");
        }
        info.Y = planes[0];
        info.U = planes[1];
        info.V = planes[2];
        return info;
    }

    /// <summary>
    /// Converts a picture from YUV 4:2:0 with the BT.709 matrix and limited range to RGBA. The compile command
    /// writes all video in this form.
    /// </summary>
    private void Convert(BufferInfo info)
    {
        int width = _bitmap.Width, height = _bitmap.Height, rowBytes = _bitmap.RowBytes;
        var pixels = (byte*)_bitmap.GetPixels();

        // Each pair of rows uses one row of the color planes. A large picture uses all processor cores.
        var pairs = (height + 1) / 2;
        if (width * height < 500_000)
            for (var pair = 0; pair < pairs; pair++) ConvertRows(info, pixels, rowBytes, width, height, pair);
        else
            Parallel.For(0, pairs, pair => ConvertRows(info, pixels, rowBytes, width, height, pair));
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void ConvertRows(BufferInfo info, byte* pixels, int rowBytes, int width, int height, int pair)
    {
        var u = info.U + pair * info.StrideChroma;
        var v = info.V + pair * info.StrideChroma;
        for (var row = pair * 2; row < Math.Min(height, pair * 2 + 2); row++)
        {
            var y = info.Y + row * info.StrideLuma;
            var target = pixels + row * rowBytes;
            for (var x = 0; x < width; x++)
            {
                var c = 298 * (y[x] - 16) + 128;
                int d = u[x >> 1] - 128, e = v[x >> 1] - 128;
                target[0] = Clamp((c + 459 * e) >> 8);
                target[1] = Clamp((c - 55 * d - 136 * e) >> 8);
                target[2] = Clamp((c + 541 * d) >> 8);
                target[3] = 255;
                target += 4;
            }
        }
    }

    private static byte Clamp(int value) => (byte)(value < 0 ? 0 : value > 255 ? 255 : value);

    private void Destroy()
    {
        if (_decoder == null) return;
        ((delegate* unmanaged[Cdecl]<nint*, void>)NativeLibrary.GetExport(Library.Value, "WelsDestroyDecoder"))(_decoder);
        _decoder = null;
    }

    public void Dispose()
    {
        if (_decoder != null) ((delegate* unmanaged[Cdecl]<nint*, int>)Slot(UninitializeSlot))(_decoder);
        Destroy();
        _bitmap?.Dispose();
    }
}
