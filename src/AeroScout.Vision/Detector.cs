using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace AeroScout.Vision;

/// <summary>
/// Performance tier. Low spec runs the small model at 416 px; high spec runs the
/// larger model at 640 px. Both find people, vehicles and animals.
/// </summary>
public sealed record ScanTier(string Name, string ModelFile, int InputSize, double MaxScansPerSecond, float ScoreThreshold)
{
    public static readonly ScanTier Low = new("Low spec", "yolox_tiny.onnx", 416, 10, 0.35f);
    public static readonly ScanTier High = new("High spec", "yolox_s.onnx", 640, 30, 0.35f);

    public static ScanTier FromName(string? name) =>
        string.Equals(name, "high", StringComparison.OrdinalIgnoreCase) ? High : Low;
}

/// <summary>Runs a YOLOX ONNX model on BGRA frames. Uses the GPU through DirectML on Windows when available.</summary>
public sealed class Detector : IDisposable
{
    private readonly InferenceSession session;
    private readonly string inputName;
    private readonly float[] input;
    private readonly int[] shape;
    public ScanTier Tier { get; }
    /// <summary>"GPU (DirectML)" or "CPU".</summary>
    public string Device { get; }

    public Detector(string modelPath, ScanTier tier, bool preferGpu = true)
    {
        Tier = tier;
        if (!File.Exists(modelPath)) throw new FileNotFoundException("Scanner model not found. Extract the complete AeroScout ZIP.", modelPath);
        (session, Device) = Open(modelPath, preferGpu);
        inputName = session.InputMetadata.Keys.First();
        int size = tier.InputSize;
        var declared = session.InputMetadata[inputName].Dimensions;
        if (declared.Length != 4 || declared[2] != size || declared[3] != size)
            throw new InvalidDataException($"Model input is not 1x3x{size}x{size}.");
        input = new float[3 * size * size];
        shape = [1, 3, size, size];
    }

    private static (InferenceSession, string) Open(string modelPath, bool preferGpu)
    {
        if (preferGpu && OperatingSystem.IsWindows())
        {
            try
            {
                var gpu = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
                // DirectML requires these two settings.
                gpu.EnableMemoryPattern = false;
                gpu.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL;
                gpu.AppendExecutionProvider_DML(0);
                return (new InferenceSession(modelPath, gpu), "GPU (DirectML)");
            }
            catch (Exception error) when (error is OnnxRuntimeException or EntryPointNotFoundException or DllNotFoundException)
            {
                Trace.WriteLine("AeroScout: DirectML unavailable, using CPU. " + error.Message);
            }
        }
        var cpu = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
        cpu.IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount / 2);
        return (new InferenceSession(modelPath, cpu), "CPU");
    }

    /// <summary>
    /// Also scan the frame in 2 x 2 overlapping tiles, on top of the whole frame. Each tile is
    /// scaled down about half as much, so small and far objects (a person far below the drone)
    /// keep enough pixels to be found. Costs five model runs per scan instead of one.
    /// </summary>
    public bool Tiled { get; set; }

    /// <summary>Detects objects in one BGRA frame. Not thread-safe; call from one worker.</summary>
    public IReadOnlyList<Detection> Detect(ReadOnlySpan<byte> bgra, int width, int height, Func<int, bool>? wanted = null)
    {
        var whole = new Region(0, 0, width, height);
        var found = Run(bgra, width, height, whole, wanted);
        if (!Tiled) return YoloxDecoder.Suppress(found);
        foreach (var tile in Region.Tiles(width, height, 2, 2))
            found.AddRange(Run(bgra, width, height, tile, wanted));
        return YoloxDecoder.Suppress(found, containedThreshold: 0.8f);
    }

    private List<Detection> Run(ReadOnlySpan<byte> bgra, int width, int height, Region crop, Func<int, bool>? wanted)
    {
        int size = Tier.InputSize;
        float ratio = Letterbox.Fill(bgra, width, height, crop, size, input);
        var tensor = new DenseTensor<float>(input, shape);
        using var results = session.Run([NamedOnnxValue.CreateFromTensor(inputName, tensor)]);
        var output = results.First().AsTensor<float>();
        float[] raw = output is DenseTensor<float> dense ? dense.Buffer.ToArray() : output.ToArray();
        var found = YoloxDecoder.Decode(raw, size, ratio, crop.Width, crop.Height, Tier.ScoreThreshold, wanted);
        if (crop.X != 0 || crop.Y != 0)
            for (int i = 0; i < found.Count; i++)
                found[i] = found[i] with { X = found[i].X + crop.X, Y = found[i].Y + crop.Y };
        if (crop.Width == width && crop.Height == height) return found;
        // A box that touches a tile edge inside the frame is an object cut by the tile. The
        // overlapping tile or the whole-frame pass sees it whole, so drop the cut piece.
        const float edge = 2;
        found.RemoveAll(d =>
            (crop.X > 0 && d.X <= crop.X + edge) || (crop.Right < width && d.Right >= crop.Right - edge) ||
            (crop.Y > 0 && d.Y <= crop.Y + edge) || (crop.Bottom < height && d.Bottom >= crop.Bottom - edge));
        return found;
    }

    public void Dispose() => session.Dispose();
}
