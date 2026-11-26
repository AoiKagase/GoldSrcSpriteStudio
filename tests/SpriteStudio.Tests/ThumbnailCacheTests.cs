using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class ThumbnailCacheTests
{
    [Fact]
    public async Task RendersFirstFrameWithoutUpscalingAndProtectsCachedPixels()
    {
        using var directory = new LibraryTestDirectory();
        var file = directory.Write("first.spr", SpriteFixture.Create(group: true));
        var cache = new ThumbnailCache();
        var result = await cache.GetAsync(Asset(file), TestContext.Current.CancellationToken);
        Assert.Equal((2, 1), (result.Width, result.Height));
        Assert.Equal(new byte[] { 0, 255, 0, 255, 255, 0, 127, 255 }, result.Pixels);
        result.Pixels[0] = 42;
        var alias = Path.Combine(directory.Path, ".", "first.spr");
        Assert.Equal(0, (await cache.GetAsync(Asset(alias), TestContext.Current.CancellationToken)).Pixels[0]);
        Assert.Equal(1, cache.Count);
    }

    [Fact]
    public async Task ScalesToFitAndDoesNotRetainAnOversizedEntry()
    {
        using var directory = new LibraryTestDirectory();
        const int sizeOffset = 42 + 256 * 3 + 4;
        var bytes = new byte[sizeOffset + 16 + 256 * 64];
        SpriteFixture.Create().CopyTo(bytes, 0);
        bytes = SpriteFixture.WithInt(bytes, 20, 256);
        bytes = SpriteFixture.WithInt(bytes, 24, 64);
        bytes = SpriteFixture.WithInt(bytes, sizeOffset + 8, 256);
        bytes = SpriteFixture.WithInt(bytes, sizeOffset + 12, 64);
        var cache = new ThumbnailCache(maxBytes: 1024);

        var result = await cache.GetAsync(Asset(directory.Write("wide.spr", bytes)), TestContext.Current.CancellationToken);
        Assert.Equal((128, 32), (result.Width, result.Height));
        Assert.Equal((0, 0L), (cache.Count, cache.RetainedBytes));
    }

    [Theory]
    [InlineData(16L, 512)]
    [InlineData(1024L, 2)]
    public async Task EvictsLeastRecentlyUsedEntryAndClearsRetention(long byteLimit, int entryLimit)
    {
        using var directory = new LibraryTestDirectory();
        var first = Asset(directory.Write("a.spr", SpriteFixture.Create()));
        var second = Asset(directory.Write("b.spr", SpriteFixture.Create()));
        var third = Asset(directory.Write("c.spr", SpriteFixture.Create()));
        var cache = new ThumbnailCache(byteLimit, entryLimit);
        await cache.GetAsync(first, TestContext.Current.CancellationToken);
        await cache.GetAsync(second, TestContext.Current.CancellationToken);
        await cache.GetAsync(first, TestContext.Current.CancellationToken);
        await cache.GetAsync(third, TestContext.Current.CancellationToken);

        // A simple change to the content with the same size and timestamp exposes cache hits.
        ReplaceWithoutChangingStamp(first);
        ReplaceWithoutChangingStamp(second);
        Assert.Equal(0, (await cache.GetAsync(first, TestContext.Current.CancellationToken)).Pixels[0]);
        Assert.Equal(1, (await cache.GetAsync(second, TestContext.Current.CancellationToken)).Pixels[0]);
        Assert.Equal((2, 16L), (cache.Count, cache.RetainedBytes));
        cache.Clear();
        Assert.Equal((0, 0L), (cache.Count, cache.RetainedBytes));
    }

    [Fact]
    public async Task RefreshesFromDiskWhenAssetTimestampChangesAndRemovesInvalidEntries()
    {
        using var directory = new LibraryTestDirectory();
        var file = directory.Write("sprite.spr", SpriteFixture.Create());
        var asset = Asset(file);
        var cache = new ThumbnailCache();
        await cache.GetAsync(asset, TestContext.Current.CancellationToken);
        var changed = SpriteFixture.Create();
        changed[^2] = 1;
        File.WriteAllBytes(file, changed);
        File.SetLastWriteTimeUtc(file, asset.LastWriteTimeUtc.AddMinutes(1));
        Assert.Equal(1, (await cache.GetAsync(asset, TestContext.Current.CancellationToken)).Pixels[0]);
        Assert.Equal((1, 8L), (cache.Count, cache.RetainedBytes));

        File.WriteAllBytes(file, [1]);
        await Assert.ThrowsAsync<SpriteFormatException>(() => cache.GetAsync(asset, TestContext.Current.CancellationToken));
        Assert.Equal((0, 0L), (cache.Count, cache.RetainedBytes));
    }

    [Fact]
    public async Task RejectsCancelledRequestsWithoutRetainingThumbnails()
    {
        using var directory = new LibraryTestDirectory();
        var cache = new ThumbnailCache();
        var asset = Asset(directory.Write("sprite.spr", SpriteFixture.Create(SpriteTextureFormat.Normal)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cache.GetAsync(asset, new CancellationToken(true)));
        Assert.Equal(0, cache.Count);
    }

    private static SpriteAsset Asset(string path)
    {
        var info = new FileInfo(path);
        return new(path, info.Name, info.Length, info.LastWriteTimeUtc);
    }

    private static void ReplaceWithoutChangingStamp(SpriteAsset asset)
    {
        var content = SpriteFixture.Create();
        content[^2] = 1;
        File.WriteAllBytes(asset.Path, content);
        File.SetLastWriteTimeUtc(asset.Path, asset.LastWriteTimeUtc);
    }
}
