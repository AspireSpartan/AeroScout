// AeroScout addition (not part of upstream FPV Studio): records a changed copy of the video,
// for example the Scanning view with its boxes drawn in, next to (or instead of) the clean recording.
using System.Diagnostics;
using System.Threading.Channels;

namespace Goggles3.Core;

/// <summary>
/// Records a copy of each frame after <c>draw</c> has changed it, on its own thread, so the decoder and the
/// preview never wait for the drawing. The copies come from a fixed set of reused buffers (about 66 MB at
/// 1080p) instead of a new 8 MB array per frame, which matters on laptops with little memory. Frames are thinned to <c>fps</c> and, if the drawing or encoder
/// falls behind, dropped (and counted) instead of piling up in memory. Uses the same encoder, profile and
/// 5/10-minute splitting as the clean recording.
/// </summary>
public sealed class FrameRecording : IAsyncDisposable
{
    private readonly record struct Frame(byte[] Pixels, long Captured);
    private readonly Channel<Frame> pending = Channel.CreateBounded<Frame>(new BoundedChannelOptions(2)
    { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly Mp4Recorder recorder;
    private readonly Task worker;
    private readonly long interval;
    private readonly object gate = new();
    private Task? shutdown;
    private long lastAccepted = long.MinValue, dropped;

    /// <param name="audio">Optional sound track (alert sounds); null records video only.</param>
    public FrameRecording(string path, int fps, RecordingProfile profile, Action<byte[], long> draw, Action<RecordingResult> finished, AudioCues? audio = null)
        : this(path, fps, profile, draw, finished, null, audio) { }

    internal FrameRecording(string path, int fps, RecordingProfile profile, Action<byte[], long> draw, Action<RecordingResult> finished,
        Func<string, int, RecordingProfile, IVideoSink>? openSink, AudioCues? audio = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fps);
        interval = Stopwatch.Frequency / fps;
        recorder = new Mp4Recorder(path, fps, profile,
            result => finished(result with { Dropped = result.Dropped + Interlocked.Read(ref dropped) }), openSink, audio);
        worker = Task.Factory.StartNew(() =>
        {
            // The recorder holds at most its queue (4) plus the previous frame; with the one being drawn,
            // 8 buffers means a buffer is never reused while the encoder may still read it.
            var buffers = new byte[8][];
            int next = 0;
            while (pending.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
                while (pending.Reader.TryRead(out var frame))
                {
                    var target = buffers[next] is { } b && b.Length == frame.Pixels.Length ? b
                        : buffers[next] = GC.AllocateUninitializedArray<byte>(frame.Pixels.Length);
                    next = (next + 1) % buffers.Length;
                    frame.Pixels.CopyTo(target, 0);
                    try { draw(target, frame.Captured); }
                    catch (Exception error) { Trace.WriteLine("FrameRecording: drawing failed. " + error.Message); }
                    recorder.Append(target, frame.Captured);
                }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>Offers a decoded frame (shared, read-only). Never blocks; call from the decoder thread.</summary>
    public void Append(byte[] pixels, long captured)
    {
        // Thin to the target rate (the clean recording keeps every frame).
        if (lastAccepted != long.MinValue && captured - lastAccepted < interval - interval / 8) return;
        lastAccepted = captured;
        if (!pending.Writer.TryWrite(new Frame(pixels, captured))) Interlocked.Increment(ref dropped);
    }

    public ValueTask DisposeAsync()
    {
        lock (gate) return new ValueTask(shutdown ??= FinishAsync());
    }

    private async Task FinishAsync()
    {
        pending.Writer.TryComplete();
        await worker.ConfigureAwait(false);
        await recorder.FinishAsync().ConfigureAwait(false);
    }
}
