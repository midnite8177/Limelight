using System.Buffers;

namespace Limelight.Core;

/// <summary>
/// Draws the frames of a render on more than one processor core, and gives them to the encoder in their sequence.
/// Each core has its own renderer. A frame is a function of the timeline and a time, thus two renderers give the
/// same pixels for the same time.
/// </summary>
public static class ParallelFrames
{
    /// <summary>
    /// The number of renderers for a timeline. A timeline with a video node has four renderers at most, because
    /// each renderer has its own decoder for each video. A decoder that goes forward by a small number of frames
    /// reads those frames and does not start again, thus a renderer can draw each fourth frame.
    /// </summary>
    public static int Workers(Timeline timeline, int frames)
    {
        var most = timeline.Scenes.SelectMany(s => s.Nodes).Any(n => n.Kind == NodeKind.Video) ? 4 : 8;
        // Two cores stay free for the encoder, which is a different process.
        return Math.Clamp(Math.Min(Environment.ProcessorCount - 2, frames / 16), 1, most);
    }

    /// <summary>Draws each frame and calls the write function with its pixels, in the sequence of the frames.</summary>
    /// <param name="frames">The time of the timeline and the drift of each frame.</param>
    /// <param name="workers">The number of renderers. Zero selects the number for the timeline.</param>
    /// <param name="states">The values of the state variables for each frame, or null for the start values.</param>
    public static void Draw(Timeline timeline, IReadOnlyList<(double Time, double Drift)> frames, bool captions, bool live, Action<ReadOnlySpan<byte>> write, int workers = 0,
        IReadOnlyList<IReadOnlyDictionary<string, double>>? states = null, IReadOnlyList<bool>? posters = null, IReadOnlyList<(double Mark, double Held)?>? waits = null)
    {
        // A frame that shows the thumbnail is the same picture each time.
        var poster = posters is not null && posters.Contains(true) ? Thumbnails.Pixels(timeline) : null;
        bool Poster(int index) => poster is not null && posters![index];
        if (workers <= 0) workers = Workers(timeline, frames.Count);
        if (workers == 1)
        {
            using var renderer = new FrameRenderer(timeline) { ShowCaptions = captions, Live = live };
            for (var i = 0; i < frames.Count; i++)
            {
                renderer.State = states?[i];
                renderer.Wait = waits?[i];
                write(Poster(i) ? poster : renderer.Render(frames[i].Time, frames[i].Drift));
            }
            return;
        }

        var size = timeline.Width * timeline.Height * 4;
        var ready = new Dictionary<int, byte[]>();
        var gate = new object();
        // The renderers do not go far ahead of the encoder, thus the frames that wait use a limited quantity of memory.
        var ahead = workers * 3;
        int next = 0, written = 0;
        Exception? failure = null;

        var threads = Enumerable.Range(0, workers).Select(_ => new Thread(() =>
        {
            try
            {
                using var renderer = new FrameRenderer(timeline) { ShowCaptions = captions, Live = live };
                while (true)
                {
                    int index;
                    lock (gate)
                    {
                        while (failure is null && next < frames.Count && next >= written + ahead) Monitor.Wait(gate);
                        if (failure is not null || next >= frames.Count) return;
                        index = next++;
                    }
                    var pixels = ArrayPool<byte>.Shared.Rent(size);
                    renderer.State = states?[index];
                    renderer.Wait = waits?[index];
                    if (Poster(index)) poster!.CopyTo(pixels, 0);
                    else renderer.Render(frames[index].Time, frames[index].Drift).CopyTo(pixels);
                    lock (gate)
                    {
                        ready[index] = pixels;
                        Monitor.PulseAll(gate);
                    }
                }
            }
            catch (Exception e)
            {
                lock (gate)
                {
                    failure ??= e;
                    Monitor.PulseAll(gate);
                }
            }
        }) { IsBackground = true, Name = "Limelight render" }).ToArray();
        foreach (var thread in threads) thread.Start();

        try
        {
            for (; written < frames.Count;)
            {
                byte[] pixels;
                lock (gate)
                {
                    while (failure is null && !ready.ContainsKey(written)) Monitor.Wait(gate);
                    if (failure is not null) break;
                    ready.Remove(written, out pixels!);
                }
                try
                {
                    write(pixels.AsSpan(0, size));
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(pixels);
                }
                lock (gate)
                {
                    written++;
                    Monitor.PulseAll(gate);
                }
            }
        }
        catch (Exception e)
        {
            // The encoder closed its input, or a different fault stopped the write. The renderers must stop also.
            lock (gate)
            {
                failure ??= e;
                Monitor.PulseAll(gate);
            }
        }
        foreach (var thread in threads) thread.Join();
        if (failure is ScriptException or IOException) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        if (failure is not null) throw new ScriptException($"The render failed: {failure.Message}", failure);
    }
}
