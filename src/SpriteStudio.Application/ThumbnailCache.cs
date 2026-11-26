using System.Collections.Immutable;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using SpriteStudio.Imaging;

namespace SpriteStudio.Application;

public sealed class ThumbnailCache
{
    private const int MaxThumbnailSide = 128;
    private readonly long maxBytes;
    private readonly int maxEntries;
    private readonly object gate = new();
    private readonly SemaphoreSlim decoderSlot = new(1, 1);
    private readonly Dictionary<string, LinkedListNode<Entry>> entries = new(
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private readonly LinkedList<Entry> recency = new();
    private long retainedBytes;
    private long generation;

    public ThumbnailCache(long maxBytes = 64 * 1024 * 1024, int maxEntries = 512)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(maxEntries);
        this.maxBytes = maxBytes;
        this.maxEntries = maxEntries;
    }

    public int Count
    {
        get { lock (gate) return entries.Count; }
    }

    public long RetainedBytes
    {
        get { lock (gate) return retainedBytes; }
    }

    public async Task<RgbaImage> GetAsync(SpriteAsset asset, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(asset);
        long requestGeneration;
        lock (gate)
            requestGeneration = generation;

        await decoderSlot.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(
                () => Get(Path.GetFullPath(asset.Path), requestGeneration, cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            decoderSlot.Release();
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            generation++;
            entries.Clear();
            recency.Clear();
            retainedBytes = 0;
        }
    }

    private RgbaImage Get(string path, long requestGeneration, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        FileStamp stamp;
        try
        {
            stamp = ReadStamp(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            lock (gate)
            {
                if (entries.TryGetValue(path, out var stale))
                    Remove(stale);
            }
            throw;
        }

        lock (gate)
        {
            if (entries.TryGetValue(path, out var node))
            {
                if (node.Value.Stamp == stamp)
                {
                    token.ThrowIfCancellationRequested();
                    recency.Remove(node);
                    recency.AddFirst(node);
                    return Copy(node.Value.Image);
                }
                Remove(node);
            }
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length != stamp.Length)
            throw new IOException("Sprite changed while creating its thumbnail.");

        var document = SprDecoder.Read(stream, cancellationToken: token);
        var firstFrame = document.FrameEntries[0] switch
        {
            SingleFrame single => single.Frame,
            FrameGroup group => group.Frames[0],
            _ => throw new InvalidDataException("Sprite has an unsupported frame entry.")
        };
        var image = SpriteRenderer.Render(document, Scale(firstFrame, token), cancellationToken: token);
        if (ReadStamp(path) != stamp)
            throw new IOException("Sprite changed while creating its thumbnail.");

        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            if (requestGeneration != generation || maxEntries == 0 || image.Pixels.Length > maxBytes)
                return image;

            while (entries.Count >= maxEntries || retainedBytes > maxBytes - image.Pixels.Length)
                Remove(recency.Last!);

            entries.Add(path, recency.AddFirst(new Entry(path, stamp, image)));
            retainedBytes += image.Pixels.Length;
            return Copy(image);
        }
    }

    private void Remove(LinkedListNode<Entry> node)
    {
        entries.Remove(node.Value.Path);
        recency.Remove(node);
        retainedBytes -= node.Value.Image.Pixels.Length;
    }

    // The cache owns its pixel arrays. A caller can modify its returned array independently.
    private static RgbaImage Copy(RgbaImage image) => image with { Pixels = (byte[])image.Pixels.Clone() };

    private static FileStamp ReadStamp(string path)
    {
        var file = new FileInfo(path);
        return new(file.Length, file.LastWriteTimeUtc);
    }

    private static SpriteFrame Scale(SpriteFrame frame, CancellationToken token)
    {
        var longest = Math.Max(frame.Width, frame.Height);
        if (longest <= MaxThumbnailSide)
            return frame;

        var width = Math.Max(1, (int)Math.Round((double)frame.Width * MaxThumbnailSide / longest));
        var height = Math.Max(1, (int)Math.Round((double)frame.Height * MaxThumbnailSide / longest));
        var pixels = ImmutableArray.CreateBuilder<byte>(width * height);
        for (var y = 0; y < height; y++)
        {
            token.ThrowIfCancellationRequested();
            var sourceRow = ((2 * y + 1) * frame.Height / (2 * height)) * frame.Width;
            for (var x = 0; x < width; x++)
            {
                var sourceColumn = (2 * x + 1) * frame.Width / (2 * width);
                pixels.Add(frame.Pixels[sourceRow + sourceColumn]);
            }
        }
        return frame with { Width = width, Height = height, Pixels = pixels.MoveToImmutable() };
    }

    private readonly record struct FileStamp(long Length, DateTime LastWriteTimeUtc);
    private sealed record Entry(string Path, FileStamp Stamp, RgbaImage Image);
}
