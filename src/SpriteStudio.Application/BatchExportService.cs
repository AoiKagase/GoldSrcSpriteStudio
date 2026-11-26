using SpriteStudio.Formats;

namespace SpriteStudio.Application;

public sealed record BatchExportProgress(int Completed, int Total);
public sealed record BatchExportItem(string SourcePath, string OutputDirectory, bool Success, string? ErrorCode);
public sealed record BatchExportResult(IReadOnlyList<BatchExportItem> Items, bool Canceled);

public sealed class BatchExportService
{
    private readonly SpriteService sprites = new();
    private readonly SpriteSheetService sheetService = new();

    public Task<BatchExportResult> ExportAsync(IReadOnlyList<string> paths, string directory, bool sheets = false,
        IProgress<BatchExportProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.Count is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(paths));
        var sources = paths.ToArray();
        return Task.Run(async () =>
        {
            var items = new List<BatchExportItem>(sources.Length);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var root = Path.GetFullPath(directory);
                using (var staging = new StagedExportDirectory(root))
                    staging.Commit(cancellationToken);

                for (var i = 0; i < sources.Length; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var source = sources[i];
                    var destination = Path.Combine(root, FormattableString.Invariant($"item{i + 1:D5}"));
                    try
                    {
                        var sprite = await sprites.OpenAsync(source, cancellationToken).ConfigureAwait(false);
                        if (sheets)
                            await sheetService.ExportAsync(sprite, destination, cancellationToken).ConfigureAwait(false);
                        else
                        {
                            using var staging = new StagedExportDirectory(destination);
                            await sprites.ExportAllAsync(sprite, staging.PathInProgress,
                                cancellationToken: cancellationToken).ConfigureAwait(false);
                            staging.Commit(cancellationToken);
                        }
                        items.Add(new(source, destination, true, null));
                    }
                    catch (Exception error) when (error is IOException or InvalidDataException or
                        UnauthorizedAccessException or ArgumentException or NotSupportedException)
                    {
                        var code = error is SpriteFormatException format ? format.Code.ToString() : error.GetType().Name;
                        items.Add(new(source, destination, false, code));
                    }
                    progress?.Report(new(items.Count, sources.Length));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return new BatchExportResult(items.AsReadOnly(), true);
            }

            return new BatchExportResult(items.AsReadOnly(), cancellationToken.IsCancellationRequested);
        });
    }
}
