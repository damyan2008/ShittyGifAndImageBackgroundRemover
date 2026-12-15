using BgRemover;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.PixelFormats;

//To Run:   dotnet run -- --tolerance 50
//          dotnet run

// Usage: BgRemover [--ai] [--tolerance N]
// Processes every image in "To Remove Back" and saves the results to "Output".
bool useAi = args.Contains("--ai");
int tolerance = 50;
int t = Array.IndexOf(args, "--tolerance");
if (t >= 0 && t + 1 < args.Length) tolerance = int.Parse(args[t + 1]);

string root = FindRootFolder();
string inputDir = Path.Combine(root, "To Remove Back");
string outputDir = Path.Combine(root, "Output");
Directory.CreateDirectory(inputDir);
Directory.CreateDirectory(outputDir);

string[] supported = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp"];
var files = Directory.GetFiles(inputDir)
    .Where(f => supported.Contains(Path.GetExtension(f).ToLowerInvariant()))
    .ToList();

if (files.Count == 0)
{
    Console.WriteLine($"No images found. Put your files in:\n  {inputDir}");
    return;
}

using var ai = useAi ? new AiMasker() : null;

foreach (var file in files)
{
    try
    {
        string saved = RemoveBackground(file, outputDir, ai, tolerance);
        Console.WriteLine($"  -> {saved}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"\n  FAILED {Path.GetFileName(file)}: {ex.Message}");
    }
}
Console.WriteLine($"\nDone. Results are in: {outputDir}");

// ---------------------------------------------------------------------------------------------

static string RemoveBackground(string input, string outputDir, AiMasker? ai, int tolerance)
{
    string ext = Path.GetExtension(input).ToLowerInvariant();
    bool isGif = ext == ".gif";

    // Keep the exact file name. Formats that can't be transparent (JPG, BMP, WEBP here) are saved as PNG.
    string outName = ext is ".gif" or ".png" ? Path.GetFileName(input) : Path.GetFileNameWithoutExtension(input) + ".png";
    string output = Path.Combine(outputDir, outName);

    using var image = Image.Load<Rgba32>(input);

    // Process every frame (a normal image just has one).
    for (int i = 0; i < image.Frames.Count; i++)
    {
        Console.Write($"\r{Path.GetFileName(input)}: frame {i + 1}/{image.Frames.Count}");

        using var frame = image.Frames.CloneFrame(i);
        float[] mask = ai != null ? ai.GetMask(frame) : ColorMasker.GetMask(frame, tolerance);

        // Only the transparency changes; the original colors stay untouched.
        image.Frames[i].ProcessPixelRows(rows =>
        {
            for (int y = 0; y < rows.Height; y++)
            {
                var row = rows.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++)
                {
                    float m = mask[y * image.Width + x];
                    if (isGif) m = m >= 0.5f ? 1 : 0; // GIF pixels are either fully visible or fully transparent
                    row[x].A = (byte)(row[x].A * m);
                    // Fully clear removed pixels. Otherwise the GIF palette step can merge
                    // "invisible white" back into solid white.
                    if (row[x].A == 0) row[x] = default;
                }
            }
        });

        // Clear each GIF frame before drawing the next, so removed areas don't show old frames.
        if (isGif) image.Frames[i].Metadata.GetGifMetadata().DisposalMethod = GifDisposalMethod.RestoreToBackground;
    }
    Console.WriteLine();

    if (isGif) image.SaveAsGif(output, new GifEncoder { ColorTableMode = GifColorTableMode.Local });
    else image.SaveAsPng(output);
    return output;
}

// Looks for the folder that contains "To Remove Back", starting from where the program is run.
// Falls back to the current folder (the folders are then created there).
static string FindRootFolder()
{
    for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir != null; dir = dir.Parent)
        if (Directory.Exists(Path.Combine(dir.FullName, "To Remove Back")))
            return dir.FullName;
    return Directory.GetCurrentDirectory();
}
