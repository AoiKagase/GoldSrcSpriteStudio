using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using SpriteStudio.Imaging;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class ImportEditingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PreviewDisplaysTheChosenImportedImage(bool append)
    {
        var images = new[] { new RgbaImage(1, 1, [255, 0, 0, 255]), new RgbaImage(1, 1, [0, 255, 0, 255]) };
        var settings = new SpriteImportSettings(SpriteTextureFormat.Normal, false, 128, default);
        var result = await SpriteImportService.PreviewAsync(append ? Document() : null, images, settings,
            false, 0, TestContext.Current.CancellationToken, previewImageIndex: 1);
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, result.Pixels);
    }

    private static SpriteDocument Document() => SprDecoder.Read(new MemoryStream(SpriteFixture.Create(group: true)));

    [Fact]
    public void AddingImagesPreservesExistingIndicesPaletteAndGroups()
    {
        var original = Document();
        var images = new[] { new RgbaImage(1, 1, [23, 24, 25, 255]) };
        var settings = new SpriteImportSettings(original.TextureFormat, true, 128, new(255, 255, 255));
        var result = SpriteImportService.Build(original, images, settings, false, 0, TestContext.Current.CancellationToken);
        Assert.Equal(original.Palette, result.Palette);
        Assert.Same(original.FrameEntries[0], result.FrameEntries[0]);
        Assert.Same(original.FrameEntries[1], result.FrameEntries[1]);
        Assert.Equal(4, result.Flatten().Length);
        Assert.Equal(original.BoundingRadius, result.BoundingRadius);
    }

    [Fact]
    public void ReplacementKeepsOriginAndGroupTiming()
    {
        var original = Document();
        var image = new RgbaImage(1, 1, [5, 6, 7, 255]);
        var result = SpriteImportService.Build(original, [image], new(original.TextureFormat, true, 128, default), true, 2, TestContext.Current.CancellationToken);
        var before = original.Flatten()[2].Frame;
        var after = result.Flatten()[2].Frame;
        Assert.Equal(before.OriginX, after.OriginX); Assert.Equal(before.OriginY, after.OriginY);
        Assert.Equal(1, after.Width);
        Assert.Equal(Assert.IsType<FrameGroup>(original.FrameEntries[1]).Intervals, Assert.IsType<FrameGroup>(result.FrameEntries[1]).Intervals);
        Assert.Same(original.FrameEntries[0], result.FrameEntries[0]);
    }

    [Fact]
    public void NewImportSupportsAlphaTestAndIndexAlphaWithoutABlankExtraFrame()
    {
        var image = new RgbaImage(2, 1, [255, 0, 0, 0, 0, 255, 0, 128]);
        var mask = SpriteImportService.Build(null, [image], new(SpriteTextureFormat.AlphaTest, false, 128, default), false, 0, TestContext.Current.CancellationToken);
        var frame = Assert.Single(mask.Flatten()).Frame;
        Assert.Equal(255, frame.Pixels[0]); Assert.NotEqual(255, frame.Pixels[1]);
        var tint = new Rgb24(11, 22, 33);
        var alpha = SpriteImportService.Build(null, [image], new(SpriteTextureFormat.IndexAlpha, false, 128, tint), false, 0, TestContext.Current.CancellationToken);
        Assert.Equal<byte>(new byte[] { 0, 128 }, Assert.Single(alpha.Flatten()).Frame.Pixels);
        Assert.Equal(tint, alpha.Palette[255]);
    }

    [Fact]
    public void PaletteRegenerationRequiresExplicitChoiceAndPreservesGroupStructure()
    {
        var original = Document();
        Assert.Throws<ArgumentException>(() => SpriteImportService.Build(original, [], new(original.TextureFormat, true, 128, default), false, 0, TestContext.Current.CancellationToken));
        var result = SpriteImportService.Build(original, [], new(original.TextureFormat, false, 128, default), false, 0, TestContext.Current.CancellationToken);
        Assert.Equal(original.FrameEntries.Length, result.FrameEntries.Length);
        Assert.Equal(Assert.IsType<FrameGroup>(original.FrameEntries[1]).Intervals, Assert.IsType<FrameGroup>(result.FrameEntries[1]).Intervals);
        var expected = SpriteRenderer.Render(original, original.Flatten()[0].Frame, cancellationToken: TestContext.Current.CancellationToken);
        var actual = SpriteRenderer.Render(result, result.Flatten()[0].Frame, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected.Pixels, actual.Pixels);
    }
}
