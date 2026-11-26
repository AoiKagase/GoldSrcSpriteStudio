using SpriteStudio.Application;
using System.Buffers.Binary;
using SpriteStudio.Core;
using SpriteStudio.Formats;

namespace SpriteStudio.Desktop;

public sealed partial class DesktopViewModel
{
    public string DescribeBatchItem(BatchExportItem item)
    {
        if (item.Success) return Strings["BatchItemSucceeded"];
        var key = item.ErrorCode switch
        {
            nameof(UnauthorizedAccessException) => "BatchAccessDenied",
            nameof(SpriteErrorCode.UnsupportedVersion) => "BatchUnsupportedVersion",
            nameof(SpriteErrorCode.UnsupportedType) or nameof(NotSupportedException) => "BatchUnsupportedData",
            nameof(SpriteErrorCode.LimitExceeded) or nameof(ArgumentOutOfRangeException) => "BatchLimitExceeded",
            nameof(SpriteErrorCode.InvalidMagic) or nameof(SpriteErrorCode.Truncated) or nameof(SpriteErrorCode.InvalidValue) or
                nameof(SpriteErrorCode.InvalidPalette) or nameof(SpriteErrorCode.InvalidIndex) or nameof(SpriteErrorCode.TrailingData) => "BatchCorruptInput",
            nameof(InvalidDataException) => "BatchInvalidSheet",
            nameof(IOException) or nameof(FileNotFoundException) or nameof(DirectoryNotFoundException) => "BatchReadWriteFailed",
            _ => "BatchItemFailed"
        };
        return Strings[key];
    }
    public Task<bool> ImportSheetAsync(string directory, CancellationToken cancellationToken = default)
        => RunEditorAsync(async token =>
        {
            var version = ++openVersion;
            var document = await new SpriteSheetService().ImportAsync(directory, token);
            var session = await Task.Run(() => new SpriteEditSession(document, initiallySaved: false), token);
            return await AdoptNewAsync(new("", document), session, version, token);
        }, "ImportSheet", cancellationToken);

    public Task<bool> ImportQuakeAsync(string path, string palettePath, CancellationToken cancellationToken = default)
        => RunEditorAsync(async token =>
        {
            var version = ++openVersion;
            var document = await Task.Run(() => ReadQuakeDocument(path, palettePath, token), token);
            var session = await Task.Run(() => new SpriteEditSession(document, initiallySaved: false), token);
            return await AdoptNewAsync(new("", document), session, version, token);
        }, "ImportQuake", cancellationToken);

    private static SpriteDocument ReadQuakeDocument(string path, string palettePath, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var paletteInput = File.OpenRead(palettePath);
        var palette = QuakeSprDecoder.ReadPalette(paletteInput, token);
        using var input = File.OpenRead(path);
        return QuakeSprDecoder.ToGoldSrc(QuakeSprDecoder.Read(input, palette.AsSpan(), cancellationToken: token));
    }

    private static Task<bool> DetectQuakeAsync(string path, CancellationToken token)
        => Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(path);
            Span<byte> header = stackalloc byte[8];
            return stream.ReadAtLeast(header, 8, false) == 8 && header[..4].SequenceEqual("IDSP"u8) &&
                BinaryPrimitives.ReadInt32LittleEndian(header[4..]) == 1;
        }, token);

    public Task<bool> ExportSheetAsync(string directory, CancellationToken cancellationToken = default)
    {
        var sprite = CaptureExportSelection()?.Sprite;
        return sprite is null ? Task.FromResult(false) : RunEditorAsync(async token =>
        {
            await new SpriteSheetService().ExportAsync(sprite, directory, token); return true;
        }, "ExportSheet", cancellationToken);
    }

    public async Task<BatchExportResult?> BatchExportAsync(IReadOnlyList<string> paths, string directory, bool sheets,
        CancellationToken cancellationToken = default)
    {
        BatchExportResult? result = null;
        var reporting = 1;
        var progress = new Progress<BatchExportProgress>(value =>
        {
            if (!disposed && IsBusy && Volatile.Read(ref reporting) != 0) Status = Strings.Format("BatchProgress", value.Completed, value.Total);
        });
        try
        {
            await RunEditorAsync(async token =>
            {
                result = await new BatchExportService().ExportAsync(paths, directory, sheets, progress, token);
                return !result.Canceled;
            }, "BatchExport", cancellationToken);
        }
        finally { Interlocked.Exchange(ref reporting, 0); }
        if (!disposed && result is not null)
            Status = Strings.Format("BatchResult", result.Items.Count(item => item.Success), result.Items.Count(item => !item.Success), result.Canceled ? Strings["Cancelled"] : Strings["Ready"]);
        return result;
    }
}
