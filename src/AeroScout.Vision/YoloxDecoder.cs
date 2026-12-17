namespace AeroScout.Vision;

/// <summary>
/// Decodes the raw output of the official YOLOX ONNX models (shape [1, anchors, 85]):
/// grid offsets and log sizes per stride 8/16/32, objectness, then 80 class scores.
/// </summary>
public static class YoloxDecoder
{
    private static readonly int[] Strides = [8, 16, 32];
    public const int Values = 85;

    public static int AnchorCount(int size) => Strides.Sum(s => (size / s) * (size / s));

    public static List<Detection> Decode(ReadOnlySpan<float> output, int size, float ratio, int frameWidth, int frameHeight,
        float scoreThreshold, Func<int, bool>? wanted = null)
    {
        if (output.Length < AnchorCount(size) * Values) throw new ArgumentException("Unexpected YOLOX output length.", nameof(output));
        var found = new List<Detection>();
        int anchor = 0;
        foreach (int stride in Strides)
        {
            int grid = size / stride;
            for (int gy = 0; gy < grid; gy++)
            for (int gx = 0; gx < grid; gx++, anchor++)
            {
                var row = output.Slice(anchor * Values, Values);
                float objectness = row[4];
                if (objectness < scoreThreshold) continue;
                int best = 0; float bestScore = 0;
                for (int c = 0; c < Values - 5; c++)
                    if (row[5 + c] > bestScore) { bestScore = row[5 + c]; best = c; }
                float score = objectness * bestScore;
                if (score < scoreThreshold || (wanted != null && !wanted(best))) continue;
                float cx = (row[0] + gx) * stride, cy = (row[1] + gy) * stride;
                float w = MathF.Exp(row[2]) * stride, h = MathF.Exp(row[3]) * stride;
                float x = (cx - w / 2) / ratio, y = (cy - h / 2) / ratio;
                w /= ratio; h /= ratio;
                // Clip to the frame.
                float right = Math.Min(frameWidth, x + w), bottom = Math.Min(frameHeight, y + h);
                x = Math.Max(0, x); y = Math.Max(0, y);
                if (right <= x || bottom <= y) continue;
                found.Add(new Detection(x, y, right - x, bottom - y, best, score));
            }
        }
        return found;
    }

    /// <summary>
    /// Non-maximum suppression, highest score first. Overlapping boxes are merged when they
    /// share a rescue group (person, vehicle, animal), so one dog is not shown as "dog" and
    /// "cat", and one truck not as "truck" and "car". Other classes are compared by class.
    /// </summary>
    /// <param name="containedThreshold">
    /// When set, also merges a box that lies mostly inside a better box of the same group
    /// (overlap / smaller area above this). Used for tiled scans, where a tile can see only part
    /// of an object that the full-frame pass sees whole.
    /// </param>
    public static List<Detection> Suppress(List<Detection> candidates, float iouThreshold = 0.45f, int maxResults = 100, float? containedThreshold = null)
    {
        candidates.Sort((a, b) => b.Score.CompareTo(a.Score));
        var kept = new List<Detection>();
        foreach (var candidate in candidates)
        {
            bool overlaps = false;
            for (int i = 0; i < kept.Count && !overlaps; i++)
            {
                var k = kept[i];
                if (!SameGroup(k, candidate)) continue;
                if (k.IoU(candidate) > iouThreshold) { overlaps = true; continue; }
                if (containedThreshold is not { } c || k.IoS(candidate) <= c) continue;
                overlaps = true;
                // One box holds the other: keep the bigger box (the whole object, not a part
                // that one tile saw), with the better score and that box's label.
                if (candidate.Area > k.Area) kept[i] = candidate with { Score = k.Score, ClassId = k.ClassId };
            }
            if (!overlaps) kept.Add(candidate);
            if (kept.Count >= maxResults) break;
        }
        return kept;
    }

    private static bool SameGroup(in Detection a, in Detection b) =>
        a.ClassId == b.ClassId || (a.Category != ScanCategory.Other && a.Category == b.Category);
}
