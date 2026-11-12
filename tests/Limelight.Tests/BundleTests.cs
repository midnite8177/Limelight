using Limelight.Core;

namespace Limelight.Tests;

public class BundleTests(MediaFolder media) : IClassFixture<MediaFolder>, IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("limelight-bundle").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string Deck = """
        presentation({ width: 200, height: 100, fps: 10, background: "#000040" });
        scene("one", s => {
          s.audio("red-tone.mp4", { start: 0.5, end: 1.5, volume: 0.5, fadeIn: 0.2 });
          const picture = s.image("green.png", { x: 40, y: 30 });
          const box = s.rect({ x: 20, y: 80, width: 20, height: 20, fill: "#ff0000", opacity: 0.5 });
          const label = s.text("MM", { x: 150, y: 80, size: 30 });
          s.video("red-blue.mp4", { x: 150, y: 30, width: 60, start: 0.5, end: 1.5, loop: true, ambient: true });
          s.play(box.to({ x: 100, rotation: 90 }, 1, "easeOutCubic"), picture.to({ scale: 1.5 }, 0.5, "linear"));
          s.loopUntilInput(() => { s.play(label.to({ opacity: 0 }, 0.5)); s.play(label.to({ opacity: 1 }, 0.5)); });
          s.waitForInput();
          s.wait(0.5);
        });
        scene("two", s => { s.ellipse({ x: 100, y: 50 }); s.wait(1); });
        """;

    private (Timeline Script, Timeline Bundle) Compile()
    {
        var script = ScriptHost.Record(Deck, media.Path);
        Bundle.Write(script, _folder);
        return (script, Bundle.Read(_folder));
    }

    [Fact]
    public void A_bundle_keeps_the_scenes_the_marks_and_the_audio_clips()
    {
        var (script, bundle) = Compile();

        Assert.Equal(script.Duration, bundle.Duration);
        Assert.Equal(script.Scenes.Select(s => (s.Name, s.Start, s.End)), bundle.Scenes.Select(s => (s.Name, s.Start, s.End)));
        Assert.Equal(script.Marks, bundle.Marks);
        Assert.Equal([new Mark(MarkKind.Loop, 2, 1), new Mark(MarkKind.Hold, 2)], bundle.Marks);
        var clip = Assert.Single(bundle.Audio);
        Assert.Equal((0.0, 1.0, 0.5, 0.2), (clip.SourceStart, clip.SourceEnd, clip.Volume, clip.FadeIn));
    }

    [Fact]
    public void A_bundle_holds_all_its_assets_in_its_folder()
    {
        var (_, bundle) = Compile();

        var sources = bundle.Scenes.SelectMany(s => s.Nodes).Select(n => n.Source).Where(s => s.Length > 0)
            .Concat(bundle.Audio.Select(c => c.Source)).ToArray();
        Assert.Equal(3, sources.Length);
        Assert.All(sources, source => Assert.Equal(Path.GetFullPath(_folder), Path.GetDirectoryName(source)));
        Assert.All(sources, source => Assert.True(File.Exists(source)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.3)]
    [InlineData(1.2)]
    [InlineData(2.7)]
    public void A_bundle_gives_the_same_shapes_text_and_images_as_the_script(double time)
    {
        var (script, bundle) = Compile();
        using var fromScript = new FrameRenderer(script);
        using var fromBundle = new FrameRenderer(bundle);

        var expected = fromScript.Render(time).ToArray();
        var actual = fromBundle.Render(time).ToArray();

        // The video node is in the top right part. Its pixels pass through one more encode in the bundle.
        for (var y = 0; y < 100; y++)
            for (var x = 0; x < 200; x++)
                if (!(x >= 115 && y < 50))
                    Assert.True(expected.AsSpan((y * 200 + x) * 4, 4).SequenceEqual(actual.AsSpan((y * 200 + x) * 4, 4)), $"The pixel at {x},{y} is different.");
    }

    [Theory]
    [InlineData(0.2, 0, false)]
    [InlineData(0.7, 0, true)]
    [InlineData(0.2, 0.5, true)]
    public void A_bundle_plays_the_same_part_of_a_video(double time, double drift, bool blue)
    {
        var (script, bundle) = Compile();

        foreach (var timeline in (Timeline[])[script, bundle])
        {
            using var renderer = new FrameRenderer(timeline);
            var pixels = renderer.Render(time, drift);
            var i = (30 * 200 + 150) * 4;
            Assert.Equal(blue, pixels[i + 2] > 180 && pixels[i] < 80);
            Assert.Equal(!blue, pixels[i] > 180 && pixels[i + 2] < 80);
        }
    }

    [Fact]
    public void A_bundle_with_compressed_audio_sounds_at_the_same_times_as_the_script()
    {
        var (script, bundle) = Compile();
        Assert.EndsWith(".opus", bundle.Audio[0].Source);

        static double Level(byte[] pcm, double from, double to)
        {
            double sum = 0;
            int first = (int)(from * AudioMix.SampleRate) * 4, last = (int)(to * AudioMix.SampleRate) * 4;
            for (var i = first; i < last; i += 2) sum += Math.Pow(BitConverter.ToInt16(pcm, i), 2);
            return Math.Sqrt(sum / ((last - first) / 2));
        }

        var expected = AudioMix.Pcm(script);
        var actual = AudioMix.Pcm(bundle);

        Assert.Equal(expected.Length, actual.Length);
        Assert.Equal(1, Level(actual, 0.3, 0.9) / Level(expected, 0.3, 0.9), 1);
        Assert.Equal(1, Level(actual, 0.05, 0.15) / Level(expected, 0.05, 0.15), 1);
        Assert.InRange(Level(actual, 1.1, 2.9), 0, 30);
    }

    [Fact]
    public void An_audio_file_in_a_bundle_starts_at_the_same_sample_as_its_source()
    {
        var script = ScriptHost.Record("""
            presentation({ width: 64, height: 32, fps: 10 });
            scene('one', s => { s.wait(0.5); s.audio('beep.wav'); s.wait(1.5); });
            """, media.Path);
        Bundle.Write(script, _folder);

        var expected = AudioMix.Pcm(script);
        var actual = AudioMix.Pcm(Bundle.Read(_folder));

        // The tone starts at 0.5 seconds. The first loud sample must be at the same place, to less than one millisecond.
        static int FirstLoud(byte[] pcm)
        {
            for (var i = 0; i < pcm.Length; i += 4)
                if (Math.Abs((int)BitConverter.ToInt16(pcm, i)) > 400) return i / 4;
            return -1;
        }
        Assert.InRange(FirstLoud(actual), FirstLoud(expected) - 48, FirstLoud(expected) + 48);
        Assert.InRange(FirstLoud(expected), 24000, 24100);
    }

    [Fact]
    public void The_compile_command_writes_a_bundle_that_the_other_commands_read()
    {
        var script = Path.Combine(media.Path, "deck.js");
        File.WriteAllText(script, Deck);
        var bundle = Path.Combine(_folder, "deck.limelight");
        var output = new StringWriter();

        Assert.Equal(0, Cli.Run(["compile", script, "-o", bundle], new StringWriter(), new StringWriter()));
        Assert.Equal(0, Cli.Run(["inspect", bundle], output, new StringWriter()));

        Assert.Contains("\"kind\":\"loop\"", output.ToString());
        Assert.True(Bundle.IsBundle(bundle));
    }

    [Fact]
    public void A_bundle_draws_its_frames_and_reads_its_audio_on_a_computer_with_no_ffmpeg()
    {
        Compile();
        var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(typeof(Cli).Assembly.Location);
        start.ArgumentList.Add("bench");
        start.ArgumentList.Add(_folder);
        start.Environment["PATH"] = Path.Combine(_folder, "no-programs-here");

        using var process = System.Diagnostics.Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();

        Assert.True(process.ExitCode == 0, errors);
        Assert.Contains("Frames:        35", output);
        Assert.Contains("for 1 clips", output);
    }

    [Fact]
    public void A_bundle_holds_a_video_part_as_a_compressed_video_with_the_exact_frame_count_of_the_part()
    {
        var (_, bundle) = Compile();
        var node = bundle.Scenes[0].Nodes.Single(n => n.Kind == NodeKind.Video);

        Assert.EndsWith(".h264", node.Source);
        Assert.InRange(new FileInfo(node.Source).Length, 1, 20_000);
        using var video = new H264Video(node.Source);
        Assert.Equal(10, video.Count);
        Assert.Equal((60, 30), (video.Frame(0).Width, video.Frame(0).Height));
    }

    [Fact]
    public void A_video_in_a_bundle_plays_its_loop_many_times_in_step_with_the_timeline()
    {
        var script = ScriptHost.Record("""
            presentation({ width: 64, height: 32, fps: 10 });
            scene('one', s => { s.video('red-blue.mp4', { x: 32, y: 16, width: 64, loop: true }); s.wait(9); });
            """, media.Path);
        Bundle.Write(script, _folder);
        using var renderer = new FrameRenderer(Bundle.Read(_folder));
        renderer.Prepare();

        bool Blue(double time)
        {
            var pixels = renderer.Render(time);
            return pixels[(16 * 64 + 32) * 4 + 2] > 180;
        }

        // The video is red for the first second of each two seconds, then blue.
        for (var frame = 0; frame < 90; frame++)
            Assert.True(Blue(frame / 10.0) == (frame / 10 % 2 == 1), $"Frame {frame} has the incorrect color.");

        // A seek into the middle of the loop, then playback through the end of the loop.
        Assert.True(Blue(3.5));
        for (var frame = 36; frame < 70; frame++)
            Assert.True(Blue(frame / 10.0) == (frame / 10 % 2 == 1), $"Frame {frame} after the seek has the incorrect color.");
    }

    [Fact]
    public void A_video_file_in_a_bundle_gives_each_frame_by_its_index_in_any_sequence()
    {
        var (_, bundle) = Compile();
        using var video = new H264Video(bundle.Scenes[0].Nodes.Single(n => n.Kind == NodeKind.Video).Source);

        bool Blue(int index)
        {
            var color = video.Frame(index).GetPixel(10, 10);
            return color.Blue > 180 && color.Red < 80;
        }

        // The part is red for five frames, then blue for five frames.
        Assert.True(Blue(9));
        Assert.False(Blue(0));
        Assert.True(Blue(5));
        Assert.False(Blue(4));
        Assert.True(Blue(6));
        Assert.True(Blue(7));
        Assert.False(Blue(3));
        Assert.True(Blue(50));
    }

    [Fact]
    public void A_video_file_in_a_bundle_keeps_the_colors_of_its_source()
    {
        var (_, bundle) = Compile();
        using var video = new H264Video(bundle.Scenes[0].Nodes.Single(n => n.Kind == NodeKind.Video).Source);

        var red = video.Frame(0).GetPixel(30, 15);
        var blue = video.Frame(9).GetPixel(30, 15);

        Assert.InRange(red.Red, 235, 255);
        Assert.InRange(red.Green, 0, 20);
        Assert.InRange(red.Blue, 0, 20);
        Assert.InRange(blue.Blue, 235, 255);
        Assert.InRange(blue.Red, 0, 20);
        Assert.InRange(blue.Green, 0, 20);
    }

    [Fact]
    public void A_bundle_file_holds_the_full_bundle_in_one_file()
    {
        var script = ScriptHost.Record(Deck, media.Path);
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);

        Bundle.WriteFile(script, file);
        var bundle = Bundle.Read(file);

        Assert.True(Bundle.IsBundle(file));
        Assert.Single(Directory.GetFileSystemEntries(_folder));
        Assert.Equal(script.Marks, bundle.Marks);
        using var renderer = new FrameRenderer(bundle);
        var pixels = renderer.Render(0.7);
        Assert.True(pixels[(30 * 200 + 150) * 4 + 2] > 180);
        Assert.Contains(AudioMix.Pcm(bundle), b => b != 0);
    }

    [Fact]
    public void A_bundle_file_does_not_replace_a_folder_that_is_not_a_bundle()
    {
        var script = ScriptHost.Record("scene('one', s => { s.wait(1); });");
        var folder = Path.Combine(_folder, "work" + Bundle.Extension);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "Keep this.");

        var error = Assert.Throws<ScriptException>(() => Bundle.WriteFile(script, folder));

        Assert.Contains("a folder has that name", error.Message);
        Assert.True(File.Exists(Path.Combine(folder, "notes.txt")));
    }

    [Fact]
    public void Many_readers_can_open_a_new_bundle_file_at_the_same_time()
    {
        var file = Path.Combine(_folder, "deck" + Bundle.Extension);
        Bundle.WriteFile(ScriptHost.Record(Deck, media.Path), file);

        var readers = Enumerable.Range(0, 16).Select(_ => Task.Run(() =>
        {
            var bundle = Bundle.Read(file);
            using var renderer = new FrameRenderer(bundle);
            renderer.Prepare();
            return renderer.Render(0.7)[(30 * 200 + 150) * 4 + 2] > 180 && AudioMix.Pcm(bundle).Length > 0;
        })).ToArray();

        Assert.All(readers, reader => Assert.True(reader.Result));
    }

    [Fact]
    public void A_file_that_is_not_a_bundle_file_is_not_a_bundle()
    {
        var file = Path.Combine(_folder, "notes" + Bundle.Extension);
        File.WriteAllText(file, "This is not an archive.");

        Assert.False(Bundle.IsBundle(file));
    }

    [Fact]
    public void A_player_finds_the_bundle_file_with_its_own_name_first()
    {
        File.WriteAllText(Path.Combine(_folder, "deck.limelight"), "");
        File.WriteAllText(Path.Combine(_folder, "other.limelight"), "");

        Assert.Equal(Path.Combine(_folder, "deck.limelight"), Player.FindBundle(_folder, Path.Combine(_folder, "deck.exe")));
        Assert.Null(Player.FindBundle(_folder, Path.Combine(_folder, "player")));
    }

    [Fact]
    public void A_player_finds_the_only_bundle_file_in_its_folder()
    {
        File.WriteAllText(Path.Combine(_folder, "deck.limelight"), "");

        Assert.Equal(Path.Combine(_folder, "deck.limelight"), Player.FindBundle(_folder, Path.Combine(_folder, "player")));
    }

    [Fact]
    public void A_folder_that_is_not_a_bundle_gives_an_error()
    {
        var error = new StringWriter();

        Assert.Equal(1, Cli.Run(["inspect", _folder], new StringWriter(), error));
        Assert.Contains("not a bundle", error.ToString());
    }
}

public class PresenterInputTests
{
    private const string Deck = """
        scene("one", s => { s.wait(1); s.waitForInput(); s.wait(1); s.loopUntilInput(() => { s.wait(1); }); s.wait(1); });
        scene("two", s => { s.wait(1); });
        """;

    [Fact]
    public void Continue_starts_the_playback_and_does_nothing_while_the_playback_moves_outside_a_loop()
    {
        var session = new PreviewSession(() => Deck);

        session.Continue();
        Assert.True(session.Playing);
        session.Advance(0.5);
        session.Continue();
        Assert.True(session.Playing);
        Assert.Equal(0.5, session.Time, 6);
    }

    [Fact]
    public void Continue_goes_on_from_a_hold_mark_and_lets_the_playback_out_of_a_loop()
    {
        var session = new PreviewSession(() => Deck);

        session.Continue();
        session.Advance(1.5);
        Assert.True(session.Holding);

        session.Continue();
        session.Advance(1.5);
        Assert.True(session.Looping);
        session.Advance(1);
        Assert.Equal(2.5, session.Time, 6);

        session.Continue();
        session.Advance(1);
        Assert.Equal(3.5, session.Time, 6);
        Assert.False(session.Looping);
    }

    [Fact]
    public void Continue_does_nothing_at_the_end()
    {
        var session = new PreviewSession(() => Deck);
        session.Seek(5);

        session.Continue();

        Assert.False(session.Playing);
        Assert.Equal(5, session.Time);
    }

    [Fact]
    public void Back_goes_to_the_nearest_earlier_mark_loop_start_or_scene_start()
    {
        var session = new PreviewSession(() => Deck);
        session.Seek(4.5);

        session.Back();
        Assert.Equal(4, session.Time);
        session.Back();
        Assert.Equal(2, session.Time);
        session.Back();
        Assert.Equal(1, session.Time);
        Assert.True(session.Holding);
        session.Back();
        Assert.Equal(0, session.Time);
        session.Back();
        Assert.Equal(0, session.Time);
    }
}
