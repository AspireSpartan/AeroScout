namespace AeroScout.Vision;

/// <summary>
/// Turns a BGRA video frame into the YOLOX input tensor: the frame is scaled to fit
/// a square of <c>size</c> pixels keeping its aspect ratio, placed at the top-left,
/// padded with grey (114), and stored as planar B, G, R floats in 0..255.
/// </summary>
public static class Letterbox
{
    public const float PadValue = 114f;

    /// <summary>Returns the scale factor from source pixels to model pixels.</summary>
    public static float Fill(ReadOnlySpan<byte> bgra, int width, int height, int size, Span<float> chw)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (bgra.Length < width * height * 4) throw new ArgumentException("Frame buffer is smaller than width x height x 4.", nameof(bgra));
        int plane = size * size;
        if (chw.Length < plane * 3) throw new ArgumentException("Tensor buffer is too small.", nameof(chw));

        float ratio = Math.Min((float)size / width, (float)size / height);
        int scaledW = Math.Min(size, (int)(width * ratio));
        int scaledH = Math.Min(size, (int)(height * ratio));
        chw[..(plane * 3)].Fill(PadValue);

        Span<float> blue = chw[..plane], green = chw.Slice(plane, plane), red = chw.Slice(plane * 2, plane);
        float step = 1f / ratio;
        int stride = width * 4;
        for (int y = 0; y < scaledH; y++)
        {
            // Bilinear sampling at the centre of each destination pixel.
            float sy = Math.Clamp((y + 0.5f) * step - 0.5f, 0, height - 1);
            int y0 = (int)sy, y1 = Math.Min(y0 + 1, height - 1);
            float fy = sy - y0;
            int row0 = y0 * stride, row1 = y1 * stride, dst = y * size;
            for (int x = 0; x < scaledW; x++)
            {
                float sx = Math.Clamp((x + 0.5f) * step - 0.5f, 0, width - 1);
                int x0 = (int)sx, x1 = Math.Min(x0 + 1, width - 1);
                float fx = sx - x0;
                int a = row0 + x0 * 4, b = row0 + x1 * 4, c = row1 + x0 * 4, d = row1 + x1 * 4;
                float w00 = (1 - fx) * (1 - fy), w01 = fx * (1 - fy), w10 = (1 - fx) * fy, w11 = fx * fy;
                blue[dst + x] = bgra[a] * w00 + bgra[b] * w01 + bgra[c] * w10 + bgra[d] * w11;
                green[dst + x] = bgra[a + 1] * w00 + bgra[b + 1] * w01 + bgra[c + 1] * w10 + bgra[d + 1] * w11;
                red[dst + x] = bgra[a + 2] * w00 + bgra[b + 2] * w01 + bgra[c + 2] * w10 + bgra[d + 2] * w11;
            }
        }
        return ratio;
    }
}
