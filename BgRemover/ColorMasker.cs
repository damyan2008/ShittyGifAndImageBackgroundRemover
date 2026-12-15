using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace BgRemover;

/// <summary>
/// No-AI background removal: takes the background color from the top-left corner and
/// erases every pixel of a similar color that is connected to the image edges.
/// Works well for solid/flat backgrounds (logos, stickers, most simple GIFs).
/// </summary>
public static class ColorMasker
{
    /// <summary>Returns one value per pixel: 0 = background, 1 = foreground.</summary>
    public static float[] GetMask(Image<Rgba32> image, int tolerance)
    {
        int w = image.Width, h = image.Height;
        var pixels = new Rgba32[w * h];
        image.CopyPixelDataTo(pixels);

        Rgba32 bg = pixels[0];
        bool IsBackground(Rgba32 p) =>
            p.A == 0 ||
            Math.Abs(p.R - bg.R) <= tolerance && Math.Abs(p.G - bg.G) <= tolerance && Math.Abs(p.B - bg.B) <= tolerance;

        var mask = new float[w * h];
        Array.Fill(mask, 1f);

        // Flood fill starting from every edge pixel.
        var todo = new Stack<int>();
        for (int x = 0; x < w; x++) { todo.Push(x); todo.Push((h - 1) * w + x); }
        for (int y = 0; y < h; y++) { todo.Push(y * w); todo.Push(y * w + w - 1); }

        while (todo.Count > 0)
        {
            int i = todo.Pop();
            if (mask[i] == 0f || !IsBackground(pixels[i])) continue;
            mask[i] = 0f;

            int x = i % w, y = i / w;
            if (x > 0) todo.Push(i - 1);
            if (x < w - 1) todo.Push(i + 1);
            if (y > 0) todo.Push(i - w);
            if (y < h - 1) todo.Push(i + w);
        }
        return mask;
    }
}
