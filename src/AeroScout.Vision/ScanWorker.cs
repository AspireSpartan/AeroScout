using System.Diagnostics;

namespace AeroScout.Vision;

/// <summary>The latest scan of one frame.</summary>
public sealed record ScanResult(IReadOnlyList<Tracked> Objects, long FrameTimestamp, double InferenceMs, double ScansPerSecond, string Device, bool Tiled = false)
{
    public IEnumerable<Detection> Detections => Objects.Select(o => o.Detection);
    /// <summary>Confirmed objects of a group (these count and beep).</summary>
    public int Count(ScanCategory category) => Objects.Count(o => o.Confirmed && o.Category == category);
    /// <summary>Boxes of a group not yet confirmed (shown faintly, not counted).</summary>
    public int Unconfirmed(ScanCategory category) => Objects.Count(o => !o.Confirmed && o.Category == category);

    /// <summary>The status line, for example "2 PERSONS (+1 unsure) · 0 vehicle · 1 animal · 12 scans/s · GPU · tiles".
    /// The screen adds a warning sign in front when people are found.</summary>
    public string Summary()
    {
        int people = Count(ScanCategory.Person), unsure = Unconfirmed(ScanCategory.Person);
        return (people > 0 ? $"{people} PERSON{(people > 1 ? "S" : "")}" : "No people") +
            (unsure > 0 ? $" (+{unsure} unsure)" : "") + "  ·  " +
            $"{Count(ScanCategory.Vehicle)} vehicle  ·  {Count(ScanCategory.Animal)} animal  ·  " +
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{ScansPerSecond:0} scans/s  ·  {Device}{(Tiled ? " · tiles" : "")}");
    }
}

/// <summary>
/// Scans video frames on a background thread without ever slowing the video:
/// only the newest frame is kept, older frames are skipped, and the scan rate is
/// capped by the tier. Frames are shared, read-only BGRA buffers.
/// </summary>
public sealed class ScanWorker : IAsyncDisposable
{
    private readonly record struct Pending(byte[] Pixels, long Timestamp);

    private readonly Func<Detector> createDetector;
    private readonly int width, height;
    private readonly CancellationTokenSource stop = new();
    private readonly SemaphoreSlim signal = new(0, 1);
    private readonly Task loop;
    private Pending? pending;
    private ScanResult? latest;

    /// <summary>Raised on the worker thread after each scan.</summary>
    public event Action<ScanResult>? Scanned;
    /// <summary>Raised if the scanner cannot start or fails.</summary>
    public event Action<string>? Failed;

    public ScanResult? Latest => Volatile.Read(ref latest);

    /// <summary>Scan in tiles too (see <see cref="Detector.Tiled"/>). Null = automatic: on when the GPU is used.</summary>
    public bool? Tiled { get; set; }
    private readonly Tracker tracker = new();

    public ScanWorker(Func<Detector> createDetector, int width = 1920, int height = 1080)
    {
        this.createDetector = createDetector;
        this.width = width; this.height = height;
        loop = Task.Run(RunAsync);
    }

    /// <summary>Offers a frame; returns immediately. Replaces any frame not yet scanned.</summary>
    public void Submit(byte[] bgra, long timestamp)
    {
        if (stop.IsCancellationRequested) return;
        lock (signal)
        {
            pending = new Pending(bgra, timestamp);
            if (signal.CurrentCount == 0) signal.Release();
        }
    }

    private async Task RunAsync()
    {
        Detector detector;
        try { detector = createDetector(); }
        catch (Exception error) { Failed?.Invoke(error.Message); return; }
        using (detector)
        {
            var minGap = TimeSpan.FromSeconds(1 / detector.Tier.MaxScansPerSecond);
            var rate = new Queue<long>();
            long lastStart = 0;
            try
            {
                while (true)
                {
                    await signal.WaitAsync(stop.Token).ConfigureAwait(false);
                    var wait = minGap - Stopwatch.GetElapsedTime(lastStart);
                    if (lastStart != 0 && wait > TimeSpan.Zero) await Task.Delay(wait, stop.Token).ConfigureAwait(false);
                    Pending? job;
                    lock (signal) { job = pending; pending = null; }
                    if (job is not { } frame) continue;
                    lastStart = Stopwatch.GetTimestamp();
                    detector.Tiled = Tiled ?? detector.Device != "CPU";
                    var found = tracker.Update(detector.Detect(frame.Pixels, width, height, Coco.IsScanned));
                    double ms = Stopwatch.GetElapsedTime(lastStart).TotalMilliseconds;
                    long now = Stopwatch.GetTimestamp();
                    rate.Enqueue(now);
                    while (rate.Count > 0 && Stopwatch.GetElapsedTime(rate.Peek(), now).TotalSeconds > 2) rate.Dequeue();
                    var result = new ScanResult(found, frame.Timestamp, ms, rate.Count / 2.0, detector.Device, detector.Tiled);
                    Volatile.Write(ref latest, result);
                    Scanned?.Invoke(result);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception error) { Failed?.Invoke(error.Message); }
        }
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        try { await loop.ConfigureAwait(false); } catch (OperationCanceledException) { }
        stop.Dispose();
    }
}
