using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace BgRemover;

/// <summary>
/// Finds the foreground using the free, open-source ISNet model (Apache 2.0), run locally.
/// The model is downloaded once (~170 MB) and cached.
/// </summary>
public sealed class AiMasker : IDisposable
{
    private const string ModelUrl = "https://github.com/danielgatis/rembg/releases/download/v0.0.0/isnet-general-use.onnx";
    private const int Size = 1024; // the model works on 1024x1024 images

    private readonly InferenceSession _session;

    public AiMasker()
    {
        _session = new InferenceSession(GetModelPath());
    }

    /// <summary>Returns one value per pixel: 0 = background, 1 = foreground.</summary>
    public float[] GetMask(Image<Rgba32> image)
    {
        // 1. Shrink to the model's input size and convert to numbers.
        using var small = image.Clone(c => c.Resize(Size, Size));
        var input = new DenseTensor<float>([1, 3, Size, Size]);
        small.ProcessPixelRows(rows =>
        {
            for (int y = 0; y < Size; y++)
            {
                var row = rows.GetRowSpan(y);
                for (int x = 0; x < Size; x++)
                {
                    input[0, 0, y, x] = row[x].R / 255f - 0.5f;
                    input[0, 1, y, x] = row[x].G / 255f - 0.5f;
                    input[0, 2, y, x] = row[x].B / 255f - 0.5f;
                }
            }
        });

        // 2. Run the model.
        string inputName = _session.InputMetadata.Keys.First();
        using var results = _session.Run([NamedOnnxValue.CreateFromTensor(inputName, input)]);
        var output = results.First().AsTensor<float>();

        // 3. Turn the output into a grayscale mask, stretched to 0..1.
        float min = output.Min(), max = output.Max(), range = Math.Max(max - min, 1e-6f);
        using var mask = new Image<L8>(Size, Size);
        mask.ProcessPixelRows(rows =>
        {
            for (int y = 0; y < Size; y++)
            {
                var row = rows.GetRowSpan(y);
                for (int x = 0; x < Size; x++)
                    row[x] = new L8((byte)((output[0, 0, y, x] - min) / range * 255));
            }
        });

        // 4. Scale the mask back up to the original image size.
        mask.Mutate(c => c.Resize(image.Width, image.Height));
        var result = new float[image.Width * image.Height];
        mask.ProcessPixelRows(rows =>
        {
            for (int y = 0; y < rows.Height; y++)
            {
                var row = rows.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++)
                    result[y * image.Width + x] = row[x].PackedValue / 255f;
            }
        });
        return result;
    }

    private static string GetModelPath()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BgRemover");
        string path = Path.Combine(dir, "isnet.onnx");
        if (File.Exists(path)) return path;

        Directory.CreateDirectory(dir);
        Console.WriteLine("Downloading AI model (one-time, ~170 MB)...");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        using (var download = http.GetStreamAsync(ModelUrl).Result)
        using (var file = File.Create(path + ".part"))
            download.CopyTo(file);
        File.Move(path + ".part", path);
        return path;
    }

    public void Dispose() => _session.Dispose();
}
