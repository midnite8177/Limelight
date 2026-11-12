using Limelight.Core;

namespace Limelight.Tests;

public class LoopTests(MediaFolder media) : IClassFixture<MediaFolder>
{
    private const string Deck = """
        presentation({ width: 64, height: 32, fps: 10 });
        scene("one", s => {
          s.wait(1);
          s.loopUntilInput(() => { s.wait(2); });
          s.wait(1);
        });
        """;

    private Timeline Record(string body) => ScriptHost.Record(
        "presentation({ width: 64, height: 32, fps: 10 });\nscene('one', s => {\n" + body + "\n});", media.Path);

    private static double Level(short[] samples)
    {
        double sum = 0;
        foreach (var sample in samples) sum += (double)sample * sample;
        return Math.Sqrt(sum / samples.Length);
    }

    private static double Level(AudioMixer mixer, double elapsed, double drift)
    {
        var samples = new short[AudioMix.SampleRate / 10 * AudioMix.Channels];
        mixer.Mix(elapsed, drift, samples);
        return Level(samples);
    }

    [Fact]
    public void LoopUntilInput_records_a_loop_mark_around_its_body()
    {
        var timeline = ScriptHost.Record(Deck);

        Assert.Equal([new Mark(MarkKind.Loop, 3, 1)], timeline.Marks);
        Assert.Equal(4, timeline.Duration);
    }

    [Fact]
    public void A_loop_with_no_duration_is_an_error()
    {
        var error = Assert.Throws<ScriptException>(() => Record("s.loopUntilInput(() => {});"));

        Assert.Contains("loopUntilInput()", error.Message);
    }

    [Fact]
    public void The_playback_does_the_loop_again_until_the_input_then_completes_the_loop_and_continues()
    {
        var session = new PreviewSession(() => Deck);
        var wraps = new List<double>();
        session.Wrapped += wraps.Add;

        session.TogglePlay();
        session.Advance(0.5);
        Assert.False(session.Looping);

        session.Advance(1);
        Assert.True(session.Looping);
        Assert.Equal(1.5, session.Time, 6);

        session.Advance(2);
        Assert.Equal(1.5, session.Time, 6);
        Assert.Equal(2, session.Drift, 6);
        session.Advance(2);
        Assert.Equal(4, session.Drift, 6);
        Assert.Equal([1, 1], wraps);

        session.TogglePlay();
        Assert.True(session.Playing);
        Assert.False(session.Looping);
        session.Advance(1);
        Assert.Equal(2.5, session.Time, 6);
        session.Advance(1);
        Assert.Equal(3.5, session.Time, 6);
        Assert.Equal(4, session.Drift, 6);
    }

    [Fact]
    public void The_drift_grows_while_the_playback_waits_at_a_hold_mark()
    {
        var session = new PreviewSession(() => "scene('one', s => { s.wait(1); s.waitForInput(); s.wait(1); });");

        session.TogglePlay();
        session.Advance(1.5);
        session.Advance(3);

        Assert.Equal(1, session.Time);
        Assert.Equal(3, session.Drift, 6);
        Assert.True(session.Presenting);
    }

    [Fact]
    public void An_ambient_video_follows_the_elapsed_clock()
    {
        var timeline = ScriptHost.Record("""
            presentation({ width: 64, height: 32, fps: 10 });
            scene('one', s => {
              s.video('red-blue.mp4', { x: 16, y: 16, width: 32, loop: true, ambient: true });
              s.video('red-blue.mp4', { x: 48, y: 16, width: 32, loop: true });
              s.wait(4);
            });
            """, media.Path);
        using var renderer = new FrameRenderer(timeline);

        (bool Red, bool Blue) Pixel(ReadOnlySpan<byte> pixels, int x)
        {
            var i = (16 * 64 + x) * 4;
            return (pixels[i] > 180, pixels[i + 2] > 180);
        }

        var still = renderer.Render(0.5);
        Assert.True(Pixel(still, 16).Red);
        Assert.True(Pixel(still, 48).Red);

        var drifted = renderer.Render(0.5, drift: 1);
        Assert.True(Pixel(drifted, 16).Blue);
        Assert.True(Pixel(drifted, 48).Red);
    }

    [Fact]
    public void A_clip_continues_to_sound_while_the_playback_waits_at_a_mark()
    {
        var mixer = new AudioMixer(Record("s.audio('red-tone.mp4'); s.wait(4);"));

        // The playback stopped at 0.5 seconds and waited for one second.
        mixer.Track(0.5, 1);

        Assert.True(Level(mixer, 1.5, 1) > 1500);
        Assert.True(Level(mixer, 2.1, 1) < 30);
    }

    [Fact]
    public void A_clip_in_the_future_does_not_start_while_the_playback_waits_at_a_mark()
    {
        var mixer = new AudioMixer(Record("s.wait(1); s.audio('beep.wav'); s.wait(3);"));

        mixer.Track(0.5, 2);
        Assert.True(Level(mixer, 2.5, 2) < 30);
        Assert.True(Level(mixer, 3.1, 2) > 1500);
    }

    [Fact]
    public void A_clip_in_a_loop_starts_again_when_the_playback_goes_back_to_the_loop_start()
    {
        var mixer = new AudioMixer(Record("s.audio('red-tone.mp4', { volume: 0 }); s.wait(1); s.loopUntilInput(() => { s.audio('beep.wav'); s.wait(2); }); s.wait(1);"));

        Assert.True(Level(mixer, 1.1, 0) > 1500);
        Assert.True(Level(mixer, 1.6, 0) < 30);

        // The playback went back from 3 seconds to 1 second, thus the drift is 2 seconds.
        mixer.Wrap(1, 2);
        Assert.True(Level(mixer, 3.1, 2) > 1500);
        Assert.True(Level(mixer, 3.6, 2) < 30);
    }

    [Fact]
    public void The_manifest_gives_the_start_and_the_end_of_a_loop()
    {
        var json = Manifest.ToJson(ScriptHost.Record(Deck));

        Assert.Contains("{\"kind\":\"loop\",\"time\":3,\"loopStart\":1}", json);
    }
}
