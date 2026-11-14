using System.Text.Json;
using SkiaSharp;

namespace Limelight.Core;

/// <summary>
/// The settings of a particles node: many small parts that leave one place or one area. The place of each part is
/// a function of the time and of the settings, thus a frame stays a function of the timeline and a time.
/// </summary>
/// <param name="Shape">The shape of a part: rect, circle or line.</param>
/// <param name="Angle">The direction of the parts in degrees. 0 is to the right, and -90 is up.</param>
/// <param name="Spread">The angle around the direction in which the parts leave, in degrees.</param>
/// <param name="Gravity">The acceleration down, in pixels for each second in each second.</param>
/// <param name="Life">The time that a part shows, in seconds.</param>
/// <param name="Emit">The time in which the parts start, in seconds. Zero starts all the parts at the same time.</param>
/// <param name="Sway">The distance that a part moves from side to side, in pixels.</param>
/// <param name="Spin">The turn of a part in degrees for each second.</param>
public sealed record ParticleSettings(
    string Shape, int Count, string[] Colors, double SpeedMin, double SpeedMax, double Angle, double Spread, double Gravity,
    double Life, double SizeMin, double SizeMax, double Emit, double Sway, double Spin, int Seed)
{
    public static readonly IReadOnlyList<string> Kinds = ["confetti", "sparks", "snow"];

    private static readonly string[] Bright = ["#b7f04a", "#3fa7d6", "#ffb454", "#ff5577", "#ffffff"];

    /// <summary>The settings of a kind of particles. Each kind is a start for the options of the script.</summary>
    public static ParticleSettings Of(string kind) => kind switch
    {
        // Pieces of paper that fly up from one place, turn, and fall.
        "confetti" => new("rect", 140, Bright, 500, 1500, -90, 80, 1700, 2.6, 10, 22, 0.15, 0, 540, 1),
        // Small bright points that leave one place in each direction and stop fast.
        "sparks" => new("line", 70, ["#ffe9a8", "#ffb454", "#ffffff"], 250, 900, 0, 360, 500, 0.8, 3, 6, 0.05, 0, 0, 1),
        // Flakes that fall slowly from an area and move from side to side.
        "snow" => new("circle", 160, ["#ffffff"], 60, 170, 90, 12, 0, 9, 3, 9, 9, 30, 0, 1),
        _ => throw new ScriptException($"The kind \"{kind}\" of particles does not exist. Use {string.Join(", ", Kinds)}."),
    };

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string ToText() => JsonSerializer.Serialize(this, Json);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ParticleSettings> Read = new();

    public static ParticleSettings FromText(string text) => Read.GetOrAdd(text, json =>
        JsonSerializer.Deserialize<ParticleSettings>(json, Json) ?? throw new ScriptException("The settings of a particles node are not correct."));

    /// <summary>The time from the start of the node after which no part shows, for a node that is not a loop.</summary>
    public double Duration => Emit + Life;

    /// <summary>A number from 0 to 1 for a part and a use. The same part and the same use always give the same number.</summary>
    private double Random(int part, int use)
    {
        var value = unchecked((uint)(part * 374761393 + use * 668265263 + Seed * 2246822519u));
        value = (value ^ (value >> 13)) * 1274126177u;
        value ^= value >> 16;
        return value / 4294967296.0;
    }

    /// <summary>
    /// Draws the parts at a time after the start of the node. The canvas has the position of the node at its
    /// origin, and the parts start in the area around it.
    /// </summary>
    public void Draw(SKCanvas canvas, double seconds, SKRect area, bool loop, byte alpha)
    {
        if (seconds < 0 || Life <= 0) return;
        using var paint = new SKPaint { IsAntialias = true };
        for (var i = 0; i < Count; i++)
        {
            // In a loop, each part starts again when its life ends, thus the node shows parts for all its time.
            var birth = Random(i, 0) * (loop ? Life : Emit);
            var age = seconds - birth;
            if (age < 0) continue;
            if (loop) age %= Life;
            else if (age > Life) continue;

            var direction = (Angle + (Random(i, 1) - 0.5) * Spread) * Math.PI / 180;
            var speed = SpeedMin + Random(i, 2) * (SpeedMax - SpeedMin);
            var x = area.Left + Random(i, 3) * area.Width + Math.Cos(direction) * speed * age + Math.Sin(age * (1 + Random(i, 4)) * 2 + Random(i, 5) * 6.28) * Sway;
            var y = area.Top + Random(i, 6) * area.Height + Math.Sin(direction) * speed * age + 0.5 * Gravity * age * age;
            var size = (float)(SizeMin + Random(i, 7) * (SizeMax - SizeMin));
            // A part goes out in the last part of its life.
            var fade = Math.Clamp((Life - age) / (Life * 0.3), 0, 1);
            paint.Color = ScriptHost.Color(Colors[(int)(Random(i, 8) * Colors.Length) % Colors.Length]).WithAlpha((byte)Math.Round(alpha * fade));

            canvas.Save();
            canvas.Translate((float)x, (float)y);
            switch (Shape)
            {
                case "circle":
                    canvas.DrawCircle(0, 0, size / 2, paint);
                    break;
                case "line":
                    // A line points in the direction of its move, as a spark does.
                    canvas.RotateRadians((float)Math.Atan2(Math.Sin(direction) * speed + Gravity * age, Math.Cos(direction) * speed));
                    canvas.DrawRoundRect(new SKRect(-size * 2.5f, -size / 2, size * 2.5f, size / 2), size / 2, size / 2, paint);
                    break;
                default:
                    canvas.RotateDegrees((float)(Random(i, 9) * 360 + Spin * age * (Random(i, 10) - 0.5) * 2));
                    // A piece of paper that turns shows its thin side for a part of the time.
                    canvas.Scale(1, (float)Math.Abs(Math.Cos(age * 6 + Random(i, 11) * 6.28)) * 0.8f + 0.2f);
                    canvas.DrawRect(new SKRect(-size / 2, -size * 0.3f, size / 2, size * 0.3f), paint);
                    break;
            }
            canvas.Restore();
        }
    }
}
