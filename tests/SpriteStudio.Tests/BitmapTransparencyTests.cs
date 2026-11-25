using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Imaging;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class BitmapTransparencyTests
{
    [Fact]
    public void IndexedBitmapColorKeyIsExplicitAndDoesNotModifyTheInputImage()
    {
        using var stream = Bitmap();
        var image = ImageImporter.Read(stream, TestContext.Current.CancellationToken);
        Assert.Equal(255, image.Pixels[7]);
        var plain = SpriteImportService.Build(null, [image], new(SpriteTextureFormat.AlphaTest, false, 128, default), false, 0, TestContext.Current.CancellationToken);
        Assert.NotEqual(255, plain.Flatten()[0].Frame.Pixels[1]);
        var keyed = SpriteImportService.Build(null, [image], new(SpriteTextureFormat.AlphaTest, false, 128, default, ColorKey: new(0, 0, 255)), false, 0, TestContext.Current.CancellationToken);
        var frame = keyed.Flatten()[0].Frame;
        Assert.NotEqual(255, frame.Pixels[0]); Assert.Equal(255, frame.Pixels[1]);
        Assert.Equal(255, image.Pixels[7]);
    }

    [Fact]
    public void IndexAlphaCanUseBrightnessMultipliedByOriginalAlphaExplicitly()
    {
        var image = new RgbaImage(3, 1, [0, 0, 0, 255, 128, 128, 128, 255, 255, 255, 255, 128]);
        var tint = new Rgb24(11, 22, 33);
        var result = SpriteImportService.Build(null, [image], new(SpriteTextureFormat.IndexAlpha, false, 128, tint, LuminanceAlpha: true), false, 0, TestContext.Current.CancellationToken);
        Assert.Equal<byte>(new byte[] { 0, 128, 128 }, result.Flatten()[0].Frame.Pixels);
        Assert.Equal(tint, result.Palette[255]);
        Assert.Equal(255, image.Pixels[3]);
        var plain = SpriteImportService.Build(null, [image], new(SpriteTextureFormat.IndexAlpha, false, 128, tint), false, 0, TestContext.Current.CancellationToken);
        Assert.Equal<byte>(new byte[] { 255, 255, 128 }, plain.Flatten()[0].Frame.Pixels);
    }

    private static MemoryStream Bitmap()
    {
        var data = new MemoryStream();
        using (var writer = new BinaryWriter(data, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write((byte)'B'); writer.Write((byte)'M'); writer.Write(1082); writer.Write(0); writer.Write(1078);
            writer.Write(40); writer.Write(2); writer.Write(1); writer.Write((ushort)1); writer.Write((ushort)8);
            writer.Write(0); writer.Write(4); writer.Write(0); writer.Write(0); writer.Write(256); writer.Write(0);
            for (var i = 0; i < 256; i++)
            {
                var color = i == 255 ? new Rgb24(0, 0, 255) : new Rgb24(255, 0, 0);
                writer.Write(color.B); writer.Write(color.G); writer.Write(color.R); writer.Write((byte)0);
            }
            writer.Write(new byte[] { 0, 255, 0, 0 });
        }
        data.Position = 0; return data;
    }
}
