namespace SpriteStudio.Application;

internal sealed class StagedExportDirectory : IDisposable
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private readonly string parent;
    private bool committed;

    public StagedExportDirectory(string destination)
    {
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        var requestedParent = Path.GetDirectoryName(fullPath)
            ?? throw new IOException("An export directory must have a parent.");
        parent = ResolveDirectory(requestedParent);
        Destination = Path.Combine(parent, Path.GetFileName(fullPath));
        RequireAbsent(Destination);
        PathInProgress = Path.Combine(parent, $".spritestudio-{Guid.NewGuid():N}.tmp");
        RequireAbsent(PathInProgress);
        Directory.CreateDirectory(PathInProgress);
    }

    private string Destination { get; }
    public string PathInProgress { get; }

    public void Commit(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsOwnedDirectory()) throw new IOException("The staging directory changed.");
        RequireAbsent(Destination);
        cancellationToken.ThrowIfCancellationRequested();
        Directory.Move(PathInProgress, Destination);
        committed = true;
    }

    public void Dispose()
    {
        if (!committed && IsOwnedDirectory())
            Directory.Delete(PathInProgress, recursive: true);
    }

    private bool IsOwnedDirectory() =>
        string.Equals(Path.GetDirectoryName(Path.GetFullPath(PathInProgress)), parent, PathComparison) &&
        string.Equals(TryResolveDirectory(parent), parent, PathComparison) &&
        (TryAttributes(PathInProgress) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory;

    private static string? TryResolveDirectory(string path)
    {
        try { return ResolveDirectory(path); }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static string ResolveDirectory(string path)
    {
        var root = Path.GetPathRoot(path)!;
        var resolved = root;
        foreach (var component in path[root.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            var entry = new DirectoryInfo(Path.Combine(resolved, component));
            if (!entry.Exists) throw new DirectoryNotFoundException("The export parent directory must exist.");
            resolved = entry.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? entry.FullName;
        }
        return Path.TrimEndingDirectorySeparator(resolved);
    }

    private static void RequireAbsent(string path)
    {
        if (TryAttributes(path) is not null)
            throw new IOException("The export destination already exists.");
    }

    private static FileAttributes? TryAttributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }
}
