using SkiaSharp;
using SpriteStudio.Imaging;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class CodecCapabilityTests
{
    private const string StaticGif = "R0lGODdhAgABAIEAAMgUKFB4oAAAAAAAACwAAAAAAgABAAAIBQABBAgIADs=";
    private const string TransparentGif = "R0lGODlhAgABAIEAAMgUKFB4oAAAAAAAACH5BAEAAAEALAAAAAACAAEAAAgFAAEECAgAOw==";
    private const string StaticWebp = "UklGRiQAAABXRUJQVlA4TBcAAAAvAQAAEA9wCrIjIh8F74H/oYUKRPQ/AAA=";
    private const string AnimatedGif = "R0lGODlhAgABAIEAAMgUKFB4oAAAAAAAACH5BAAKAAAALAAAAAACAAEAAAgFAAEECAgAIfkEAQoAAQAsAAAAAAIAAQCBMjxGAAAAAAAAAAAACAUAAQAICAA7";
    private const string AnimatedWebp = "UklGRowAAABXRUJQVlA4WAoAAAASAAAAAQAAAAAAQU5JTQYAAAAAAAAAAABBTk1GLgAAAAAAAAAAAAEAAAAAAGQAAAJWUDhMFgAAAC8BAAAQD3A8zkPhHRH0f4DBg4zofwBBTk1GKgAAAAAAAAAAAAEAAAAAAGQAAABWUDhMEQAAAC8BAAAAB1CeytSo/4GI6H8AAA==";
    private const string AnimatedPng = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAYAAAD0In+KAAAACGFjVEwAAAACAAAAAPONk3AAAAAaZmNUTAAAAAAAAAACAAAAAQAAAAAAAAAAAAEACgAA+Sm2eQAAABFJREFUeJxjOCGi8T+gYkEDABEoA+xAXAARAAAAGmZjVEwAAAABAAAAAgAAAAEAAAAAAAAAAAABAAoAAGJaXK0AAAAVZmRBVAAAAAJ4nGM0snH7z8DAwAAACeUBtcew35wAAAAASUVORK5CYII=";
    private const string StaticTga = "AAACAAAAAAAAAAAAAgABACAIKBTI/6B4UIAAAAAAAAAAAFRSVUVWSVNJT04tWEZJTEUuAA==";

    [Theory]
    [InlineData(StaticGif, 255)]
    [InlineData(StaticWebp, 128)]
    public void ImportsStaticSourceAsStraightRgba(string fixture, byte alpha)
    {
        using var stream = new MemoryStream(Convert.FromBase64String(fixture));
        var image = ImageImporter.Read(stream, TestContext.Current.CancellationToken);
        Assert.Equal(2, image.Width);
        Assert.Equal(1, image.Height);
        Assert.Equal(new byte[] { 200, 20, 40, 255, 80, 120, 160, alpha }, image.Pixels);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void ImportsTransparentGif()
    {
        using var stream = new MemoryStream(Convert.FromBase64String(TransparentGif));
        var image = ImageImporter.Read(stream, TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 200, 20, 40, 255 }, image.Pixels.AsSpan()[..4].ToArray());
        Assert.Equal(0, image.Pixels[7]);
    }

    [Theory]
    [InlineData(StaticGif)]
    [InlineData(StaticWebp)]
    public void RejectsTruncatedAndOverBudgetNewFormats(string fixture)
    {
        var bytes = Convert.FromBase64String(fixture);
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<InvalidDataException>(() => ImageImporter.Read(new MemoryStream(bytes[..^1]), token));
        Assert.Throws<InvalidDataException>(() => ImageImporter.Read(new MemoryStream(bytes), token, maxPixels: 1));
    }

    [Theory]
    [InlineData(AnimatedGif, SKEncodedImageFormat.Gif, 2)]
    [InlineData(AnimatedWebp, SKEncodedImageFormat.Webp, 2)]
    [InlineData(AnimatedPng, SKEncodedImageFormat.Png, 0)]
    public void ImporterRejectsAnimationEvenWhenRuntimeExposesNoFrameCount(string fixture, SKEncodedImageFormat format, int frameCount)
    {
        var bytes = Convert.FromBase64String(fixture);
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        Assert.NotNull(codec);
        Assert.Equal(format, codec.EncodedFormat);
        Assert.Equal(frameCount, codec.FrameCount);
        Assert.Throws<InvalidDataException>(() =>
            ImageImporter.Read(new MemoryStream(bytes), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void RuntimeAndImporterRejectTga()
    {
        var bytes = Convert.FromBase64String(StaticTga);
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        Assert.Null(codec);
        Assert.Throws<InvalidDataException>(() =>
            ImageImporter.Read(new MemoryStream(bytes), TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("Tga")]
    [InlineData("Apng")]
    public void RuntimeHasNoSingleBitmapEncoderFormat(string name)
    {
        Assert.False(Enum.TryParse<SKEncodedImageFormat>(name, ignoreCase: true, out _));
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Gif, false)]
    [InlineData(SKEncodedImageFormat.Webp, true)]
    [InlineData(SKEncodedImageFormat.Png, true)]
    public void RuntimeStaticEncoderCapability(SKEncodedImageFormat format, bool supported)
    {
        using var bitmap = new SKBitmap(2, 1);
        bitmap.Erase(SKColors.Red);
        using var encoded = bitmap.Encode(format, 100);
        Assert.Equal(supported, encoded is not null);
        if (encoded is not null)
        {
            using var codec = SKCodec.Create(encoded);
            Assert.NotNull(codec);
            Assert.Equal(format, codec.EncodedFormat);
            Assert.InRange(codec.FrameCount, 0, 1);
        }
    }
}
