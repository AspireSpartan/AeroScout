namespace AeroScout.Vision;

/// <summary>What a detection means for a search-and-rescue spotter.</summary>
public enum ScanCategory { Person, Vehicle, Animal, Other }

/// <summary>One detected object, in source-frame pixel coordinates.</summary>
public readonly record struct Detection(float X, float Y, float Width, float Height, int ClassId, float Score)
{
    public ScanCategory Category => Coco.CategoryOf(ClassId);
    public string Label => Coco.NameOf(ClassId);
    /// <summary>What the spotter sees. Animals are shown as "animal": the small model often mixes up
    /// species (cat, dog, sheep), and for rescue the group is what matters.</summary>
    public string DisplayLabel => Category == ScanCategory.Animal ? "animal" : Label;
    public float Right => X + Width;
    public float Bottom => Y + Height;
    public float Area => Math.Max(0, Width) * Math.Max(0, Height);

    public float IoU(in Detection other)
    {
        float left = Math.Max(X, other.X), top = Math.Max(Y, other.Y);
        float right = Math.Min(Right, other.Right), bottom = Math.Min(Bottom, other.Bottom);
        float overlap = Math.Max(0, right - left) * Math.Max(0, bottom - top);
        float union = Area + other.Area - overlap;
        return union <= 0 ? 0 : overlap / union;
    }

    /// <summary>Overlap divided by the smaller box's area (1 when one box sits inside the other).</summary>
    public float IoS(in Detection other)
    {
        float left = Math.Max(X, other.X), top = Math.Max(Y, other.Y);
        float right = Math.Min(Right, other.Right), bottom = Math.Min(Bottom, other.Bottom);
        float overlap = Math.Max(0, right - left) * Math.Max(0, bottom - top);
        float smaller = Math.Min(Area, other.Area);
        return smaller <= 0 ? 0 : overlap / smaller;
    }
}

/// <summary>The 80 COCO classes the YOLOX models are trained on.</summary>
public static class Coco
{
    public static readonly string[] Names =
    [
        "person", "bicycle", "car", "motorcycle", "airplane", "bus", "train", "truck", "boat", "traffic light",
        "fire hydrant", "stop sign", "parking meter", "bench", "bird", "cat", "dog", "horse", "sheep", "cow",
        "elephant", "bear", "zebra", "giraffe", "backpack", "umbrella", "handbag", "tie", "suitcase", "frisbee",
        "skis", "snowboard", "sports ball", "kite", "baseball bat", "baseball glove", "skateboard", "surfboard",
        "tennis racket", "bottle", "wine glass", "cup", "fork", "knife", "spoon", "bowl", "banana", "apple",
        "sandwich", "orange", "broccoli", "carrot", "hot dog", "pizza", "donut", "cake", "chair", "couch",
        "potted plant", "bed", "dining table", "toilet", "tv", "laptop", "mouse", "remote", "keyboard",
        "cell phone", "microwave", "oven", "toaster", "sink", "refrigerator", "book", "clock", "vase",
        "scissors", "teddy bear", "hair drier", "toothbrush",
    ];

    public static string NameOf(int classId) => classId >= 0 && classId < Names.Length ? Names[classId] : "object";

    /// <summary>True for the classes a rescue scan shows: people, vehicles and animals.</summary>
    public static bool IsScanned(int classId) => CategoryOf(classId) != ScanCategory.Other;

    public static ScanCategory CategoryOf(int classId) => classId switch
    {
        0 => ScanCategory.Person,
        >= 1 and <= 8 => ScanCategory.Vehicle,    // bicycle .. boat
        >= 14 and <= 23 => ScanCategory.Animal,   // bird .. giraffe
        _ => ScanCategory.Other,
    };
}
