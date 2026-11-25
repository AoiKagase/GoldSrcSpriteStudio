using SpriteStudio.Core;
using SpriteStudio.Imaging;
using SpriteStudio.Formats;

namespace SpriteStudio.Application;

public sealed record OpenedSprite(string SourcePath, SpriteDocument Document, string? SourceHash = null);

public sealed class SpriteService
{
    public Task<OpenedSprite> OpenAsync(string path, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fullPath = Path.GetFullPath(path);
            using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var document = SprDecoder.Read(stream, cancellationToken: cancellationToken);
        stream.Position = 0;
        return new OpenedSprite(fullPath, document, SpriteSaveService.Fingerprint(stream, cancellationToken));
        }, cancellationToken);

    public Task ExportAsync(OpenedSprite sprite, int frameIndex, string path, RenderSettings? settings = null, bool overwrite = false, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            var frames = sprite.Document.Flatten();
            if ((uint)frameIndex >= (uint)frames.Length) throw new ArgumentOutOfRangeException(nameof(frameIndex));
            ExportCore(sprite, frames[frameIndex].Frame, path, settings, overwrite, cancellationToken);
        }, cancellationToken);

    public Task<IReadOnlyList<string>> ExportAllAsync(OpenedSprite sprite, string directory, RenderSettings? settings = null, bool overwrite = false, CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<string>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var frames = sprite.Document.Flatten();
            var paths = Enumerable.Range(0, frames.Length).Select(i => Path.Combine(Path.GetFullPath(directory), $"frame{i:D4}.png")).ToArray();
            foreach (var path in paths) ValidateTarget(sprite, path, overwrite);
            Directory.CreateDirectory(directory);
            for (var i = 0; i < frames.Length; i++)
                ExportCore(sprite, frames[i].Frame, paths[i], settings, overwrite, cancellationToken);
            return paths;
        }, cancellationToken);

    private static void ValidateTarget(OpenedSprite sprite, string path, bool overwrite)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (sprite.SourcePath.Length != 0 && string.Equals(ResolvePath(path), ResolvePath(sprite.SourcePath), comparison))
            throw new IOException("Cannot export over the source sprite.");
        if (Directory.Exists(path)) throw new IOException("Output path is a directory.");
        if (!overwrite && File.Exists(path)) throw new IOException($"Output already exists: {path}");
        if (overwrite && File.Exists(path))
        {
            using var existing = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Span<byte> signature = stackalloc byte[8];
            var count = existing.ReadAtLeast(signature, signature.Length, throwOnEndOfStream: false);
            if (count != 8 || !signature.SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
                throw new IOException("Only existing PNG images may be replaced. Sprite or other file data is protected.");
        }
    }

    private static string ResolvePath(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var root = Path.GetPathRoot(fullPath)!;
        var resolved = root;
        foreach (var part in fullPath[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(resolved, part);
            FileSystemInfo info = Directory.Exists(candidate) ? new DirectoryInfo(candidate) : new FileInfo(candidate);
            resolved = info.Exists ? info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? candidate : candidate;
        }
        return resolved;
    }

    private static void ExportCore(OpenedSprite sprite, SpriteFrame frame, string path, RenderSettings? settings, bool overwrite, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = Path.GetFullPath(path);
        ValidateTarget(sprite, fullPath, overwrite);
        var image = SpriteRenderer.Render(sprite.Document, frame, settings, cancellationToken);
        var temporary = Path.Combine(Path.GetDirectoryName(fullPath)!, $".spritestudio-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                PngEncoder.Write(output, image, cancellationToken);
                output.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            // Same-directory rename is the commit point. A failed encode never touches the destination.
            File.Move(temporary, fullPath, overwrite);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
