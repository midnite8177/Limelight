using System.Globalization;
using System.Text;
using System.Text.Json;
using Jint;
using Jint.Native;

namespace Limelight.Core;

/// <summary>One line of a terminal session: its text, the colors of its parts, and the time when each character shows.</summary>
/// <param name="Times">The time of each character, in seconds from the start of the session. The times do not go down.</param>
/// <param name="At">The time when the line starts, which is the time of its first character or of an empty line.</param>
/// <param name="ClearBefore">True if the screen becomes empty before this line.</param>
public sealed record TerminalLine(string Text, IReadOnlyList<TextSpan> Spans, IReadOnlyList<double> Times, double At, bool ClearBefore = false);

/// <summary>
/// A terminal session as lines of text with times. A script gives the session as a list of steps, or as a file that
/// the asciinema program recorded. The session is text and not a picture, thus it is sharp at each size.
///
/// A recorded session can only be a sequence of lines. A program that draws on the full screen, such as an editor,
/// does not show correctly.
/// </summary>
public sealed class TerminalSession
{
    private static readonly string[] Colors =
    [
        "#6e7681", "#ff7b72", "#3fb950", "#d29922", "#58a6ff", "#bc8cff", "#39c5cf", "#b1bac4",
        "#8b949e", "#ffa198", "#56d364", "#e3b341", "#79c0ff", "#d2a8ff", "#56d4dd", "#f0f6fc",
    ];

    private readonly List<TerminalLine> _lines = [];
    private readonly int _columns;

    // The line that the session writes now: its characters, their times and their colors.
    private readonly StringBuilder _text = new();
    private readonly List<double> _times = [];
    private readonly List<(int Start, string? Fill, bool Bold)> _runs = [];
    private string? _fill;
    private bool _bold;
    private bool _clear;
    private double _lineStart;

    private TerminalSession(int columns) => _columns = Math.Max(10, columns);

    public IReadOnlyList<TerminalLine> Lines => _lines;

    /// <summary>The length of the session in seconds.</summary>
    public double Duration { get; private set; }

    /// <summary>Makes a session from the steps of a script.</summary>
    /// <param name="prompt">The text before a command that a step types.</param>
    /// <param name="typeSpeed">The number of characters that a step types in one second.</param>
    public static TerminalSession FromSteps(JsValue steps, int columns, string prompt, double typeSpeed)
    {
        if (!steps.IsArray()) throw new ScriptException("terminal() needs a list of steps, or the path of a file from asciinema.");
        var session = new TerminalSession(columns);
        var time = 0.0;
        foreach (var step in steps.AsArray())
        {
            if (step.IsString())
            {
                var text = step.AsString();
                if (text.StartsWith("$ ", StringComparison.Ordinal)) Type(text[2..], prompt);
                else Print(text, null);
                continue;
            }
            if (!step.IsObject()) throw new ScriptException("A step of terminal() is a text or an object, for example \"$ ls\" or { print: \"done\" }.");
            var options = step.AsObject();
            if (options.Get("type").IsString()) Type(options.Get("type").AsString(), ScriptHost.Text(step, "prompt", prompt));
            else if (options.Get("print").IsString()) Print(options.Get("print").AsString(), options.Get("color").IsString() ? options.Get("color").AsString() : null);
            else if (options.Get("wait").IsNumber()) time += Math.Max(0, options.Get("wait").AsNumber());
            else if (options.Get("clear").IsBoolean() && options.Get("clear").AsBoolean()) session._clear = true;
            else throw new ScriptException("A step of terminal() has type, print, wait or clear, for example { type: \"ls\" } or { wait: 1 }.");
        }
        session.Duration = time;
        return session;

        // A person types a command one character after the other, then presses the Enter key.
        void Type(string command, string before)
        {
            session.Write(before, time);
            foreach (var character in command)
            {
                time += 1 / typeSpeed;
                session.Write(character.ToString(), time);
            }
            time += 0.35;
            session.EndLine(time);
        }

        // A program prints its lines fast, one after the other.
        void Print(string text, string? color)
        {
            if (color is not null) ScriptHost.Color(color);
            foreach (var line in text.Split('\n'))
            {
                session._fill = color;
                session.Write(line, time);
                session.EndLine(time);
                time += 0.06;
            }
            session._fill = null;
            time += 0.25;
        }
    }

    /// <summary>Makes a session from a file that the asciinema program recorded, in version 2 of its format.</summary>
    /// <param name="speed">How many times faster than the record the session plays.</param>
    /// <param name="maxIdle">The longest time with no output, in seconds of the record. A longer time becomes this time.</param>
    public static TerminalSession FromCast(string path, int columns, double speed, double maxIdle)
    {
        var session = new TerminalSession(columns);
        var lines = File.ReadAllLines(path);
        try
        {
            using var header = JsonDocument.Parse(lines.Length > 0 ? lines[0] : "");
            if (header.RootElement.ValueKind != JsonValueKind.Object || !header.RootElement.TryGetProperty("version", out var version) || version.GetInt32() != 2)
                throw new ScriptException($"\"{path}\" is not a file of asciinema in version 2 of its format.");

            double last = 0, time = 0;
            foreach (var line in lines.Skip(1).Where(l => l.Trim().Length > 0))
            {
                using var item = JsonDocument.Parse(line);
                if (item.RootElement.ValueKind != JsonValueKind.Array || item.RootElement.GetArrayLength() < 3 || item.RootElement[1].GetString() != "o") continue;
                var at = item.RootElement[0].GetDouble();
                time += Math.Min(maxIdle, Math.Max(0, at - last)) / speed;
                last = at;
                session.Feed(item.RootElement[2].GetString() ?? "", time);
            }
            if (session._text.Length > 0) session.EndLine(time);
            session.Duration = time;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            throw new ScriptException($"Limelight cannot read the terminal session \"{path}\": {e.Message}", e);
        }
        return session;
    }

    /// <summary>Reads the output of a terminal: text, line ends, and the codes that set a color or make the screen empty.</summary>
    private void Feed(string output, double time)
    {
        for (var i = 0; i < output.Length; i++)
        {
            var character = output[i];
            switch (character)
            {
                case '\n':
                    EndLine(time);
                    break;
                case '\r':
                    // A return with no line end goes back to the start of the line, and the text after it replaces the line.
                    if (i + 1 < output.Length && output[i + 1] != '\n') StartLine(time);
                    break;
                case '\b':
                    if (_text.Length > 0)
                    {
                        _text.Length--;
                        _times.RemoveAt(_times.Count - 1);
                    }
                    break;
                case '\u001b':
                    i = Escape(output, i, time);
                    break;
                case '\a' or '\0':
                    break;
                default:
                    Write(character == '\t' ? "    " : character.ToString(), time);
                    break;
            }
        }
    }

    /// <summary>Reads one code that starts with the escape character, and returns the index of its last character.</summary>
    private int Escape(string output, int start, double time)
    {
        if (start + 1 >= output.Length) return start;
        if (output[start + 1] == ']')
        {
            // A code that sets the title of the window ends with a bell or with the escape character and a backslash.
            var end = output.IndexOfAny(['\a', '\u001b'], start + 2);
            return end < 0 ? output.Length - 1 : output[end] == '\u001b' ? Math.Min(end + 1, output.Length - 1) : end;
        }
        if (output[start + 1] != '[') return start + 1;

        var last = start + 2;
        while (last < output.Length && output[last] is not (>= '@' and <= '~')) last++;
        if (last >= output.Length) return output.Length - 1;
        var numbers = output[(start + 2)..last].Split(';').Select(n => int.TryParse(n.TrimStart('?'), out var value) ? value : 0).ToArray();
        switch (output[last])
        {
            case 'm':
                Color(numbers);
                break;
            case 'J' when numbers[0] is 2 or 3:
                _clear = true;
                StartLine(time);
                break;
        }
        return last;
    }

    /// <summary>Sets the color and the weight of the text that follows, from the numbers of a color code.</summary>
    private void Color(int[] numbers)
    {
        for (var i = 0; i < numbers.Length; i++)
        {
            switch (numbers[i])
            {
                case 0: (_fill, _bold) = (null, false); break;
                case 1: _bold = true; break;
                case 22: _bold = false; break;
                case >= 30 and <= 37: _fill = Colors[numbers[i] - 30]; break;
                case >= 90 and <= 97: _fill = Colors[numbers[i] - 90 + 8]; break;
                case 39: _fill = null; break;
                case 38 when i + 2 < numbers.Length && numbers[i + 1] == 5:
                    _fill = Indexed(numbers[i + 2]);
                    i += 2;
                    break;
                case 38 when i + 4 < numbers.Length && numbers[i + 1] == 2:
                    _fill = $"#{Math.Clamp(numbers[i + 2], 0, 255):x2}{Math.Clamp(numbers[i + 3], 0, 255):x2}{Math.Clamp(numbers[i + 4], 0, 255):x2}";
                    i += 4;
                    break;
            }
        }
    }

    /// <summary>One of the 256 colors of a terminal: 16 named colors, a cube of 216 colors, and 24 grays.</summary>
    private static string Indexed(int index)
    {
        if (index < 16) return Colors[Math.Clamp(index, 0, 15)];
        if (index >= 232)
        {
            var gray = 8 + (Math.Min(index, 255) - 232) * 10;
            return $"#{gray:x2}{gray:x2}{gray:x2}";
        }
        static int Level(int part) => part == 0 ? 0 : 55 + part * 40;
        var cube = index - 16;
        return $"#{Level(cube / 36):x2}{Level(cube / 6 % 6):x2}{Level(cube % 6):x2}";
    }

    private void StartLine(double time)
    {
        _text.Clear();
        _times.Clear();
        _runs.Clear();
        _lineStart = time;
    }

    private void Write(string text, double time)
    {
        if (_text.Length == 0) _lineStart = time;
        if (_runs.Count == 0 || _runs[^1].Fill != _fill || _runs[^1].Bold != _bold) _runs.Add((_text.Length, _fill, _bold));
        foreach (var character in text)
        {
            // A line that is longer than the terminal is wide continues on the next line.
            if (_text.Length >= _columns)
            {
                EndLine(time);
                _lineStart = time;
                _runs.Add((0, _fill, _bold));
            }
            _text.Append(character);
            _times.Add(time);
        }
    }

    private void EndLine(double time)
    {
        var text = _text.ToString();
        var spans = new List<TextSpan>();
        for (var i = 0; i < _runs.Count; i++)
        {
            var end = i + 1 < _runs.Count ? _runs[i + 1].Start : text.Length;
            if (end > _runs[i].Start && (_runs[i].Fill is not null || _runs[i].Bold)) spans.Add(new TextSpan(_runs[i].Start, end, _runs[i].Fill, _runs[i].Bold));
        }
        _lines.Add(new TerminalLine(text, spans, [.. _times], text.Length > 0 ? _lineStart : time, _clear));
        _clear = false;
        StartLine(time);
    }
}
