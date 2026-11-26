using System.Globalization;
using System.Text.Json;
using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using SpriteStudio.Imaging;

namespace SpriteStudio.Cli;

public static partial class CliRunner
{
    private const string Help = """
        SpriteStudio — GoldSrc SPR v2 viewer tools
        info INPUT [--json]
        validate INPUT [--json]
        export INPUT --frame N --output FILE [--overwrite]
        export INPUT --all --output-dir DIR [--overwrite]
          [--mode raw|composite] [--background #RRGGBB|black|white|checker]
        sheet-export INPUT --output-dir NEW_DIR
        sheet-import DIR --output NEW_SPR
        batch-export INPUT_DIR --output-dir NEW_DIR [--sheets] [--recursive] [--json]
        convert-quake INPUT --palette RGB_PALETTE --output NEW_SPR
        formats
        Frames are zero-based, entries then group children in file order.
        Raw additive PNG preserves RGB, not additive blending. Composite bakes in its background.
        """;

    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
    {
        try
        {
            if (args.Length > 0 && args[0] is "sheet-export" or "sheet-import" or "batch-export" or "convert-quake" or "formats")
                return await RunLibraryAsync(args, output, cancellationToken);
            if (args.Length > 0 && args[0] == "validate")
                return await ValidateAsync(args, output, error, cancellationToken);
            if (args.Length == 1 && args[0] is "--help" or "-h") { await output.WriteLineAsync(Help); return 0; }
            if (args.Length < 2 || args[0] is not ("info" or "export")) throw new UsageException("Specify info/export and an input file.");
            var info = args[0] == "info";
            var options = ParseOptions(args[2..], info);
            RenderSettings? render = null;
            var frameIndex = -1;
            if (!info)
            {
                var all = options.ContainsKey("--all");
                if (all)
                {
                    if (options.ContainsKey("--frame") || options.ContainsKey("--output") || !options.ContainsKey("--output-dir"))
                        throw new UsageException("Use --all with --output-dir only.");
                }
                else if (!options.TryGetValue("--frame", out var frame) ||
                         !int.TryParse(frame, NumberStyles.None, CultureInfo.InvariantCulture, out frameIndex) || frameIndex < 0 ||
                         !options.ContainsKey("--output") || options.ContainsKey("--output-dir"))
                    throw new UsageException("Use --frame N --output FILE, or --all --output-dir DIR.");
                var mode = options.GetValueOrDefault("--mode") ?? "raw";
                if (mode is not ("raw" or "composite")) throw new UsageException("Mode must be raw or composite.");
                if (mode == "raw" && options.ContainsKey("--background")) throw new UsageException("Background requires --mode composite.");
                render = mode == "composite" ? ParseBackground(options.GetValueOrDefault("--background") ?? "black") : new();
            }
            var service = new SpriteService();
            var sprite = await service.OpenAsync(args[1], cancellationToken);
            var doc = sprite.Document;
            var frames = doc.Flatten();
            if (info)
            {
                if (options.ContainsKey("--json"))
                {
                    var metadata = new
                    {
                        version = doc.Version, orientation = doc.Orientation.ToString(), textureFormat = doc.TextureFormat.ToString(),
                        boundingRadius = doc.BoundingRadius, maxWidth = doc.MaxWidth, maxHeight = doc.MaxHeight,
                        beamLength = doc.BeamLength, syncType = doc.SyncType.ToString(), paletteCount = doc.Palette.Length,
                        entryCount = doc.FrameEntries.Length, singleFramesPerSecond = 10,
                        groups = doc.FrameEntries.Select((entry, index) => new { entry, index }).Where(x => x.entry is FrameGroup)
                            .Select(x => new { entryIndex = x.index, intervals = ((FrameGroup)x.entry).Intervals }),
                        frames = frames.Select(f => new { index = f.Index, entryIndex = f.EntryIndex, groupIndex = f.GroupIndex,
                            originX = f.Frame.OriginX, originY = f.Frame.OriginY, width = f.Frame.Width, height = f.Frame.Height,
                            viewerDurationSeconds = f.DurationSeconds })
                    };
                    await output.WriteLineAsync(JsonSerializer.Serialize(metadata));
                }
                else
                {
                    await output.WriteLineAsync($"SPR v{doc.Version} | {doc.TextureFormat} | {doc.Orientation} | {doc.MaxWidth} × {doc.MaxHeight}");
                    await output.WriteLineAsync($"Entries: {doc.FrameEntries.Length}; flattened frames: {frames.Length}; palette: {doc.Palette.Length}; sync: {doc.SyncType}");
                    foreach (var f in frames)
                        await output.WriteLineAsync($"[{f.Index}] entry {f.EntryIndex}, child {f.GroupIndex?.ToString(CultureInfo.InvariantCulture) ?? "single"}: {f.Frame.Width}x{f.Frame.Height}, origin ({f.Frame.OriginX},{f.Frame.OriginY}), viewer duration {f.DurationSeconds.ToString("G", CultureInfo.InvariantCulture)}s");
                }
            }
            else
            {
                var overwrite = options.ContainsKey("--overwrite");
                if (options.ContainsKey("--all"))
                {
                    var paths = await service.ExportAllAsync(sprite, options["--output-dir"]!, render, overwrite, cancellationToken);
                    await output.WriteLineAsync($"Exported {paths.Count} PNG frames.");
                }
                else
                {
                    if (frameIndex >= frames.Length) throw new UsageException($"Frame must be in 0..{frames.Length - 1}.");
                    await service.ExportAsync(sprite, frameIndex, options["--output"]!, render, overwrite, cancellationToken);
                    await output.WriteLineAsync($"Exported frame {frameIndex}.");
                }
            }
            return 0;
        }
        catch (UsageException ex) { await error.WriteLineAsync(ex.Message + Environment.NewLine + Help); return 2; }
        catch (OperationCanceledException) { await error.WriteLineAsync("Cancelled."); return 1; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        { await error.WriteLineAsync(ex.Message); return 1; }
    }

    private static async Task<int> ValidateAsync(string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (args.Length is < 2 or > 3 || string.IsNullOrWhiteSpace(args[1]) ||
            args[1].StartsWith("--", StringComparison.Ordinal) || (args.Length == 3 && args[2] != "--json"))
            throw new UsageException("Use validate INPUT [--json].");
        try
        {
            var sprite = await new SpriteService().OpenAsync(args[1], cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var document = sprite.Document;
            SprEncoder.Validate(document);
            cancellationToken.ThrowIfCancellationRequested();
            var frames = document.Flatten();
            var groupCount = document.FrameEntries.Count(entry => entry is FrameGroup);
            var totalPixels = frames.Sum(frame => (long)frame.Frame.Width * frame.Frame.Height);
            if (args.Length == 3)
            {
                var result = new
                {
                    structuralValid = true,
                    version = document.Version,
                    entryCount = document.FrameEntries.Length,
                    frameCount = frames.Length,
                    groupCount,
                    paletteCount = document.Palette.Length,
                    totalPixels,
                    warnings = Array.Empty<string>()
                };
                cancellationToken.ThrowIfCancellationRequested();
                await output.WriteLineAsync(JsonSerializer.Serialize(result));
            }
            else
            {
                cancellationToken.ThrowIfCancellationRequested();
                await output.WriteLineAsync(FormattableString.Invariant($"Structurally valid SPR v{document.Version}. Entries: {document.FrameEntries.Length}; frames: {frames.Length}; groups: {groupCount}; palette: {document.Palette.Length}; pixels: {totalPixels}."));
            }
            return 0;
        }
        catch (SpriteFormatException ex)
        {
            await error.WriteLineAsync(ex.Message);
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            await error.WriteLineAsync("Unable to read input sprite.");
            return 1;
        }
    }

    private static Dictionary<string, string?> ParseOptions(string[] args, bool info)
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            var option = args[i];
            var flag = option is "--json" or "--all" or "--overwrite";
            var allowed = info ? option == "--json" : option is "--all" or "--overwrite" or "--frame" or "--output" or "--output-dir" or "--mode" or "--background";
            if (!allowed || result.ContainsKey(option)) throw new UsageException($"Unknown or duplicate option: {option}");
            string? value = null;
            if (!flag)
            {
                if (++i >= args.Length || string.IsNullOrWhiteSpace(args[i]) || args[i].StartsWith("--", StringComparison.Ordinal))
                    throw new UsageException($"Missing value for {option}.");
                value = args[i];
            }
            result.Add(option, value);
        }
        return result;
    }

    private static RenderSettings ParseBackground(string value)
    {
        if (value == "checker") return new(BackgroundKind.Checker);
        if (value == "black") return new(BackgroundKind.Solid, new(0, 0, 0));
        if (value == "white") return new(BackgroundKind.Solid, new(255, 255, 255));
        if (value.Length != 7 || value[0] != '#' || !uint.TryParse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            throw new UsageException("Background must be #RRGGBB, black, white, or checker.");
        return new(BackgroundKind.Solid, new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    }

    private sealed class UsageException(string message) : Exception(message);
}
