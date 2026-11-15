using System.IO.Compression;
using Limelight.Core;

namespace Limelight.Tests;

public class ManagedFfmpegTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-ffmpeg").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static string File_(string name) => OperatingSystem.IsWindows() ? name + ".exe" : name;

    [Fact]
    public void A_program_of_the_host_comes_before_the_program_on_path()
    {
        Assert.Equal("ffmpeg", Tools.Resolve("ffmpeg", null));
        Assert.Equal("ffprobe", Tools.Resolve("ffprobe", _ => null));
        Assert.Equal("/a/ffmpeg", Tools.Resolve("ffmpeg", name => "/a/" + name));
    }

    [Fact]
    public void Each_platform_has_an_archive_with_a_hash_and_an_address()
    {
        Assert.Equal(["linux-arm64", "linux-x64", "osx-arm64", "osx-x64", "win-arm64", "win-x64"], ManagedFfmpeg.Archives.Keys.Order());
        Assert.All(ManagedFfmpeg.Archives.Values, archive => Assert.Matches("^[0-9a-f]{64}$", archive.Sha256));
        Assert.Equal(
            $"https://github.com/jellyfin/jellyfin-ffmpeg/releases/download/v{ManagedFfmpeg.Version}/jellyfin-ffmpeg_{ManagedFfmpeg.Version}_portable_winarm64-clang-gpl.zip",
            ManagedFfmpeg.Url(ManagedFfmpeg.Archives["win-arm64"]));
    }

    [Fact]
    public void The_first_use_downloads_the_archive_of_the_platform_and_the_second_use_does_not()
    {
        var folder = Path.Combine(_folder, "build");
        var downloads = new List<string>();
        void Download(ManagedFfmpeg.Archive archive, string target)
        {
            downloads.Add(archive.Name);
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(target, File_("ffmpeg")), "");
            File.WriteAllText(Path.Combine(target, File_("ffprobe")), "");
        }

        var first = ManagedFfmpeg.Find("ffmpeg", null, folder, "linux-arm64", Download);
        var second = ManagedFfmpeg.Find("ffprobe", "", folder, "linux-arm64", Download);

        Assert.Equal(Path.Combine(folder, File_("ffmpeg")), first);
        Assert.Equal(Path.Combine(folder, File_("ffprobe")), second);
        Assert.Equal(["linuxarm64-gpl.tar.xz"], downloads);
    }

    [Fact]
    public void The_variable_selects_the_program_on_path_or_a_folder_and_a_platform_with_no_archive_uses_path()
    {
        static void Never(ManagedFfmpeg.Archive archive, string target) => throw new InvalidOperationException("No download must occur.");
        var own = Path.Combine(_folder, "own");
        Directory.CreateDirectory(own);
        File.WriteAllText(Path.Combine(own, File_("ffmpeg")), "");

        Assert.Null(ManagedFfmpeg.Find("ffmpeg", "system", _folder, "osx-arm64", Never));
        Assert.Equal(Path.Combine(own, File_("ffmpeg")), ManagedFfmpeg.Find("ffmpeg", own, _folder, "osx-arm64", Never));
        Assert.Null(ManagedFfmpeg.Find("ffprobe", own, _folder, "osx-arm64", Never));
        Assert.Null(ManagedFfmpeg.Find("ffmpeg", null, _folder, "freebsd-x64", Never));
    }

    [Fact]
    public void A_zip_archive_gives_only_its_two_programs()
    {
        var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var name in (string[])["ffmpeg.exe", "ffprobe.exe", "readme.txt", "doc/ffmpeg.exe.txt"])
                using (var entry = new StreamWriter(zip.CreateEntry(name).Open())) entry.Write(name);

        ManagedFfmpeg.Extract(bytes.ToArray(), "x.zip", _folder);

        Assert.Equal(["ffmpeg.exe", "ffprobe.exe"], Directory.GetFiles(_folder).Select(Path.GetFileName).Order());
        Assert.Equal("ffprobe.exe", File.ReadAllText(Path.Combine(_folder, "ffprobe.exe")));
    }
}
