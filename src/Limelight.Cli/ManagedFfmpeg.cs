using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using Limelight.Core;

/// <summary>
/// The ffmpeg that Limelight downloads: one fixed build for each platform, from the jellyfin-ffmpeg project. Each
/// computer thus has the same ffmpeg, and no person must install one. The build has the GPL license. Limelight
/// runs it as a separate program and does not link it.
/// </summary>
public static class ManagedFfmpeg
{
    public const string Version = "8.1.3-2";

    private const string Releases = "https://github.com/jellyfin/jellyfin-ffmpeg/releases/download";

    /// <summary>The name of the environment variable that selects a different ffmpeg.</summary>
    public const string Variable = "LIMELIGHT_FFMPEG";

    /// <summary>The archive of one platform: the end of its file name, and its SHA-256 hash.</summary>
    public sealed record Archive(string Name, string Sha256);

    public static readonly IReadOnlyDictionary<string, Archive> Archives = new Dictionary<string, Archive>
    {
        ["osx-arm64"] = new("macarm64-gpl.tar.xz", "d898cc819e7c4e9219d6410ddbdaada0838f14bec6ff89e283639915394cb43f"),
        ["osx-x64"] = new("mac64-gpl.tar.xz", "d394180f1155f84857544a48a99869f5741ccc50c5a1f73d2797429a2b326448"),
        ["linux-x64"] = new("linux64-gpl.tar.xz", "1df84d04c4322902dba81c290508cdf3d89524d210b9fe03154bea6c4e3bfbb6"),
        ["linux-arm64"] = new("linuxarm64-gpl.tar.xz", "6522585818059cc886363fb1dee86ac9b8579fec3b914337fb92974ef9eb9884"),
        ["win-x64"] = new("win64-clang-gpl.zip", "b65dd5011a80b5abec08bd559489cf188217238c8e38b5bf553504c974f5694d"),
        ["win-arm64"] = new("winarm64-clang-gpl.zip", "e1e0373cb989440590ce2d124f40988e3165ed338971ae14a97476cd61284785"),
    };

    /// <summary>The address of the archive of a platform.</summary>
    public static string Url(Archive archive) => $"{Releases}/v{Version}/jellyfin-ffmpeg_{Version}_portable_{archive.Name}";

    /// <summary>The folder that holds the two programs after the download.</summary>
    public static string Folder => Path.Combine(Path.GetDirectoryName(Piper.Folder)!, $"ffmpeg-{Version}");

    private static readonly Lock Gate = new();
    private static bool _failed;

    /// <summary>
    /// The path of an ffmpeg program for the Tools class, or null to use the program on PATH. Downloads the build
    /// on the first use.
    /// </summary>
    public static string? Find(string name) => Find(name, Environment.GetEnvironmentVariable(Variable), Folder, Platform.Current, Download);

    /// <param name="name">ffmpeg or ffprobe.</param>
    /// <param name="choice">
    /// The value of the environment variable: "system" for the program on PATH, the path of a folder with the
    /// programs, or nothing for the build that Limelight downloads.
    /// </param>
    /// <param name="folder">The folder of the build that Limelight downloads.</param>
    /// <param name="platform">The platform of this computer.</param>
    /// <param name="download">Downloads the archive of a platform into the folder.</param>
    public static string? Find(string name, string? choice, string folder, string platform, Action<Archive, string> download)
    {
        var file = OperatingSystem.IsWindows() ? name + ".exe" : name;
        if (choice == "system") return null;
        if (!string.IsNullOrEmpty(choice)) return File.Exists(Path.Combine(choice, file)) ? Path.Combine(choice, file) : null;
        if (!Archives.TryGetValue(platform, out var archive)) return null;

        var program = Path.Combine(folder, file);
        if (File.Exists(program)) return program;
        lock (Gate)
        {
            if (File.Exists(program)) return program;
            if (_failed) return null;
            try
            {
                download(archive, folder);
            }
            catch (ScriptException e)
            {
                // A computer with no network uses the ffmpeg on PATH, if it has one.
                _failed = true;
                Console.Error.WriteLine($"{e.Message} Limelight uses the ffmpeg on PATH.");
                return null;
            }
        }
        return File.Exists(program) ? program : null;
    }

    /// <summary>
    /// Downloads an archive, compares its hash, and writes its two programs into the folder. The folder shows only
    /// when it is complete, thus a download that stopped leaves no folder.
    /// </summary>
    private static void Download(Archive archive, string folder)
    {
        var url = Url(archive);
        var partial = $"{folder}.{Environment.ProcessId}.partial";
        Console.Error.WriteLine($"Limelight downloads ffmpeg {Version} from {url}. It does this one time.");
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
            var bytes = client.GetByteArrayAsync(url).GetAwaiter().GetResult();
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (hash != archive.Sha256)
                throw new ScriptException($"The file from {url} has the hash {hash}, but the hash must be {archive.Sha256}. Limelight did not keep the file.");
            Directory.CreateDirectory(partial);
            Extract(bytes, archive.Name, partial);
            Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
            Directory.Move(partial, folder);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            // A second process that made the same folder at the same time is not a fault.
            if (Directory.Exists(folder)) return;
            throw new ScriptException($"Limelight cannot download ffmpeg from {url}: {e.Message}", e);
        }
        finally
        {
            if (Directory.Exists(partial)) Directory.Delete(partial, recursive: true);
        }
    }

    /// <summary>The names of the files that Limelight keeps from an archive.</summary>
    private static readonly string[] Programs = ["ffmpeg", "ffprobe", "ffmpeg.exe", "ffprobe.exe"];

    /// <summary>
    /// Writes the two programs of an archive into a folder. A zip archive is for Windows. A tar archive with the
    /// xz format is for macOS and Linux, where the tar program of the system reads it.
    /// </summary>
    public static void Extract(byte[] archive, string name, string folder)
    {
        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
            foreach (var entry in zip.Entries.Where(e => Programs.Contains(e.Name)))
                entry.ExtractToFile(Path.Combine(folder, entry.Name), overwrite: true);
            return;
        }

        var file = Path.Combine(folder, "archive.tar.xz");
        File.WriteAllBytes(file, archive);
        try
        {
            var start = new ProcessStartInfo("tar") { RedirectStandardError = true, UseShellExecute = false };
            // Only the two programs come out of the archive, thus a file with a different name or a path does not.
            foreach (var argument in (string[])["-xJf", file, "-C", folder, "ffmpeg", "ffprobe"]) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var errors = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new IOException($"The tar program cannot read the archive: {errors.Trim()}");
        }
        finally
        {
            File.Delete(file);
        }
    }
}
