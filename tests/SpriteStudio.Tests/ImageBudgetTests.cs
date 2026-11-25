using SpriteStudio.Imaging;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class ImageBudgetTests
{
    [Fact]
    public void RemainingPixelBudgetIsCheckedFromTheHeaderBeforeDecoding()
    {
        using var stream = new MemoryStream();
        PngEncoder.Write(stream, new(2, 2, [255, 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255, 255, 0, 0, 255]), TestContext.Current.CancellationToken);
        stream.Position = 0;
        Assert.Throws<InvalidDataException>(() => ImageImporter.Read(stream, TestContext.Current.CancellationToken, maxPixels: 3));
        Assert.True(stream.CanRead);
        stream.Position = 0;
        Assert.Equal(16, ImageImporter.Read(stream, TestContext.Current.CancellationToken, maxPixels: 4).Pixels.Length);
    }
}
