using System.Security.Cryptography;
using SpriteStudio.Core;
using SpriteStudio.Formats;

namespace SpriteStudio.Application;

/// <summary>Explicit, verified same-directory replacement. Failed preparation never touches the destination.</summary>
public sealed class SpriteSaveService
{
    public Task<OpenedSprite> SaveAsync(OpenedSprite sprite, string path, bool overwrite = false, CancellationToken cancellationToken = default)
        => Task.Run(() => Save(sprite, path, overwrite, cancellationToken), cancellationToken);

    private static OpenedSprite Save(OpenedSprite sprite, string path, bool overwrite, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        token.ThrowIfCancellationRequested();
        SprEncoder.Validate(sprite.Document);
        var requested = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(requested), ".spr", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("SPR output must use the .spr extension.", nameof(path));
        var target = ResolvePath(requested);
        if (Directory.Exists(target)) throw new IOException("Output is a directory.");
        var exists = File.Exists(target);
        string? destinationHash = null;
        if (exists)
        {
            if (!overwrite) throw new IOException("Replacing an existing file requires explicit permission.");
            using var existing = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            _ = SprDecoder.Read(existing, cancellationToken: token);
            existing.Position = 0;
            destinationHash = Fingerprint(existing, token);
            if (sprite.SourcePath.Length != 0 && SamePath(target, ResolvePath(sprite.SourcePath)) &&
                (sprite.SourceHash is null || !string.Equals(sprite.SourceHash, destinationHash, StringComparison.Ordinal)))
                throw new IOException("The source changed since it was opened. Save to a new file instead.");
        }
        else if (sprite.SourcePath.Length != 0 && SamePath(target, ResolvePath(sprite.SourcePath)))
            throw new IOException("The source no longer exists. Save to a new file instead.");

        var directory = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".spritestudio-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                SprEncoder.Write(output, sprite.Document, cancellationToken: token);
                output.Flush(flushToDisk: true);
            }
            string savedHash;
            using (var verify = new FileStream(temporary, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var decoded = SprDecoder.Read(verify, cancellationToken: token);
                if (!Equivalent(sprite.Document, decoded)) throw new IOException("Saved SPR did not match the edited document.");
                verify.Position = 0; savedHash = Fingerprint(verify, token);
            }
            token.ThrowIfCancellationRequested();
            if (!SamePath(target, ResolvePath(requested))) throw new IOException("The destination changed during save.");
            using (var guard = exists ? new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete) : null)
                if (guard is not null && !string.Equals(destinationHash, Fingerprint(guard, token), StringComparison.Ordinal))
                    throw new IOException("The destination changed during save.");
            token.ThrowIfCancellationRequested();
            // Same-directory rename is the only commit point. Never overwrite a file that appeared after preparation.
            File.Move(temporary, target, overwrite: exists);
            return new(target, sprite.Document, savedHash);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    internal static string Fingerprint(Stream stream, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        int count;
        while ((count = stream.Read(buffer, 0, buffer.Length)) != 0)
        {
            token.ThrowIfCancellationRequested(); hash.AppendData(buffer, 0, count);
        }
        token.ThrowIfCancellationRequested();
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static bool SamePath(string left, string right)
        => string.Equals(left, right, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static string ResolvePath(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full)!;
        var resolved = root;
        foreach (var part in full[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(resolved, part);
            FileSystemInfo info = Directory.Exists(candidate) ? new DirectoryInfo(candidate) : new FileInfo(candidate);
            resolved = info.Exists ? info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? candidate : candidate;
        }
        return resolved;
    }

    private static bool Equivalent(SpriteDocument left, SpriteDocument right)
    {
        bool Float(float x, float y) => BitConverter.SingleToInt32Bits(x) == BitConverter.SingleToInt32Bits(y);
        bool Frame(SpriteFrame x, SpriteFrame y) => x.OriginX == y.OriginX && x.OriginY == y.OriginY &&
            x.Width == y.Width && x.Height == y.Height && x.Pixels.AsSpan().SequenceEqual(y.Pixels.AsSpan());
        if (left.Version != right.Version || left.Orientation != right.Orientation || left.TextureFormat != right.TextureFormat ||
            left.MaxWidth != right.MaxWidth || left.MaxHeight != right.MaxHeight || left.SyncType != right.SyncType ||
            !Float(left.BoundingRadius, right.BoundingRadius) || !Float(left.BeamLength, right.BeamLength) ||
            !left.Palette.AsSpan().SequenceEqual(right.Palette.AsSpan()) || left.FrameEntries.Length != right.FrameEntries.Length) return false;
        for (var i = 0; i < left.FrameEntries.Length; i++)
        {
            if (left.FrameEntries[i] is SingleFrame a && right.FrameEntries[i] is SingleFrame b)
            { if (!Frame(a.Frame, b.Frame)) return false; }
            else if (left.FrameEntries[i] is FrameGroup g && right.FrameEntries[i] is FrameGroup h)
            {
                if (g.Frames.Length != h.Frames.Length || g.Intervals.Length != h.Intervals.Length) return false;
                for (var j = 0; j < g.Frames.Length; j++)
                    if (!Float(g.Intervals[j], h.Intervals[j]) || !Frame(g.Frames[j], h.Frames[j])) return false;
            }
            else return false;
        }
        return true;
    }
}
