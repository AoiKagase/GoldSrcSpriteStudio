using SpriteStudio.Core;
using SpriteStudio.Formats;
using SpriteStudio.Imaging;
using Xunit;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace SpriteStudio.Tests;

public sealed class RenderingTests
{
    [Theory]
    [InlineData(SpriteTextureFormat.Normal, 0, 0, 255, 0, 255)]
    [InlineData(SpriteTextureFormat.Normal, 255, 255, 0, 127, 255)]
    [InlineData(SpriteTextureFormat.Additive, 255, 255, 0, 127, 255)]
    [InlineData(SpriteTextureFormat.IndexAlpha, 128, 255, 0, 127, 128)]
    [InlineData(SpriteTextureFormat.IndexAlpha, 0, 255, 0, 127, 0)]
    [InlineData(SpriteTextureFormat.AlphaTest, 255, 255, 0, 127, 0)]
    [InlineData(SpriteTextureFormat.AlphaTest, 128, 128, 127, 64, 255)]
    public void RawRgbaMatchesIndependentExpectedValues(SpriteTextureFormat mode, byte index, byte r, byte g, byte b, byte a)
    {
        var doc = Read(new MemoryStream(SpriteFixture.Create(mode)));
        var frame = doc.Flatten()[0].Frame with { Pixels = [index, index] };
        var image = Render(doc, frame);
        Assert.Equal(new[] { r, g, b, a, r, g, b, a }, image.Pixels);
    }

    [Theory]
    [InlineData(SpriteTextureFormat.Normal, 0, 0, 255, 0)]
    [InlineData(SpriteTextureFormat.Additive, 0, 20, 255, 40)]
    [InlineData(SpriteTextureFormat.Additive, 255, 255, 30, 167)]
    [InlineData(SpriteTextureFormat.IndexAlpha, 128, 138, 15, 84)]
    [InlineData(SpriteTextureFormat.AlphaTest, 255, 20, 30, 40)]
    public void CompositesOverBackgroundWithDefinedIntegerRounding(SpriteTextureFormat mode, byte index, byte r, byte g, byte b)
    {
        var doc = Read(new MemoryStream(SpriteFixture.Create(mode)));
        var frame = doc.Flatten()[0].Frame with { Pixels = [index, index] };
        var rgba = Render(doc, frame, new(BackgroundKind.Solid, new(20, 30, 40))).Pixels;
        Assert.Equal(new byte[] { r, g, b, 255 }, rgba[..4]);
    }

    [Fact]
    public void KeepsOriginalPixelsAndCancelsRendering()
    {
        var doc = Read(new MemoryStream(SpriteFixture.Create()));
        var frame = doc.Flatten()[0].Frame;
        _ = Render(doc, frame, new(BackgroundKind.Checker));
        Assert.Equal(new byte[] { 0, 255 }, frame.Pixels.ToArray());
        using var cts = new CancellationTokenSource(); cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => SpriteRenderer.Render(doc, frame, cancellationToken: cts.Token));
    }

    [Fact]
    public void PngRoundTripKeepsStraightRgbAtIntermediateAlpha()
    {
        byte[] expected = [17, 33, 129, 128, 127, 181, 241, 255];
        using var encoded = new MemoryStream();
        PngEncoder.Write(encoded, new(2, 1, expected), TestContext.Current.CancellationToken);
        Assert.True(encoded.CanWrite);
        using var codec = SKCodec.Create(new MemoryStream(encoded.ToArray()));
        using var bitmap = new SKBitmap(new SKImageInfo(2, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        Assert.Equal(SKCodecResult.Success, codec.GetPixels(bitmap.Info, bitmap.GetPixels()));
        var actual = new byte[8]; Marshal.Copy(bitmap.GetPixels(), actual, 0, actual.Length);
        Assert.Equal(expected, actual);
    }
    private static SpriteDocument Read(Stream stream) => SprDecoder.Read(stream, cancellationToken: TestContext.Current.CancellationToken);
    private static RgbaImage Render(SpriteDocument doc, SpriteFrame frame, RenderSettings? settings = null)
        => SpriteRenderer.Render(doc, frame, settings, TestContext.Current.CancellationToken);
}
