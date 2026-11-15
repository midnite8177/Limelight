using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Limelight.Core;

/// <summary>
/// The settings of the speech of a presentation. The engine is "auto" for the speech program of the computer,
/// "none" for no speech, "piper" for a Piper voice, "kokoro" for a voice of the Kokoro model, or a command that makes an audio file.
/// </summary>
/// <param name="Folder">The folder with the recordings of the voice of the author, for the engine "recorded".</param>
public sealed record SpeechSettings(string Engine = "auto", string Voice = "", double Rate = 0, string Folder = "");

/// <summary>
/// Makes the audio of a sentence with a text-to-speech engine. Each audio file goes into a cache folder with the
/// engine, the voice, the rate and the text as its key, thus a sentence that did not change makes no speech again.
/// </summary>
public static class Speech
{
    /// <summary>The place in a command engine where Limelight puts the path of the audio file to write.</summary>
    public const string OutputPlace = "{out}";

    /// <summary>The name of the environment variable that gives the sentence to a command engine.</summary>
    public const string TextVariable = "LIMELIGHT_TEXT";

    /// <summary>The name of the environment variable that gives the voice to a command engine.</summary>
    public const string VoiceVariable = "LIMELIGHT_VOICE";

    /// <summary>
    /// Returns the path of an audio file with the sentence, or null if the settings ask for no speech or the
    /// computer has no speech program.
    /// </summary>
    public static string? Say(string text, SpeechSettings settings)
    {
        // The recording of the author is the speech. A sentence with no recording has no speech, thus the author
        // hears which sentences are not recorded.
        if (settings.Engine == VoiceRecordings.Engine)
            return File.Exists(VoiceRecordings.File(settings.Folder, text)) ? VoiceRecordings.File(settings.Folder, text) : null;

        var engine = settings.Engine == "auto" ? EngineFor(Platform.Current, OnPath) : settings.Engine;
        if (engine is null or "none") return null;

        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{engine}|{settings.Voice}|{settings.Rate.ToString(CultureInfo.InvariantCulture)}|{text}")))[..24];
        var folder = Path.Combine(Path.GetTempPath(), "limelight", "speech");
        var path = Path.Combine(folder, key + ".wav");
        if (File.Exists(path)) return path;

        Directory.CreateDirectory(folder);
        var partial = Path.Combine(folder, $"{key}.{Guid.NewGuid():N}.wav");
        if (engine is Piper.Engine or Kokoro.Engine)
        {
            try
            {
                if (engine == Kokoro.Engine) Kokoro.Say(text, settings, partial);
                else Piper.Say(text, settings, partial);
            }
            catch (ScriptException e) when (settings.Engine == "auto" && e.InnerException is not null && Espeak(OnPath) is { } program)
            {
                // The computer has no network connection for the download. The speech program of the computer is the second choice.
                Console.Error.WriteLine($"{e.Message} Limelight uses {program} for the speech.");
                return Say(text, settings with { Engine = program });
            }
            File.Move(partial, path, overwrite: true);
            return path;
        }

        // The speech programs read the sentence from their standard input. A sentence that is an argument and
        // that starts with a hyphen is an option to them.
        var start = engine switch
        {
            "say" => Program("say", ["--file-format=WAVE", "--data-format=LEI16@48000", "-o", partial,
                .. settings.Voice.Length > 0 ? (string[])["-v", settings.Voice] : [],
                .. settings.Rate > 0 ? (string[])["-r", Number(settings.Rate)] : []]),
            "espeak-ng" or "espeak" => Program(engine, ["-w", partial, "--stdin",
                .. settings.Voice.Length > 0 ? (string[])["-v", settings.Voice] : [],
                .. settings.Rate > 0 ? (string[])["-s", Number(settings.Rate)] : []]),
            "powershell" => Program("powershell", ["-NoProfile", "-Command",
                "Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; "
                + "if ($env:LIMELIGHT_VOICE) { $s.SelectVoice($env:LIMELIGHT_VOICE) }; "
                + "if ($env:LIMELIGHT_RATE) { $s.Rate = [int]$env:LIMELIGHT_RATE }; "
                + $"$s.SetOutputToWaveFile('{partial}'); $s.Speak($env:LIMELIGHT_TEXT); $s.Dispose()"]),
            _ when engine.Contains(OutputPlace) => OperatingSystem.IsWindows()
                ? Command(engine.Replace(OutputPlace, partial))
                : Program("/bin/sh", ["-c", engine.Replace(OutputPlace, partial)]),
            _ => throw new ScriptException($"The speech engine \"{engine}\" is not valid. Use auto, none, piper, kokoro, recorded, or a command that has {OutputPlace} at the place of the audio file."),
        };
        start.Environment[TextVariable] = text;
        start.Environment[VoiceVariable] = settings.Voice;
        // The speech of Windows has a rate from -10 to 10, where 0 is about 180 words for each minute.
        if (settings.Rate > 0)
            start.Environment["LIMELIGHT_RATE"] = ((int)Math.Clamp(Math.Round((settings.Rate - 180) / 15), -10, 10)).ToString(CultureInfo.InvariantCulture);

        try
        {
            using var process = Process.Start(start)!;
            try
            {
                process.StandardInput.Write(text);
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // The engine does not read its standard input, or it stopped. Its exit code gives the result.
            }
            var errors = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0 || !File.Exists(partial) || new FileInfo(partial).Length == 0)
                throw new ScriptException($"say() cannot make the speech for \"{Short(text)}\". The speech engine failed: {errors.Trim()}");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException($"say() cannot start the speech engine \"{start.FileName}\": {e.Message}", e);
        }

        File.Move(partial, path, overwrite: true);
        return path;
    }

    /// <summary>The time that a person needs to say a sentence, for a presentation with no speech: 2.5 words for each second.</summary>
    public static double Estimate(string text) =>
        Math.Max(1, Math.Round(text.Split((char[])[' ', '\n'], StringSplitOptions.RemoveEmptyEntries).Length / 2.5, 1));

    /// <summary>
    /// The engine that "auto" selects on a platform, or null if the computer has none. macOS and Windows have a good
    /// voice of their own. The speech program of Linux sounds like a machine, thus Linux gets the piper engine.
    /// </summary>
    /// <param name="platform">The name of the platform, such as linux-x64.</param>
    /// <param name="hasProgram">Tells if the computer has a program with a name.</param>
    public static string? EngineFor(string platform, Func<string, bool> hasProgram)
    {
        if (platform.StartsWith("osx", StringComparison.Ordinal)) return hasProgram("say") ? "say" : null;
        if (platform.StartsWith("win", StringComparison.Ordinal)) return "powershell";
        return Piper.Supports(platform) ? Piper.Engine : Espeak(hasProgram);
    }

    private static string? Espeak(Func<string, bool> hasProgram) => hasProgram("espeak-ng") ? "espeak-ng" : hasProgram("espeak") ? "espeak" : null;

    private static bool OnPath(string program) => (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Any(folder => File.Exists(Path.Combine(folder, program)));

    private static ProcessStartInfo Program(string name, string[] arguments)
    {
        var start = new ProcessStartInfo(name) { RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        return start;
    }

    /// <summary>
    /// A command for the command program of Windows. With /s and one pair of quotes around the full command, that
    /// program keeps each quote of the command as it is. With no /s, it removes quotes by rules that break a
    /// command with a path in quotes.
    /// </summary>
    private static ProcessStartInfo Command(string command) =>
        new("cmd") { Arguments = $"/s /c \"{command}\"", RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false };

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Short(string text) => text.Length <= 40 ? text : text[..37] + "...";
}
