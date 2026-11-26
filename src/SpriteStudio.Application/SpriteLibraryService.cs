using System.Collections.Immutable;

namespace SpriteStudio.Application;

public sealed record SpriteAsset(string Path, string RelativePath, long Length, DateTime LastWriteTimeUtc);

public sealed record LibraryScanResult(ImmutableArray<SpriteAsset> Assets, int SkippedDirectories, bool LimitReached);

public sealed class SpriteLibraryService
{
    public const int AssetLimit = 50_000;

    public Task<LibraryScanResult> ScanAsync(
        string root,
        bool recursive = true,
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
        => Task.Run(() => Scan(root, recursive, progress, cancellationToken), cancellationToken);

    private static LibraryScanResult Scan(string root, bool recursive, IProgress<int>? progress, CancellationToken token)
    {
        var fullRoot = Path.GetFullPath(root);
        var assets = new List<SpriteAsset>();
        var skippedDirectories = 0;
        var directories = new Stack<DirectoryInfo>();
        var rootDirectory = new DirectoryInfo(fullRoot);
        directories.Push(rootDirectory);
        var options = new EnumerationOptions
        {
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        };

        while (directories.TryPop(out var directory))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                // Check again before enumeration in case a queued directory was replaced by a link.
                if (!ReferenceEquals(directory, rootDirectory) &&
                    (File.GetAttributes(directory.FullName) & FileAttributes.ReparsePoint) != 0)
                    continue;

                foreach (var entry in directory.EnumerateFileSystemInfos("*", options))
                {
                    token.ThrowIfCancellationRequested();
                    if (entry is DirectoryInfo child)
                    {
                        if (recursive)
                            directories.Push(child);
                        continue;
                    }

                    if (entry is not FileInfo file || !file.Extension.Equals(".spr", StringComparison.OrdinalIgnoreCase))
                        continue;

                    assets.Add(new(file.FullName, Path.GetRelativePath(fullRoot, file.FullName), file.Length, file.LastWriteTimeUtc));
                    progress?.Report(assets.Count);
                    if (assets.Count == AssetLimit)
                        return Result(limitReached: true);
                }
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException)
            {
                skippedDirectories++;
            }
        }

        return Result(limitReached: false);

        LibraryScanResult Result(bool limitReached)
        {
            token.ThrowIfCancellationRequested();
            assets.Sort(static (left, right) =>
            {
                var comparison = StringComparer.OrdinalIgnoreCase.Compare(left.RelativePath, right.RelativePath);
                return comparison != 0 ? comparison : StringComparer.Ordinal.Compare(left.RelativePath, right.RelativePath);
            });
            token.ThrowIfCancellationRequested();
            return new([.. assets], skippedDirectories, limitReached);
        }
    }
}
