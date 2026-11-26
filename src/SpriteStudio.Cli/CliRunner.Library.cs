using System.Text.Json;
using SpriteStudio.Application;
using SpriteStudio.Formats;

namespace SpriteStudio.Cli;

public static partial class CliRunner
{
    private static async Task<int> RunLibraryAsync(string[] args, TextWriter output, CancellationToken token)
    {
        if (args[0] == "formats")
        {
            if (args.Length != 1) throw new UsageException("Use formats without options.");
            await output.WriteLineAsync("Input: GoldSrc SPR v2; Quake SPR v1 with external 768-byte RGB palette; static PNG/BMP/GIF/WebP; PNG + JSON sheet schema 1.");
            await output.WriteLineAsync("Output: GoldSrc SPR v2; PNG; PNG + JSON sheet. Animated GIF/APNG/WebP and TGA are unsupported.");
            return 0;
        }
        if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]) || args[1].StartsWith("--", StringComparison.Ordinal))
            throw new UsageException("Specify an input and output destination.");
        var options = ParseLibraryOptions(args[2..], args[0]);
        string Require(string name) => options.TryGetValue(name, out var value) && value is not null
            ? value : throw new UsageException($"Missing {name}.");
        switch (args[0])
        {
            case "sheet-export":
            {
                var target = Require("--output-dir");
                var opened = await new SpriteService().OpenAsync(args[1], token);
                await new SpriteSheetService().ExportAsync(opened, target, token);
                await output.WriteLineAsync("Exported sheet.png and sheet.json."); return 0;
            }
            case "sheet-import":
            {
                var target = Require("--output");
                var doc = await new SpriteSheetService().ImportAsync(args[1], token);
                await new SpriteSaveService().SaveAsync(new("", doc), target, cancellationToken: token);
                await output.WriteLineAsync("Imported sheet into a new SPR v2."); return 0;
            }
            case "convert-quake":
            {
                var palettePath = Require("--palette"); var target = Require("--output");
                var doc = await Task.Run(() =>
                {
                    using var paletteInput = File.OpenRead(palettePath);
                    var palette = QuakeSprDecoder.ReadPalette(paletteInput, token);
                    using var input = File.OpenRead(args[1]);
                    return QuakeSprDecoder.ToGoldSrc(QuakeSprDecoder.Read(input, palette.AsSpan(), cancellationToken: token));
                }, token);
                await new SpriteSaveService().SaveAsync(new(args[1], doc), target, cancellationToken: token);
                await output.WriteLineAsync("Converted Quake v1 to a new GoldSrc v2. Quake lighting/fullbright rendering is not preserved."); return 0;
            }
            case "batch-export":
            {
                var target = Require("--output-dir");
                var scan = await new SpriteLibraryService().ScanAsync(args[1], options.ContainsKey("--recursive"), cancellationToken: token);
                if (scan.LimitReached || scan.Assets.Length > 4096) throw new ArgumentException("Batch limit exceeded. Choose a smaller input folder.");
                if (scan.Assets.Length == 0) throw new ArgumentException("No readable sprites found.");
                var result = await new BatchExportService().ExportAsync(scan.Assets.Select(asset => asset.Path).ToArray(), target,
                    options.ContainsKey("--sheets"), cancellationToken: token);
                var succeeded = result.Items.Count(item => item.Success);
                var failed = result.Items.Count - succeeded;
                if (options.ContainsKey("--json"))
                    await output.WriteLineAsync(JsonSerializer.Serialize(new { succeeded, failed, canceled = result.Canceled,
                        skippedDirectories = scan.SkippedDirectories,
                        items = result.Items.Select((item, index) => new { index, success = item.Success, errorCode = item.ErrorCode }) }));
                else await output.WriteLineAsync($"Succeeded: {succeeded}; failed: {failed}; canceled: {result.Canceled}; unreadable locations: {scan.SkippedDirectories}.");
                return failed == 0 && !result.Canceled && scan.SkippedDirectories == 0 ? 0 : 1;
            }
            default: throw new UsageException("Unknown library command.");
        }
    }

    private static Dictionary<string, string?> ParseLibraryOptions(string[] args, string command)
    {
        string[] allowed = command switch
        {
            "sheet-export" => ["--output-dir"], "sheet-import" => ["--output"],
            "convert-quake" => ["--palette", "--output"],
            "batch-export" => ["--output-dir", "--sheets", "--recursive", "--json"], _ => []
        };
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (var i = 0; i < args.Length; i++)
        {
            var name = args[i];
            if (!allowed.Contains(name, StringComparer.Ordinal) || result.ContainsKey(name)) throw new UsageException("Unknown or duplicate option.");
            string? value = null;
            if (name is not ("--sheets" or "--recursive" or "--json"))
            {
                if (++i >= args.Length || string.IsNullOrWhiteSpace(args[i]) || args[i].StartsWith("--", StringComparison.Ordinal))
                    throw new UsageException("Missing option value.");
                value = args[i];
            }
            result.Add(name, value);
        }
        return result;
    }
}
