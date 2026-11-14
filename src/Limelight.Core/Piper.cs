using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using ICSharpCode.SharpZipLib.BZip2;
using ICSharpCode.SharpZipLib.Tar;

namespace Limelight.Core;

/// <summary>One Piper voice that Limelight can download: its name, the size of its download, and if the cache holds it.</summary>
public sealed record PiperVoice(string Name, double Megabytes, bool Cached);

/// <summary>
/// The speech engine "piper": it makes the speech with a Piper voice, which is a neural network that runs on the
/// processor. The speech program of sherpa-onnx makes the audio as a separate process. Limelight downloads that
/// program and each voice on their first use and keeps them in the cache folder.
///
/// The program holds espeak-ng, which has the GPL license. Limelight thus does not contain the program and does
/// not load its library.
/// </summary>
public static partial class Piper
{
    public const string Engine = "piper";

    /// <summary>
    /// The voice of a presentation that names no voice. Its recordings are in the public domain, thus a person can
    /// publish its speech with no condition.
    /// </summary>
    public const string DefaultVoice = "en_US-kristin-medium";

    private const string Cards = "https://huggingface.co/rhasspy/piper-voices/raw/main";

    /// <summary>The speakers whose voices do not permit a commercial use, by the license of their recordings.</summary>
    private static readonly string[] NotCommercial = ["lessac", "ryan", "hfc_female", "hfc_male"];

    private static readonly HashSet<string> Warned = [];

    /// <summary>
    /// A caution for a voice whose license does not permit a commercial use, or null for each other voice. Only
    /// the voices that a person examined are in this list: a voice with no caution can have conditions also.
    /// </summary>
    public static string? Caution(string voice) =>
        voice.Split('-') is [_, var speaker, ..] && NotCommercial.Contains(speaker)
            ? $"Caution: The license of the Piper voice {voice} does not permit a commercial use. Do not publish its speech in a video that sells a thing. The command \"limelight voices license {voice}\" shows the license."
            : null;

    /// <summary>The address of the description of a voice, which gives its license. Null for a name that has no such form.</summary>
    public static string? CardAddress(string voice) =>
        voice.Split('-') is [{ Length: >= 2 } locale, var speaker, var quality]
            ? $"{Cards}/{locale[..2]}/{locale}/{speaker}/{quality}/MODEL_CARD"
            : null;

    /// <summary>The text about the license of a voice, from the description that its maker published.</summary>
    public static string License(string voice)
    {
        if (!VoiceName().IsMatch(voice) || CardAddress(voice) is not { } address)
            throw new ScriptException($"\"{voice}\" is not the name of a Piper voice. A name is as {DefaultVoice}.");
        try
        {
            using var client = Client(TimeSpan.FromSeconds(60));
            using var response = client.GetAsync(address).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode)
                return $"Limelight found no description of the voice {voice} at {address}. Look for its license at https://huggingface.co/rhasspy/piper-voices.";
            var card = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            var lines = card.Split('\n').Select(line => line.Trim()).Where(line => line.Contains("License", StringComparison.OrdinalIgnoreCase) || line.Contains("URL", StringComparison.Ordinal)).ToArray();
            return $"The voice {voice}, from {address}:\n" + (lines.Length > 0 ? string.Join("\n", lines) : card.Trim())
                + (Caution(voice) is { } caution ? "\n" + caution : "") + "\nRead the license before you publish the speech of the voice.";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            throw new ScriptException($"Limelight cannot get the description of the voice from {address}: {e.Message}", e);
        }
    }

    /// <summary>The speech rate of a Piper voice at its normal speed, in words for each minute.</summary>
    internal const double NormalRate = 175;

    /// <summary>The last version of sherpa-onnx whose speech program holds espeak-ng, which a Piper voice needs.</summary>
    private const string Version = "1.13.8";

    private const string Programs = $"https://github.com/k2-fsa/sherpa-onnx/releases/download/v{Version}";
    private const string VoiceFiles = "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models";
    private const string VoiceList = "https://api.github.com/repos/k2-fsa/sherpa-onnx/releases/tags/tts-models";
    private const string Prefix = "vits-piper-", Suffix = ".tar.bz2";
    private const string ProgramName = "sherpa-onnx-offline-tts";

    private sealed record Archive(string Name, string Sha256);

    private static readonly Dictionary<string, Archive> Archives = new()
    {
        ["osx-arm64"] = new("osx-arm64-shared", "b10e5c7e2c30ea03de9c442655d14860d9edc475c6251d58a8f5f06e913a1d56"),
        ["osx-x64"] = new("osx-x64-shared", "54aad64acee9d2d596535a6080d6f22602a720af5460e1d50461b1e1b06bee40"),
        ["linux-x64"] = new("linux-x64-shared", "c0bdb7907d3a74bba1d55d22bf4d9fa75586cf1530614ebe88a27b9118e015c4"),
        ["linux-arm64"] = new("linux-aarch64-shared-cpu", "4e3734f82bc1379fd91f219f5869c7e9d03b7a4f7561907d8abca4849c51a789"),
        ["win-x64"] = new("win-x64-shared-MT-Release", "6dffdc715a4465b989446a6105265d2cb345e7101591a17d35534b6758f6e8df"),
        ["win-arm64"] = new("win-arm64-shared-MT-Release", "455ea18dc44aea188b4f7976037dea3d77e3f8d7afe0760f34244a7a0db53c4c"),
    };

    internal static readonly Lock Gate = new();

    internal static string Cache => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Limelight");

    /// <summary>The folder that holds one folder for each voice.</summary>
    public static string Folder => Path.Combine(Cache, "voices");

    /// <summary>True if the sherpa-onnx project has a speech program for a platform.</summary>
    public static bool Supports(string platform) => Archives.ContainsKey(platform);

    /// <summary>Writes the audio of a sentence to a WAV file.</summary>
    public static void Say(string text, SpeechSettings settings, string output)
    {
        var voice = settings.Voice.Length > 0 ? settings.Voice : DefaultVoice;
        string program, folder;
        lock (Gate)
        {
            // The caution shows one time for each voice in one run.
            if (Caution(voice) is { } caution && Warned.Add(voice)) Console.Error.WriteLine(caution);
            folder = FindVoice(voice);
            program = FindProgram();
        }

        var model = Directory.GetFiles(folder, "*.onnx").Order().FirstOrDefault();
        var tokens = Path.Combine(folder, "tokens.txt");
        var data = Path.Combine(folder, "espeak-ng-data");
        if (model is null || !File.Exists(tokens) || !Directory.Exists(data))
            throw new ScriptException($"The folder {folder} does not hold the voice {voice}. Delete the folder, then Limelight downloads the voice again.");

        Run(program, [$"--vits-model={model}", $"--vits-tokens={tokens}", $"--vits-data-dir={data}"], voice, text, settings, output);
    }

    /// <summary>Runs the speech program with the arguments of a model, and writes the audio of a sentence to a WAV file.</summary>
    internal static void Run(string program, string[] model, string voice, string text, SpeechSettings settings, string output)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in (string[])[
            .. model, $"--output-filename={output}",
            $"--num-threads={Math.Clamp(Environment.ProcessorCount / 2, 1, 4)}",
            $"--speed={(settings.Rate > 0 ? settings.Rate / NormalRate : 1).ToString("0.###", CultureInfo.InvariantCulture)}",
            // The arguments after this one are text, thus a sentence that starts with a hyphen is not an option.
            "--", text])
            start.ArgumentList.Add(argument);

        // The program finds its libraries in the folder beside its own folder.
        var libraries = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(program)!)!, "lib");
        var variable = OperatingSystem.IsWindows() ? "PATH" : OperatingSystem.IsMacOS() ? "DYLD_LIBRARY_PATH" : "LD_LIBRARY_PATH";
        start.Environment[variable] = libraries + Path.PathSeparator + Environment.GetEnvironmentVariable(variable);

        try
        {
            using var process = Process.Start(start)!;
            var errors = process.StandardError.ReadToEndAsync();
            process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length == 0)
                throw new ScriptException($"The voice {voice} made no speech for \"{text}\": {errors.GetAwaiter().GetResult().Trim()}");
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new ScriptException($"Limelight cannot start the speech program {program}: {e.Message}", e);
        }
    }

    /// <summary>Returns the path of the speech program. Downloads the program into the cache folder if necessary.</summary>
    internal static string FindProgram()
    {
        var platform = Platform.Current;
        if (!Archives.TryGetValue(platform, out var archive))
            throw new ScriptException($"The piper engine has no speech program for the platform {platform}. The platforms are {string.Join(", ", Archives.Keys)}.");

        var folder = Path.Combine(Cache, $"sherpa-onnx-{Version}");
        var program = Path.Combine(folder, "bin", ProgramName + (OperatingSystem.IsWindows() ? ".exe" : ""));
        if (File.Exists(program)) return program;

        var url = $"{Programs}/sherpa-onnx-v{Version}-{archive.Name}{Suffix}";
        Download(url, folder, "the speech program", archive.Sha256,
            // The archive holds many programs. Limelight keeps the speech program and the libraries.
            parts => parts[0] == "lib" || (parts[0] == "bin" && (Path.GetFileNameWithoutExtension(parts[^1]) == ProgramName || parts[^1].EndsWith(".dll", StringComparison.OrdinalIgnoreCase))));
        return File.Exists(program)
            ? program
            : throw new ScriptException($"The file from {url} does not hold the program {ProgramName}.");
    }

    /// <summary>Returns the folder of a voice. Downloads the voice into the cache folder if necessary.</summary>
    public static string FindVoice(string voice)
    {
        // A full path is the folder of a voice that the author made. Limelight does not download it.
        if (Path.IsPathRooted(voice))
            return Directory.Exists(voice) ? voice : throw new ScriptException($"The voice folder \"{voice}\" does not exist.");
        if (!VoiceName().IsMatch(voice))
            throw new ScriptException($"\"{voice}\" is not the name of a Piper voice. A name is as {DefaultVoice}. The command \"limelight voices\" shows the names.");

        var folder = Path.Combine(Folder, voice);
        if (!Directory.Exists(folder))
            Download($"{VoiceFiles}/{Prefix}{voice}{Suffix}", folder, $"the voice {voice}", null, _ => true,
                $"The Piper voice {voice} does not exist. The command \"limelight voices\" shows the names.");
        return folder;
    }

    /// <summary>
    /// Downloads an archive and writes its files into a folder. The folder shows only when it is complete, thus a
    /// download that stopped leaves no folder.
    /// </summary>
    internal static void Download(string url, string folder, string what, string? sha256, Func<string[], bool> keep, string? missing = null)
    {
        var partial = $"{folder}.{Environment.ProcessId}.partial";
        Console.Error.WriteLine($"Limelight downloads {what} from {url}. It does this one time.");
        try
        {
            using var client = Client(TimeSpan.FromMinutes(15));
            using var response = client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound && missing is not null) throw new ScriptException(missing);
            response.EnsureSuccessStatusCode();

            Stream compressed = response.Content.ReadAsStream();
            if (sha256 is not null)
            {
                var bytes = new MemoryStream();
                compressed.CopyTo(bytes);
                bytes.Position = 0;
                var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
                if (hash != sha256)
                    throw new ScriptException($"The file from {url} has the hash {hash}, but the hash must be {sha256}. Limelight did not keep the file.");
                bytes.Position = 0;
                compressed = bytes;
            }
            Extract(compressed, partial, keep);
            Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
            Directory.Move(partial, folder);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or BZip2Exception or TarException)
        {
            // A second process that made the same folder at the same time is not a fault.
            if (Directory.Exists(folder)) return;
            throw new ScriptException($"Limelight cannot download {what} from {url}: {e.Message} Extract that file into {folder}.", e);
        }
        finally
        {
            if (Directory.Exists(partial)) Directory.Delete(partial, recursive: true);
        }
    }

    /// <summary>Writes the files of an archive into a folder. The archive holds one folder, which the result does not keep.</summary>
    private static void Extract(Stream compressed, string folder, Func<string[], bool> keep)
    {
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        using var tar = new TarInputStream(new BZip2InputStream(compressed), System.Text.Encoding.UTF8);
        while (tar.GetNextEntry() is { } entry)
        {
            var parts = entry.Name.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0 && parts[0] == ".") parts = parts[1..];
            if (entry.IsDirectory || parts.Length < 2 || !keep(parts[1..])) continue;
            // An archive has only files here. A link in an archive can point out of the folder.
            if (entry.TarHeader.TypeFlag is not (TarHeader.LF_NORMAL or TarHeader.LF_OLDNORM)) continue;
            var path = Path.GetFullPath(Path.Combine([folder, .. parts[1..]]));
            if (!path.StartsWith(root, StringComparison.Ordinal))
                throw new TarException($"The entry {entry.Name} is outside the folder.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = File.Create(path)) tar.CopyEntryContents(file);
            if (!OperatingSystem.IsWindows() && (entry.TarHeader.Mode & 0b001_001_001) != 0)
                File.SetUnixFileMode(path, File.GetUnixFileMode(path) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
        }
    }

    /// <summary>The voices that Limelight can download, in the sequence of their names. A filter keeps the names that contain it.</summary>
    public static IReadOnlyList<PiperVoice> Voices(string filter = "")
    {
        try
        {
            using var client = Client(TimeSpan.FromSeconds(60));
            using var list = JsonDocument.Parse(client.GetStringAsync(VoiceList).GetAwaiter().GetResult());
            return [.. list.RootElement.GetProperty("assets").EnumerateArray()
                .Select(asset => (Name: asset.GetProperty("name").GetString()!, Size: asset.GetProperty("size").GetInt64()))
                .Where(asset => asset.Name.StartsWith(Prefix, StringComparison.Ordinal) && asset.Name.EndsWith(Suffix, StringComparison.Ordinal))
                .Select(asset => (Name: asset.Name[Prefix.Length..^Suffix.Length], asset.Size))
                .Where(asset => asset.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(asset => asset.Name, StringComparer.Ordinal)
                .Select(asset => new PiperVoice(asset.Name, Math.Round(asset.Size / 1024.0 / 1024.0), Directory.Exists(Path.Combine(Folder, asset.Name))))];
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            throw new ScriptException($"Limelight cannot get the list of the voices from {VoiceList}: {e.Message}", e);
        }
    }

    /// <summary>The voices as lines of text for a person or an LLM.</summary>
    public static string Format(IReadOnlyList<PiperVoice> voices)
    {
        if (voices.Count == 0) return "No voice has that text in its name.";
        var width = voices.Max(v => v.Name.Length);
        var lines = voices.Select(v => $"{v.Name.PadRight(width)}  {v.Megabytes,4:0} MB{(v.Cached ? "  in the cache" : "")}");
        return string.Join("\n", lines) + $"""

            {voices.Count} voices. A name has the language, the speaker and the quality. A name that ends with int8 or fp16 is a smaller file with a lower quality.
            To use a voice: presentation({"{"} speech: "piper", voice: "{DefaultVoice}" {"}"}). Limelight downloads the voice on its first use into {Folder}.
            To hear the voices: https://rhasspy.github.io/piper-samples/
            Each voice has its own license. To read it: limelight voices license <name>. The voices of lessac, ryan and hfc do not permit a commercial use.
            """;
    }

    private static HttpClient Client(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("limelight");
        return client;
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_\-+.]*$")]
    private static partial Regex VoiceName();
}
