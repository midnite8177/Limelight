using System.Text.Json;
using System.Text.RegularExpressions;
using ICSharpCode.SharpZipLib.BZip2;
using ICSharpCode.SharpZipLib.Tar;
using Limelight.Core;
using SherpaOnnx;

namespace Limelight.Piper;

/// <summary>One Piper voice that Limelight can download: its name, the size of its download, and if the cache holds it.</summary>
public sealed record PiperVoice(string Name, double Megabytes, bool Cached);

/// <summary>
/// The speech engine "piper": it makes the speech in the process with a Piper voice, which is a neural network that
/// runs on the processor. A voice is a folder with a model file, a token file and the data of espeak-ng. Limelight
/// downloads a voice on its first use and keeps it in the cache folder.
/// </summary>
public static partial class PiperSpeech
{
    public const string Engine = "piper";

    /// <summary>The voice of a presentation that names no voice.</summary>
    public const string DefaultVoice = "en_US-lessac-medium";

    /// <summary>The speech rate of a Piper voice at its normal speed, in words for each minute.</summary>
    private const double NormalRate = 175;

    private const string Release = "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models";
    private const string ReleaseList = "https://api.github.com/repos/k2-fsa/sherpa-onnx/releases/tags/tts-models";
    private const string Prefix = "vits-piper-", Suffix = ".tar.bz2";

    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, OfflineTts> Loaded = [];

    /// <summary>The folder that holds one folder for each voice.</summary>
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Limelight", "voices");

    /// <summary>Makes the engine known to say().</summary>
    public static void Register() => Speech.Engines[Engine] = Say;

    private static void Say(string text, SpeechSettings settings, string output)
    {
        var voice = settings.Voice.Length > 0 ? settings.Voice : DefaultVoice;
        lock (Gate)
        {
            if (!Loaded.TryGetValue(voice, out var speech)) Loaded[voice] = speech = Load(Find(voice), voice);
            var audio = speech.Generate(text, settings.Rate > 0 ? (float)(settings.Rate / NormalRate) : 1f, 0);
            if (audio.NumSamples == 0 || !audio.SaveToWaveFile(output))
                throw new ScriptException($"The voice {voice} made no speech for \"{text}\".");
        }
    }

    private static OfflineTts Load(string folder, string voice)
    {
        var model = Directory.GetFiles(folder, "*.onnx").Order().FirstOrDefault();
        var tokens = Path.Combine(folder, "tokens.txt");
        var data = Path.Combine(folder, "espeak-ng-data");
        if (model is null || !File.Exists(tokens) || !Directory.Exists(data))
            throw new ScriptException($"The folder {folder} does not hold the voice {voice}. Delete the folder, then Limelight downloads the voice again.");

        var config = new OfflineTtsConfig();
        config.Model.Vits.Model = model;
        config.Model.Vits.Tokens = tokens;
        config.Model.Vits.DataDir = data;
        config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        config.Model.Provider = "cpu";
        return new OfflineTts(config);
    }

    /// <summary>Returns the folder of a voice. Downloads the voice into the cache folder if necessary.</summary>
    public static string Find(string voice)
    {
        if (!VoiceName().IsMatch(voice))
            throw new ScriptException($"\"{voice}\" is not the name of a Piper voice. A name is as {DefaultVoice}. The command \"limelight voices\" shows the names.");

        var folder = Path.Combine(Folder, voice);
        if (Directory.Exists(folder)) return folder;

        var url = $"{Release}/{Prefix}{voice}{Suffix}";
        var partial = $"{folder}.{Environment.ProcessId}.partial";
        Console.Error.WriteLine($"Limelight downloads the voice {voice} from {url}. It does this one time.");
        try
        {
            using var client = Client(TimeSpan.FromMinutes(15));
            using var response = client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                throw new ScriptException($"The Piper voice {voice} does not exist. The command \"limelight voices\" shows the names.");
            response.EnsureSuccessStatusCode();
            using var compressed = response.Content.ReadAsStream();
            Extract(compressed, partial);
            Directory.Move(partial, folder);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or BZip2Exception or TarException)
        {
            // A second process that made the same voice at the same time is not a fault.
            if (Directory.Exists(folder)) return folder;
            throw new ScriptException($"Limelight cannot download the voice {voice} from {url}: {e.Message} Extract that file into {folder}.", e);
        }
        finally
        {
            if (Directory.Exists(partial)) Directory.Delete(partial, recursive: true);
        }
        return folder;
    }

    /// <summary>Writes the files of a voice archive into a folder. The archive holds one folder, which the result does not keep.</summary>
    private static void Extract(Stream compressed, string folder)
    {
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        using var tar = new TarInputStream(new BZip2InputStream(compressed), System.Text.Encoding.UTF8);
        while (tar.GetNextEntry() is { } entry)
        {
            var parts = entry.Name.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (entry.IsDirectory || parts.Length < 2) continue;
            var path = Path.GetFullPath(Path.Combine([folder, .. parts[1..]]));
            if (!path.StartsWith(root, StringComparison.Ordinal))
                throw new TarException($"The entry {entry.Name} is outside the folder of the voice.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var file = File.Create(path);
            tar.CopyEntryContents(file);
        }
    }

    /// <summary>The voices that Limelight can download, in the sequence of their names. A filter keeps the names that contain it.</summary>
    public static IReadOnlyList<PiperVoice> Voices(string filter = "")
    {
        try
        {
            using var client = Client(TimeSpan.FromSeconds(60));
            using var list = JsonDocument.Parse(client.GetStringAsync(ReleaseList).GetAwaiter().GetResult());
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
            throw new ScriptException($"Limelight cannot get the list of the voices from {ReleaseList}: {e.Message}", e);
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
