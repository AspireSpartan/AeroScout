using System.Numerics;

namespace AeroScout.Vision;

/// <summary>A detection with its identity across scans and whether it is confirmed.</summary>
public readonly record struct Tracked(Detection Detection, int Id, int Hits, bool Confirmed)
{
    public ScanCategory Category => Detection.Category;
}

/// <summary>
/// Follows objects from scan to scan so one-off mistakes do not count. An object is
/// <b>confirmed</b> only when it was seen in at least <see cref="NeedHits"/> of the last
/// <see cref="Window"/> scans and its best score reached the group's confirm score
/// (people need more than the other groups). Only confirmed people are counted and beep;
/// unconfirmed boxes are still drawn, faintly, so the spotter can judge them.
/// </summary>
public sealed class Tracker
{
    public int Window { get; init; } = 4;
    public int NeedHits { get; init; } = 3;
    public float PersonConfirmScore { get; init; } = 0.5f;
    public float OtherConfirmScore { get; init; } = 0.4f;
    public float MatchIoU { get; init; } = 0.2f;

    private sealed class Track
    {
        public int Id;
        public Detection Last;
        public uint History;   // bit 0 = this scan, bit 1 = previous scan, ...
        public float Best;
    }

    private readonly List<Track> tracks = [];
    private int nextId = 1;

    public IReadOnlyList<Tracked> Update(IReadOnlyList<Detection> detections)
    {
        uint mask = (1u << Window) - 1;
        foreach (var track in tracks) track.History = (track.History << 1) & mask;

        var claimed = new HashSet<Track>();
        var result = new List<Tracked>(detections.Count);
        foreach (var d in detections.OrderByDescending(d => d.Score))
        {
            Track? best = null; float bestMatch = 0;
            foreach (var track in tracks)
            {
                if (claimed.Contains(track) || track.Last.Category != d.Category) continue;
                float match = Match(track.Last, d);
                if (match > bestMatch) { bestMatch = match; best = track; }
            }
            if (best == null)
            {
                best = new Track { Id = nextId++ };
                tracks.Add(best);
            }
            claimed.Add(best);
            best.Last = d; best.History |= 1; best.Best = Math.Max(best.Best, d.Score);
            int hits = BitOperations.PopCount(best.History);
            float need = d.Category == ScanCategory.Person ? PersonConfirmScore : OtherConfirmScore;
            result.Add(new Tracked(d, best.Id, hits, hits >= NeedHits && best.Best >= need));
        }
        tracks.RemoveAll(t => t.History == 0);
        return result;
    }

    /// <summary>How well a new box continues an old one: IoU, or a weaker score for a nearby centre (fast pans).</summary>
    private float Match(in Detection old, in Detection now)
    {
        float iou = old.IoU(now);
        if (iou >= MatchIoU) return 1 + iou;
        float dx = (old.X + old.Width / 2) - (now.X + now.Width / 2), dy = (old.Y + old.Height / 2) - (now.Y + now.Height / 2);
        float reach = 0.6f * Math.Max(Math.Max(old.Width, old.Height), Math.Max(now.Width, now.Height));
        float distance = MathF.Sqrt(dx * dx + dy * dy);
        return distance < reach ? 1 - distance / reach : 0;
    }

    public void Reset() { tracks.Clear(); }
}
