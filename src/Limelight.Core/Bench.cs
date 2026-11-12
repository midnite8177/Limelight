using System.Diagnostics;

namespace Limelight.Core;

/// <summary>Measures the time that the renderer needs for each frame of a timeline, in the sequence of a playback.</summary>
public static class Bench
{
    public static string Run(Timeline timeline)
    {
        if (timeline.FrameCount == 0) throw new ScriptException("The presentation has no frames. Add a scene that has a duration.");

        var audioStart = Stopwatch.GetTimestamp();
        _ = new AudioMixer(timeline);
        var audioLoad = Stopwatch.GetElapsedTime(audioStart).TotalMilliseconds;

        var times = new double[timeline.FrameCount];
        using (var renderer = new FrameRenderer(timeline) { FastVideo = true, Live = true })
        {
            renderer.Prepare();
            for (var frame = 0; frame < times.Length; frame++)
            {
                var start = Stopwatch.GetTimestamp();
                renderer.Render((double)frame / timeline.Fps);
                times[frame] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
        }

        var budget = 1000.0 / timeline.Fps;
        var slowest = Array.IndexOf(times, times.Max());
        var late = times.Count(t => t > budget);
        Array.Sort(times);
        return $"""
            Frames:        {times.Length} at {timeline.Width} by {timeline.Height}, {timeline.Fps} frames for each second
            Frame budget:  {budget:0.0} ms
            Draw time:     {times.Average():0.00} ms average, {times[times.Length / 2]:0.00} ms median, {times[(int)(times.Length * 0.95)]:0.00} ms at 95 %, {times[^1]:0.00} ms maximum
            Slowest frame: at {(double)slowest / timeline.Fps:0.00} seconds
            Late frames:   {late} of {times.Length}
            Audio load:    {audioLoad:0} ms for {timeline.Audio.Count} clips
            """;
    }
}
