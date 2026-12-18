namespace AeroScout.Vision;

/// <summary>
/// Draws the Scanning view (boxes, labels, status line, time stamp) straight into a BGRA frame,
/// so it can be recorded to video or saved as a picture. Pure CPU code with no UI dependency:
/// it looks like the on-screen view (same colours, dashed faint boxes for unconfirmed objects)
/// and costs about a millisecond per 1080p frame.
/// </summary>
public static class OverlayRenderer
{
    /// <summary>Colours as (blue, green, red), matching the on-screen view.</summary>
    public static (byte B, byte G, byte R) InkOf(ScanCategory category) => category switch
    {
        ScanCategory.Person => (70, 70, 255),
        ScanCategory.Vehicle => (255, 180, 80),
        _ => (60, 190, 255),
    };

    /// <summary>The label drawn above a box, for example "PERSON 87%" or "ANIMAL? 42%".</summary>
    public static string LabelOf(in Tracked o) =>
        $"{o.Detection.DisplayLabel}{(o.Confirmed ? "" : "?")} {(int)Math.Round(o.Detection.Score * 100)}%".ToUpperInvariant();

    /// <summary>
    /// Draws onto <paramref name="bgra"/> (width × height × 4 bytes, changed in place).
    /// <paramref name="result"/> may be null (scanner off or stale): then only the stamp is drawn.
    /// </summary>
    public static void Draw(Span<byte> bgra, int width, int height, ScanResult? result, string? stamp = null)
    {
        if (bgra.Length < width * height * 4) throw new ArgumentException("The frame is smaller than width × height × 4.", nameof(bgra));
        var canvas = new Canvas(bgra, width, height);
        if (result != null)
        {
            foreach (var o in result.Objects)
            {
                var d = o.Detection;
                var ink = InkOf(d.Category);
                float alpha = o.Confirmed ? 1f : 0.55f;
                int thick = o.Confirmed && d.Category == ScanCategory.Person ? 5 : 3;
                int x0 = (int)MathF.Round(d.X), y0 = (int)MathF.Round(d.Y), x1 = (int)MathF.Round(d.Right), y1 = (int)MathF.Round(d.Bottom);
                canvas.Frame(x0, y0, x1, y1, thick, ink, alpha, dashed: !o.Confirmed);
                string label = LabelOf(o);
                const int scale = 3;
                int w = BitmapFont.Measure(label, scale) + 12, h = BitmapFont.Height * scale + 10;
                int ly = Math.Max(0, y0 - h - 2);
                canvas.Fill(x0, ly, x0 + w, ly + h, (0, 0, 0), 0.78f * alpha);
                canvas.Frame(x0, ly, x0 + w, ly + h, 2, ink, alpha, dashed: false);
                canvas.Text(label, x0 + 6, ly + 5, scale, ink, alpha);
            }
            string summary = result.Summary();
            int people = result.Count(ScanCategory.Person);
            DrawBanner(canvas, summary, width / 2, height - 20, centred: true, people > 0 ? InkOf(ScanCategory.Person) : ((byte)255, (byte)255, (byte)255));
        }
        if (!string.IsNullOrEmpty(stamp)) DrawBanner(canvas, stamp, 20, 20, centred: false, (255, 255, 255));
    }

    private static void DrawBanner(Canvas canvas, string text, int x, int y, bool centred, (byte, byte, byte) ink)
    {
        text = text.ToUpperInvariant();
        const int scale = 3;
        int w = BitmapFont.Measure(text, scale) + 20, h = BitmapFont.Height * scale + 14;
        int left = centred ? x - w / 2 : x, top = centred ? y - h : y;
        canvas.Fill(left, top, left + w, top + h, (0, 0, 0), 0.7f);
        canvas.Text(text, left + 10, top + 7, scale, ink, 1f);
    }

    private readonly ref struct Canvas(Span<byte> pixels, int width, int height)
    {
        private readonly Span<byte> pixels = pixels;

        public void Fill(int x0, int y0, int x1, int y1, (byte B, byte G, byte R) ink, float alpha)
        {
            x0 = Math.Clamp(x0, 0, width); x1 = Math.Clamp(x1, 0, width);
            y0 = Math.Clamp(y0, 0, height); y1 = Math.Clamp(y1, 0, height);
            if (x0 >= x1 || y0 >= y1) return;
            int a = (int)(Math.Clamp(alpha, 0f, 1f) * 256);
            for (int y = y0; y < y1; y++)
            {
                var row = pixels.Slice((y * width + x0) * 4, (x1 - x0) * 4);
                if (a >= 256)
                    for (int i = 0; i < row.Length; i += 4) { row[i] = ink.B; row[i + 1] = ink.G; row[i + 2] = ink.R; row[i + 3] = 255; }
                else
                    for (int i = 0; i < row.Length; i += 4)
                    {
                        row[i] = (byte)(row[i] + ((ink.B - row[i]) * a >> 8));
                        row[i + 1] = (byte)(row[i + 1] + ((ink.G - row[i + 1]) * a >> 8));
                        row[i + 2] = (byte)(row[i + 2] + ((ink.R - row[i + 2]) * a >> 8));
                        row[i + 3] = 255;
                    }
            }
        }

        public void Frame(int x0, int y0, int x1, int y1, int thick, (byte, byte, byte) ink, float alpha, bool dashed)
        {
            if (!dashed)
            {
                Fill(x0, y0, x1, y0 + thick, ink, alpha); Fill(x0, y1 - thick, x1, y1, ink, alpha);
                Fill(x0, y0 + thick, x0 + thick, y1 - thick, ink, alpha); Fill(x1 - thick, y0 + thick, x1, y1 - thick, ink, alpha);
                return;
            }
            // 4 on, 3 off, in units of the line thickness (like the on-screen dash pattern).
            int on = 4 * thick, period = 7 * thick;
            for (int x = x0; x < x1; x += period)
            {
                Fill(x, y0, Math.Min(x + on, x1), y0 + thick, ink, alpha);
                Fill(x, y1 - thick, Math.Min(x + on, x1), y1, ink, alpha);
            }
            for (int y = y0; y < y1; y += period)
            {
                Fill(x0, y, x0 + thick, Math.Min(y + on, y1), ink, alpha);
                Fill(x1 - thick, y, x1, Math.Min(y + on, y1), ink, alpha);
            }
        }

        public void Text(string text, int x, int y, int scale, (byte, byte, byte) ink, float alpha)
        {
            foreach (char c in text)
            {
                var glyph = BitmapFont.Glyph(c);
                for (int row = 0; row < BitmapFont.Height; row++)
                    for (int col = 0; col < BitmapFont.Width; col++)
                        if ((glyph[row] >> (BitmapFont.Width - 1 - col) & 1) != 0)
                            Fill(x + col * scale, y + row * scale, x + (col + 1) * scale, y + (row + 1) * scale, ink, alpha);
                x += BitmapFont.Advance * scale;
            }
        }
    }
}

/// <summary>A small 5×7 pixel font (capitals, digits and the signs the overlay uses).</summary>
internal static class BitmapFont
{
    public const int Width = 5, Height = 7, Advance = 6;
    private static readonly Dictionary<char, byte[]> glyphs = Build();

    public static int Measure(string text, int scale) => text.Length == 0 ? 0 : (text.Length * Advance - 1) * scale;

    public static byte[] Glyph(char c) =>
        glyphs.TryGetValue(char.ToUpperInvariant(c), out var g) ? g : glyphs['?'];

    private static Dictionary<char, byte[]> Build()
    {
        // Each glyph: 7 rows of 5 pixels, '#' = ink.
        var source = new Dictionary<char, string>
        {
            [' '] = ".....|.....|.....|.....|.....|.....|.....",
            ['A'] = ".###.|#...#|#...#|#####|#...#|#...#|#...#",
            ['B'] = "####.|#...#|#...#|####.|#...#|#...#|####.",
            ['C'] = ".###.|#...#|#....|#....|#....|#...#|.###.",
            ['D'] = "####.|#...#|#...#|#...#|#...#|#...#|####.",
            ['E'] = "#####|#....|#....|####.|#....|#....|#####",
            ['F'] = "#####|#....|#....|####.|#....|#....|#....",
            ['G'] = ".###.|#...#|#....|#.###|#...#|#...#|.####",
            ['H'] = "#...#|#...#|#...#|#####|#...#|#...#|#...#",
            ['I'] = ".###.|..#..|..#..|..#..|..#..|..#..|.###.",
            ['J'] = "..###|...#.|...#.|...#.|...#.|#..#.|.##..",
            ['K'] = "#...#|#..#.|#.#..|##...|#.#..|#..#.|#...#",
            ['L'] = "#....|#....|#....|#....|#....|#....|#####",
            ['M'] = "#...#|##.##|#.#.#|#.#.#|#...#|#...#|#...#",
            ['N'] = "#...#|#...#|##..#|#.#.#|#..##|#...#|#...#",
            ['O'] = ".###.|#...#|#...#|#...#|#...#|#...#|.###.",
            ['P'] = "####.|#...#|#...#|####.|#....|#....|#....",
            ['Q'] = ".###.|#...#|#...#|#...#|#.#.#|#..#.|.##.#",
            ['R'] = "####.|#...#|#...#|####.|#.#..|#..#.|#...#",
            ['S'] = ".####|#....|#....|.###.|....#|....#|####.",
            ['T'] = "#####|..#..|..#..|..#..|..#..|..#..|..#..",
            ['U'] = "#...#|#...#|#...#|#...#|#...#|#...#|.###.",
            ['V'] = "#...#|#...#|#...#|#...#|#...#|.#.#.|..#..",
            ['W'] = "#...#|#...#|#...#|#.#.#|#.#.#|#.#.#|.#.#.",
            ['X'] = "#...#|#...#|.#.#.|..#..|.#.#.|#...#|#...#",
            ['Y'] = "#...#|#...#|.#.#.|..#..|..#..|..#..|..#..",
            ['Z'] = "#####|....#|...#.|..#..|.#...|#....|#####",
            ['0'] = ".###.|#...#|#..##|#.#.#|##..#|#...#|.###.",
            ['1'] = "..#..|.##..|..#..|..#..|..#..|..#..|.###.",
            ['2'] = ".###.|#...#|....#|...#.|..#..|.#...|#####",
            ['3'] = "#####|...#.|..#..|...#.|....#|#...#|.###.",
            ['4'] = "...#.|..##.|.#.#.|#..#.|#####|...#.|...#.",
            ['5'] = "#####|#....|####.|....#|....#|#...#|.###.",
            ['6'] = "..##.|.#...|#....|####.|#...#|#...#|.###.",
            ['7'] = "#####|....#|...#.|..#..|.#...|.#...|.#...",
            ['8'] = ".###.|#...#|#...#|.###.|#...#|#...#|.###.",
            ['9'] = ".###.|#...#|#...#|.####|....#|...#.|.##..",
            ['%'] = "##...|##..#|...#.|..#..|.#...|#..##|...##",
            ['?'] = ".###.|#...#|....#|...#.|..#..|.....|..#..",
            ['!'] = "..#..|..#..|..#..|..#..|..#..|.....|..#..",
            ['.'] = ".....|.....|.....|.....|.....|.##..|.##..",
            [','] = ".....|.....|.....|.....|.##..|..#..|.#...",
            [':'] = ".....|.##..|.##..|.....|.##..|.##..|.....",
            ['-'] = ".....|.....|.....|#####|.....|.....|.....",
            ['+'] = ".....|..#..|..#..|#####|..#..|..#..|.....",
            ['/'] = ".....|....#|...#.|..#..|.#...|#....|.....",
            ['('] = "...#.|..#..|.#...|.#...|.#...|..#..|...#.",
            [')'] = ".#...|..#..|...#.|...#.|...#.|..#..|.#...",
            ['·'] = ".....|.....|.###.|.###.|.###.|.....|.....",
            ['|'] = "..#..|..#..|..#..|..#..|..#..|..#..|..#..",
        };
        var result = new Dictionary<char, byte[]>();
        foreach (var (c, rows) in source)
        {
            var bits = rows.Split('|').Select(r => (byte)r.Aggregate(0, (v, p) => v << 1 | (p == '#' ? 1 : 0))).ToArray();
            if (bits.Length != Height) throw new InvalidOperationException($"Glyph '{c}' needs {Height} rows.");
            result[c] = bits;
        }
        return result;
    }
}
