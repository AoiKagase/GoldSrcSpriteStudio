using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using SpriteStudio.Imaging;

var inputDirectory = Path.GetFullPath(args[0]);
var outputDirectory = Path.GetFullPath(args[1]);
Directory.CreateDirectory(outputDirectory);
var service = new SpriteService();
var records = new List<object>();
var failures = new List<object>();
var exported = new HashSet<SpriteTextureFormat>();
var frameCount = 0;
var groupCount = 0;
var pixels = 0L;
var files = Directory.GetFiles(inputDirectory, "*.spr", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint });
foreach (var path in files.Order(StringComparer.OrdinalIgnoreCase))
{
    var sample = records.Count + failures.Count + 1;
    var before = Hash(path);
    try
    {
        var stopwatch = Stopwatch.StartNew();
        var sprite = await service.OpenAsync(path);
        stopwatch.Stop();
        var doc = sprite.Document;
        var frames = doc.Flatten();
        foreach (var frame in frames)
        {
            foreach (var settings in new[] { new RenderSettings(), new(BackgroundKind.Solid, new(0, 0, 0)), new(BackgroundKind.Solid, new(255, 255, 255)), new(BackgroundKind.Checker) })
                _ = SpriteRenderer.Render(doc, frame.Frame, settings);
            pixels += frame.Frame.Pixels.Length;
        }
        frameCount += frames.Length;
        groupCount += doc.FrameEntries.Count(e => e is FrameGroup);
        if (exported.Add(doc.TextureFormat))
        {
            await service.ExportAsync(sprite, 0, Path.Combine(outputDirectory, $"{doc.TextureFormat}-raw.png"), overwrite: true);
            await service.ExportAsync(sprite, 0, Path.Combine(outputDirectory, $"{doc.TextureFormat}-composite.png"), new(BackgroundKind.Checker), overwrite: true);
        }
        var after = Hash(path);
        if (before != after) throw new IOException("Source hash changed.");
        records.Add(new { sample, bytes = new FileInfo(path).Length, mode = doc.TextureFormat.ToString(), entries = doc.FrameEntries.Length, frames = frames.Length,
            groups = doc.FrameEntries.Count(e => e is FrameGroup), doc.MaxWidth, doc.MaxHeight, doc.Orientation, doc.SyncType,
            openMilliseconds = stopwatch.Elapsed.TotalMilliseconds, sourceUnchanged = true });
    }
    catch (Exception ex) when (ex is IOException or ArgumentException)
    {
        failures.Add(new { sample, errorKind = ex.GetType().Name, code = (ex as SpriteFormatException)?.Code.ToString(), offset = (ex as SpriteFormatException)?.Offset, sourceUnchanged = before == Hash(path) });
    }
}
var report = new { checkedAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(9)), inputSource = "Runtime directory argument", files = files.Length,
    succeeded = records.Count, failed = failures.Count, frameCount, groupCount, totalIndexedPixels = pixels,
    previewBackgrounds = new[] { "raw", "black", "white", "checker" }, exportedModes = exported.Select(x => x.ToString()), records, failures };
await File.WriteAllTextAsync(Path.Combine(outputDirectory, "report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Real sprites: {records.Count}/{files.Length} decoded; {failures.Count} failures; {frameCount} frames, {groupCount} groups; four render variants per frame.");
foreach (var failure in failures) Console.WriteLine(JsonSerializer.Serialize(failure));
return failures.Count == 0 ? 0 : 1;

static string Hash(string path)
{
    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    return Convert.ToHexString(SHA256.HashData(stream));
}
