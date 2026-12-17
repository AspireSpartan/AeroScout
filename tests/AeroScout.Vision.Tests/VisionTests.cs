using System.IO.Compression;
using AeroScout.Vision;
using Xunit;

namespace AeroScout.Vision.Tests;

public class LetterboxTests
{
    [Fact]
    public void PadsBelowAndRightWith114AndKeepsBgrPlanes()
    {
        // 4x2 frame of pure blue (BGRA 255,0,0,255) into an 8x8 input.
        var bgra = new byte[4 * 2 * 4];
        for (int i = 0; i < bgra.Length; i += 4) { bgra[i] = 255; bgra[i + 3] = 255; }
        var chw = new float[3 * 8 * 8];
        float ratio = Letterbox.Fill(bgra, 4, 2, 8, chw);
        Assert.Equal(2f, ratio);
        Assert.Equal(255f, chw[0]);            // B plane, top-left
        Assert.Equal(0f, chw[64]);             // G plane, top-left
        Assert.Equal(0f, chw[128]);            // R plane, top-left
        Assert.Equal(114f, chw[7 * 8 + 0]);    // B plane, bottom row is padding
        Assert.Equal(255f, chw[3 * 8 + 7]);    // B plane, row 3 is still image (height 4)
    }
}

public class DecoderTests
{
    [Fact]
    public void DecodesOneAnchorIntoFrameCoordinates()
    {
        int size = 64;
        var output = new float[YoloxDecoder.AnchorCount(size) * YoloxDecoder.Values];
        // First anchor of stride 8 at grid (0,0): centre offset 1,1 => centre (8,8); size e^0*8 = 8.
        output[0] = 1; output[1] = 1; output[2] = 0; output[3] = 0; output[4] = 0.9f; output[5 + 0] = 0.9f;
        var found = YoloxDecoder.Decode(output, size, ratio: 0.5f, frameWidth: 128, frameHeight: 128, scoreThreshold: 0.3f);
        var d = Assert.Single(found);
        Assert.Equal(ScanCategory.Person, d.Category);
        Assert.Equal(8f, d.X, 3); Assert.Equal(8f, d.Y, 3);
        Assert.Equal(16f, d.Width, 3); Assert.Equal(16f, d.Height, 3);
        Assert.Equal(0.81f, d.Score, 3);
    }

    [Fact]
    public void SuppressKeepsBestOfOverlappingBoxesPerClass()
    {
        var boxes = new List<Detection>
        {
            new(0, 0, 100, 100, 0, 0.6f),
            new(5, 5, 100, 100, 0, 0.9f),
            new(5, 5, 100, 100, 2, 0.5f),   // other class survives
            new(300, 300, 50, 50, 0, 0.4f), // far away survives
            new(6, 6, 100, 100, 7, 0.45f),  // truck over the car: same vehicle, merged
        };
        var kept = YoloxDecoder.Suppress(boxes);
        Assert.Equal(3, kept.Count);
        Assert.Equal(0.9f, kept[0].Score);
    }

    [Fact]
    public void CategoriesMatchRescueGroups()
    {
        Assert.Equal(ScanCategory.Person, Coco.CategoryOf(0));
        Assert.Equal(ScanCategory.Vehicle, Coco.CategoryOf(2));   // car
        Assert.Equal(ScanCategory.Vehicle, Coco.CategoryOf(8));   // boat
        Assert.Equal(ScanCategory.Animal, Coco.CategoryOf(16));   // dog
        Assert.Equal(ScanCategory.Other, Coco.CategoryOf(39));    // bottle
        Assert.False(Coco.IsScanned(39));
    }
}

public class AlertPolicyTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void BeepsWhenAPersonAppearsThenOnlyAsReminder()
    {
        var policy = new AlertPolicy();
        Assert.Equal(AlertKind.None, policy.Update(0, S(0)));
        Assert.Equal(AlertKind.PersonFound, policy.Update(1, S(1)));
        Assert.Equal(AlertKind.None, policy.Update(1, S(2)));
        Assert.Equal(AlertKind.None, policy.Update(0, S(2.5)));   // one missed scan
        Assert.Equal(AlertKind.None, policy.Update(1, S(3)));     // same person back: no beep
        Assert.Equal(AlertKind.PersonFound, policy.Update(1, S(9.1))); // reminder after 8 s
    }

    [Fact]
    public void BeepsForASecondPersonAfterCooldown()
    {
        var policy = new AlertPolicy();
        Assert.Equal(AlertKind.PersonFound, policy.Update(1, S(0)));
        Assert.Equal(AlertKind.None, policy.Update(2, S(1)));      // within 2 s cooldown
        Assert.Equal(AlertKind.PersonFound, policy.Update(2, S(2.1)));
    }

    [Fact]
    public void ForgetsAfterPeopleLeave()
    {
        var policy = new AlertPolicy();
        Assert.Equal(AlertKind.PersonFound, policy.Update(1, S(0)));
        Assert.Equal(AlertKind.None, policy.Update(0, S(1)));
        Assert.Equal(AlertKind.None, policy.Update(0, S(2)));      // gone 2 s => forgotten
        Assert.Equal(AlertKind.PersonFound, policy.Update(1, S(3)));
    }
}

public class DetectorTests
{
    private static byte[] LoadDog()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "dog-768x576.bgra.gz"));
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var memory = new MemoryStream();
        gzip.CopyTo(memory);
        return memory.ToArray();
    }

    public static TheoryData<string> Tiers => new() { "low", "high" };

    [Theory]
    [MemberData(nameof(Tiers))]
    public void FindsBicycleTruckAndDogInSampleImage(string tierName)
    {
        var tier = ScanTier.FromName(tierName);
        using var detector = new Detector(Path.Combine(AppContext.BaseDirectory, "models", tier.ModelFile), tier, preferGpu: false);
        Assert.Equal("CPU", detector.Device);
        var found = detector.Detect(LoadDog(), 768, 576, Coco.IsScanned);

        // Reference boxes from the YOLOX Python demo decoding of the same image (x, y, w, h).
        // The rescue group matters, not the exact class: the tiny model calls the dog a cat
        // about as often as a dog, and the truck a car.
        AssertFound(found, new Detection(125, 130, 436, 288, 1, 1));   // bicycle
        AssertFound(found, new Detection(470, 81, 218, 89, 7, 1));     // truck
        AssertFound(found, new Detection(131, 218, 182, 322, 16, 1));  // dog
        Assert.Equal(3, found.Count);                                  // one box per object
        Assert.DoesNotContain(found, d => d.Category == ScanCategory.Person);
    }

    private static void AssertFound(IReadOnlyList<Detection> found, Detection expected)
    {
        var match = found.Where(d => d.Category == expected.Category)
            .OrderByDescending(d => d.IoU(expected)).FirstOrDefault();
        Assert.True(match.IoU(expected) > 0.6f,
            $"No {expected.Category} near the reference box. Found: " + string.Join("; ", found.Select(d => $"{d.Label} {d.Score:0.00} [{d.X:0},{d.Y:0},{d.Width:0},{d.Height:0}]")));
        Assert.True(match.Score > 0.35f);
    }
}

public class ScanWorkerTests
{
    [Fact]
    public async Task ScansTheNewestFrameInTheBackground()
    {
        var tier = ScanTier.Low;
        string model = Path.Combine(AppContext.BaseDirectory, "models", tier.ModelFile);
        await using var worker = new ScanWorker(() => new Detector(model, tier, preferGpu: false), 768, 576);
        var done = new TaskCompletionSource<ScanResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.Scanned += result => done.TrySetResult(result);
        worker.Failed += message => done.TrySetException(new Exception(message));
        using (var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "dog-768x576.bgra.gz")))
        using (var gzip = new GZipStream(file, CompressionMode.Decompress))
        using (var memory = new MemoryStream())
        {
            gzip.CopyTo(memory);
            worker.Submit(memory.ToArray(), timestamp: 42);
        }
        var scanned = await done.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(42, scanned.FrameTimestamp);
        Assert.True(scanned.Count(ScanCategory.Animal) == 1, string.Join("; ", scanned.Detections.Select(d => $"{d.Label} {d.Score:0.00} [{d.X:0},{d.Y:0},{d.Width:0},{d.Height:0}]")));
        Assert.Same(scanned, worker.Latest);
    }

    [Fact]
    public async Task ReportsAMissingModelInsteadOfCrashing()
    {
        await using var worker = new ScanWorker(() => new Detector("missing.onnx", ScanTier.Low, preferGpu: false));
        var failed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.Failed += message => failed.TrySetResult(message);
        Assert.Contains("model not found", await failed.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }
}
