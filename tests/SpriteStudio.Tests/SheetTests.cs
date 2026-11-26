using System.Collections.Immutable;
using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using SpriteStudio.Imaging;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class SheetTests
{
    [Theory]
    [InlineData(SpriteTextureFormat.Normal)]
    [InlineData(SpriteTextureFormat.Additive)]
    [InlineData(SpriteTextureFormat.IndexAlpha)]
    [InlineData(SpriteTextureFormat.AlphaTest)]
    public async Task RoundTripsMetadataAndRenderedPixels(SpriteTextureFormat mode)
    {
        var token = TestContext.Current.CancellationToken;
        using var workspace = new ExportTestDirectory();
        using var fixture = new MemoryStream(SpriteFixture.Create(mode, group: true));
        var original = SprDecoder.Read(fixture, cancellationToken: token);
        var directory = Path.Combine(workspace.Path, "sheet");
        var service = new SpriteSheetService();
        await service.ExportAsync(new("private-source.spr", original), directory, token);
        var json = await File.ReadAllTextAsync(Path.Combine(directory, "sheet.json"), token);
        Assert.DoesNotContain("private-source.spr", json);
        var recovered = await service.ImportAsync(directory, token);
        Assert.Equal(original with { FrameEntries = recovered.FrameEntries, Palette = recovered.Palette }, recovered);
        Assert.Equal(original.Palette.ToArray(), recovered.Palette.ToArray());
        Assert.Equal(((FrameGroup)original.FrameEntries[1]).Intervals.ToArray(),
            ((FrameGroup)recovered.FrameEntries[1]).Intervals.ToArray());
        var before = original.Flatten();
        var after = recovered.Flatten();
        Assert.Equal(before.Length, after.Length);
        for (var i = 0; i < before.Length; i++)
        {
            Assert.Equal(before[i].Frame with { Pixels = after[i].Frame.Pixels }, after[i].Frame);
            Assert.Equal(SpriteRenderer.Render(original, before[i].Frame, cancellationToken: token).Pixels,
                SpriteRenderer.Render(recovered, after[i].Frame, cancellationToken: token).Pixels);
        }
        await Assert.ThrowsAnyAsync<IOException>(() => service.ExportAsync(new("", original), directory, token));
        Assert.Equal(json, await File.ReadAllTextAsync(Path.Combine(directory, "sheet.json"), token));
    }

    [Theory]
    [InlineData("\"x\":0", "\"x\":2147483647")]
    [InlineData("\"y\":1", "\"y\":0")]
    [InlineData("\"width\":2", "\"width\":4097")]
    [InlineData("\"schema\":1", "\"schema\":1,\"file\":\"../foreign.png\"")]
    [InlineData("\"schema\":1", "\"schema\":1,\"schema\":1")]
    [InlineData("\"originX\":-1,", "")]
    [InlineData("\"r\":0,", "")]
    [InlineData("\"canvasWidth\":2", "\"canvasWidth\":4097")]
    [InlineData("[0.125,0.5]", "[0.125,0.125]")]
    public async Task RejectsHostileManifest(string oldValue, string newValue)
    {
        var token = TestContext.Current.CancellationToken;
        using var workspace = new ExportTestDirectory();
        using var fixture = new MemoryStream(SpriteFixture.Create(group: true));
        var service = new SpriteSheetService();
        var target = Path.Combine(workspace.Path, "sheet");
        await service.ExportAsync(new("", SprDecoder.Read(fixture, cancellationToken: token)), target, token);
        var jsonPath = Path.Combine(target, "sheet.json");
        var json = await File.ReadAllTextAsync(jsonPath, token);
        Assert.Contains(oldValue, json);
        await File.WriteAllTextAsync(jsonPath, json.Replace(oldValue, newValue, StringComparison.Ordinal), token);
        await Assert.ThrowsAsync<InvalidDataException>(() => service.ImportAsync(target, token));
    }

    [Fact]
    public async Task CancellationLeavesNoStagingOrDestination()
    {
        using var workspace = new ExportTestDirectory();
        using var fixture = new MemoryStream(SpriteFixture.Create());
        var document = SprDecoder.Read(fixture, cancellationToken: TestContext.Current.CancellationToken);
        var directory = Path.Combine(workspace.Path, "sheet");
        var service = new SpriteSheetService();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.ExportAsync(new("", document), directory, new CancellationToken(true)));
        Assert.Empty(Directory.GetFileSystemEntries(workspace.Path));
    }

    [Fact]
    public async Task OversizedLayoutRemovesOwnedStagingAndPreservesExistingFile()
    {
        var token = TestContext.Current.CancellationToken;
        using var workspace = new ExportTestDirectory();
        using var fixture = new MemoryStream(SpriteFixture.Create());
        var original = SprDecoder.Read(fixture, cancellationToken: token);
        var frame = new SpriteFrame(0, 0, 2049, 2049, new byte[2049 * 2049].ToImmutableArray());
        var large = original with
        {
            MaxWidth = frame.Width,
            MaxHeight = frame.Height,
            FrameEntries = [new SingleFrame(frame), new SingleFrame(frame)]
        };
        var existing = Path.Combine(workspace.Path, "existing");
        await File.WriteAllTextAsync(existing, "preserve", token);
        var directory = Path.Combine(workspace.Path, "sheet");
        var service = new SpriteSheetService();
        await Assert.ThrowsAsync<InvalidDataException>(() => service.ExportAsync(new("", large), directory, token));
        await Assert.ThrowsAnyAsync<IOException>(() => service.ExportAsync(new("", original), existing, token));
        Assert.Equal(existing, Assert.Single(Directory.GetFileSystemEntries(workspace.Path)));
        Assert.Equal("preserve", await File.ReadAllTextAsync(existing, token));
    }

    [Fact]
    public async Task ManifestByteCapAppliesBeforeReadingPng()
    {
        using var workspace = new ExportTestDirectory();
        using (var output = File.Create(Path.Combine(workspace.Path, "sheet.json")))
            output.SetLength(1024L * 1024 + 1);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            new SpriteSheetService().ImportAsync(workspace.Path, TestContext.Current.CancellationToken));
    }
}

internal sealed class ExportTestDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("spritestudio-test-").FullName;

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
