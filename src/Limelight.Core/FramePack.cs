using System.Buffers.Binary;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>Gives the frames of a video by index. The next call overwrites the returned bitmap.</summary>
public interface IFrameSource : IDisposable
{
    SKBitmap Frame(int index);
}

/// <summary>
/// A file that holds the frames of one video part as JPEG images, with an index. A read of a frame needs no other
/// frame and no ffmpeg process, thus a loop, a seek and the first frame all cost the same.
///
/// The file has a header of 20 bytes: the text "LLFP", then the version, the width, the height and the frame count
/// as 32-bit integers. The index follows: one 64-bit offset for each frame, and one more for the end of the last
/// frame. The JPEG images follow the index. All integers are little endian.
/// </summary>
public sealed class FramePack : IFrameSource
{
    public const string Extension = ".frames";

    private const int HeaderSize = 20;
    private static ReadOnlySpan<byte> Magic => "LLFP"u8;

    private readonly FileStream _file;
    private readonly long[] _offsets;
    private readonly SKBitmap _bitmap;
    private byte[] _buffer = [];
    private int _current = -1;

    public FramePack(string path)
    {
        _file = File.OpenRead(path);
        Span<byte> header = stackalloc byte[HeaderSize];
        if (_file.Read(header) != HeaderSize || !header[..4].SequenceEqual(Magic) || BinaryPrimitives.ReadInt32LittleEndian(header[4..]) != 1)
        {
            _file.Dispose();
            throw new ScriptException($"\"{path}\" is not a frame file that this Limelight can read. Compile the script again.");
        }
        int width = BinaryPrimitives.ReadInt32LittleEndian(header[8..]), height = BinaryPrimitives.ReadInt32LittleEndian(header[12..]);
        var count = BinaryPrimitives.ReadInt32LittleEndian(header[16..]);

        var index = new byte[(count + 1) * 8];
        _file.ReadExactly(index);
        _offsets = new long[count + 1];
        for (var i = 0; i <= count; i++) _offsets[i] = BinaryPrimitives.ReadInt64LittleEndian(index.AsSpan(i * 8));
        _bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
    }

    public int Count => _offsets.Length - 1;

    public SKBitmap Frame(int index)
    {
        index = Math.Clamp(index, 0, Count - 1);
        if (index == _current) return _bitmap;

        var size = (int)(_offsets[index + 1] - _offsets[index]);
        if (_buffer.Length < size) _buffer = new byte[size];
        _file.Position = _offsets[index];
        _file.ReadExactly(_buffer, 0, size);

        using var data = SKData.CreateCopy(_buffer.AsSpan(0, size));
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.GetPixels(_bitmap.Info, _bitmap.GetPixels()) != SKCodecResult.Success)
            throw new ScriptException($"Limelight cannot read frame {index} of \"{_file.Name}\".");
        _current = index;
        return _bitmap;
    }

    /// <summary>Writes a frame file from the frames of a source, in sequence from frame zero.</summary>
    public static void Write(string path, IFrameSource source, int width, int height, int count)
    {
        using var file = File.Create(path);
        var offsets = new long[count + 1];
        file.Position = HeaderSize + offsets.Length * 8;
        for (var i = 0; i < count; i++)
        {
            offsets[i] = file.Position;
            using var data = source.Frame(i).Encode(SKEncodedImageFormat.Jpeg, 92);
            file.Write(data.AsSpan());
        }
        offsets[count] = file.Position;

        var head = new byte[HeaderSize + offsets.Length * 8];
        Magic.CopyTo(head);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(8), width);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(12), height);
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(16), count);
        for (var i = 0; i < offsets.Length; i++) BinaryPrimitives.WriteInt64LittleEndian(head.AsSpan(HeaderSize + i * 8), offsets[i]);
        file.Position = 0;
        file.Write(head);
    }

    public void Dispose()
    {
        _file.Dispose();
        _bitmap.Dispose();
    }
}
