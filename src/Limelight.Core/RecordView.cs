using System.Globalization;
using SkiaSharp;

namespace Limelight.Core;

public enum RecordPhase { Ready, Recording, Recorded, NoVoice }

/// <summary>The data that the window of the record command shows.</summary>
/// <param name="Index">The index of the sentence in the list of the sentences to record.</param>
/// <param name="Seconds">The length of the recording, or the time since the record started.</param>
/// <param name="Level">The loudness of the microphone now, from 0 to 1.</param>
public sealed record RecordState(int Index, int Count, string Sentence, RecordPhase Phase, double Seconds, double Level);

/// <summary>
/// Draws the window of the record command: the sentence that the author must say, the state of the record and the
/// keys. The pixels are RGBA, 8 bits for each channel.
/// </summary>
public sealed class RecordView : IDisposable
{
    public const int Width = 1280, Height = 720;

    private static readonly SKColor Back = new(0x0e, 0x11, 0x16), Panel = new(0x1a, 0x1f, 0x29), Dim = new(0x8b, 0x97, 0xa8);
    private static readonly SKColor Bright = new(0xf2, 0xf5, 0xf9), Red = new(0xff, 0x5a, 0x5f), Green = new(0x6f, 0xd0, 0x7a), Amber = new(0xff, 0xb0, 0x00);

    private readonly SKBitmap _bitmap = new(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul));
    private readonly SKCanvas _canvas;

    public RecordView() => _canvas = new SKCanvas(_bitmap);

    /// <summary>The text that tells the author what to do in a phase.</summary>
    public static string Instruction(RecordState state) => state.Phase switch
    {
        RecordPhase.Recording => string.Create(CultureInfo.InvariantCulture, $"Recording, {state.Seconds:0.0} s. Press Space when the sentence is complete."),
        RecordPhase.Recorded => string.Create(CultureInfo.InvariantCulture, $"Recorded {state.Seconds:0.0} seconds. Press Enter for the next sentence, or Space to record again."),
        RecordPhase.NoVoice => "The recording has no voice. Make sure that the microphone works, then press Space.",
        _ => "Press Space, then say the sentence.",
    };

    /// <summary>Draws the view and returns its pixels. The next call overwrites the returned memory.</summary>
    public ReadOnlySpan<byte> Draw(RecordState state)
    {
        _canvas.Clear(Back);
        using var paint = new SKPaint { IsAntialias = true };
        using var small = new SKFont(Fonts.Default(), 24);
        using var bold = new SKFont(Fonts.Default(bold: true), 30);

        // The place in the list of sentences, as a text and as a bar.
        paint.Color = Dim;
        _canvas.DrawText($"Sentence {state.Index + 1} of {state.Count}", 60, 70, SKTextAlign.Left, small, paint);
        paint.Color = Panel;
        _canvas.DrawRoundRect(new SKRect(60, 90, Width - 60, 98), 4, 4, paint);
        paint.Color = Green;
        _canvas.DrawRoundRect(new SKRect(60, 90, 60 + (Width - 120) * (state.Index + (state.Phase == RecordPhase.Recorded ? 1 : 0)) / (float)Math.Max(1, state.Count), 98), 4, 4, paint);

        // The sentence is as large as possible in its area.
        var area = new SKRect(60, 150, Width - 60, 470);
        for (var size = 64f; ; size -= 4)
        {
            using var font = new SKFont(Fonts.Default(), size);
            var block = TextLayout.Of(state.Sentence, font, area.Width, size * 1.3f);
            if (block.Height > area.Height && size > 24) continue;
            paint.Color = Bright;
            var y = area.MidY - block.Height / 2 + size;
            foreach (var line in block.Lines)
            {
                _canvas.DrawText(line, Width / 2f, y, SKTextAlign.Center, font, paint);
                y += block.LineHeight;
            }
            break;
        }

        // The state of the record, with a level meter while the microphone records.
        paint.Color = state.Phase switch { RecordPhase.Recording => Red, RecordPhase.Recorded => Green, RecordPhase.NoVoice => Amber, _ => Dim };
        if (state.Phase == RecordPhase.Recording) _canvas.DrawCircle(78, 540, 12, paint);
        _canvas.DrawText(Instruction(state), state.Phase == RecordPhase.Recording ? 104 : 60, 550, SKTextAlign.Left, bold, paint);
        paint.Color = Panel;
        _canvas.DrawRoundRect(new SKRect(60, 580, Width - 60, 596), 8, 8, paint);
        paint.Color = state.Level > 0.9 ? Amber : Green;
        if (state.Level > 0) _canvas.DrawRoundRect(new SKRect(60, 580, 60 + (Width - 120) * (float)Math.Clamp(state.Level, 0, 1), 596), 8, 8, paint);

        paint.Color = Dim;
        _canvas.DrawText("Space: record, stop     P: play     Enter: next     Backspace: earlier sentence     Escape: end", 60, 670, SKTextAlign.Left, small, paint);
        return _bitmap.GetPixelSpan();
    }

    public void Dispose()
    {
        _canvas.Dispose();
        _bitmap.Dispose();
    }
}
