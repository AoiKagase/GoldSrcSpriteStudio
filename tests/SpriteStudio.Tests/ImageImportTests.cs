using System.Buffers.Binary;
using System.Collections.Immutable;
using SpriteStudio.Core;
using SpriteStudio.Imaging;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class ImageImportTests
{
    [Fact]
    public void PngRoundTripPreservesStraightRgbaAndLeavesStreamOpen()
    {
        var source = Image(2, 1, [201, 33, 77, 91, 9, 8, 7, 255]);
        using var stream = new MemoryStream();
        PngEncoder.Write(stream, source, cancellationToken: TestContext.Current.CancellationToken); stream.Position = 0;
        var actual = ImageImporter.Read(stream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(source.Pixels, actual.Pixels);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void BmpImportsBottomUpBgrPixels()
    {
        var data = new byte[62]; data[0] = 66; data[1] = 77;
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(2), data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(18), 2);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(22), 1);
        data[26] = 1; data[28] = 24;
        data[54] = 30; data[55] = 20; data[56] = 10;
        data[57] = 60; data[58] = 50; data[59] = 40;
        Assert.Equal(new byte[] {10,20,30,255,40,50,60,255}, ImageImporter.Read(new MemoryStream(data), cancellationToken: TestContext.Current.CancellationToken).Pixels);
    }

    [Fact]
    public void ImportRejectsMalformedOversizedAnimatedAndCanceledSources()
    {
        Assert.Throws<InvalidDataException>(() => ImageImporter.Read(new MemoryStream([1,2,3]), cancellationToken: TestContext.Current.CancellationToken));
        using var stream = new MemoryStream(); PngEncoder.Write(stream, Image(1,1,[1,2,3,4]), cancellationToken: TestContext.Current.CancellationToken);
        var bytes = stream.ToArray();
        var large = (byte[])bytes.Clone(); BinaryPrimitives.WriteInt32BigEndian(large.AsSpan(16),4097);
        Assert.Throws<InvalidDataException>(() => ImageImporter.Read(new MemoryStream(large), cancellationToken: TestContext.Current.CancellationToken));
        var animated = bytes.Take(33).Concat(new byte[]{0,0,0,0,97,99,84,76,0,0,0,0}).Concat(bytes.Skip(33)).ToArray();
        Assert.Throws<InvalidDataException>(() => ImageImporter.Read(new MemoryStream(animated), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() => ImageImporter.Read(new MemoryStream(bytes[..^5]), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<OperationCanceledException>(() => ImageImporter.Read(new MemoryStream(bytes),new CancellationToken(true)));
        Assert.Throws<InvalidDataException>(() => ImageImporter.Read(new ReportedLargeStream(), cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ExactSharedColorsAndCenteredOriginsArePreserved()
    {
        var input = new[]{Image(2,1,[10,20,30,255,40,50,60,255]),Image(1,1,[40,50,60,255])};
        var result = PaletteQuantizer.Create(input,SpriteTextureFormat.Normal, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(256,result.Palette.Length);
        Assert.Equal(-1,result.Frames[0].OriginX); Assert.Equal(0,result.Frames[0].OriginY);
        Assert.Equal(new Rgb24(10,20,30),result.Palette[result.Frames[0].Pixels[0]]);
        Assert.Equal(result.Frames[0].Pixels[1],result.Frames[1].Pixels[0]);
    }

    [Fact]
    public void MoreThan256ColorsProduceDeterministicBoundedPalette()
    {
        var pixels = new byte[4096*4];
        for(var i=0;i<4096;i++){pixels[i*4]=(byte)i; pixels[i*4+1]=(byte)(i>>4); pixels[i*4+2]=(byte)(i>>8);pixels[i*4+3]=255;}
        var input = new[]{Image(64,64,pixels)};
        var a=PaletteQuantizer.Create(input,SpriteTextureFormat.Normal, cancellationToken: TestContext.Current.CancellationToken);
        var b=PaletteQuantizer.Create(input,SpriteTextureFormat.Normal, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(a.Palette.ToArray(),b.Palette.ToArray()); Assert.Equal(a.Frames[0].Pixels.ToArray(),b.Frames[0].Pixels.ToArray());
        Assert.Equal(256,a.Palette.Distinct().Count());
    }

    [Fact]
    public void AlphaTestReserves255AndThresholdCanChange()
    {
        var input=new[]{Image(3,1,[1,2,3,127,4,5,6,128,7,8,9,255])};
        var result=PaletteQuantizer.Create(input,SpriteTextureFormat.AlphaTest, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(255,result.Frames[0].Pixels[0]);
        Assert.NotEqual(255,result.Frames[0].Pixels[1]); Assert.NotEqual(255,result.Frames[0].Pixels[2]);
        Assert.NotEqual(255,PaletteQuantizer.Create(input,SpriteTextureFormat.AlphaTest,127, cancellationToken: TestContext.Current.CancellationToken).Frames[0].Pixels[0]);
    }

    [Fact]
    public void IndexAlphaUsesAlphaAndExplicitTint()
    {
        var input=new[]{Image(2,1,[1,2,3,42,4,5,6,233])}; var tint=new Rgb24(11,22,33);
        var result=PaletteQuantizer.Create(input,SpriteTextureFormat.IndexAlpha,indexAlphaColor:tint, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(tint,result.Palette[255]); Assert.Equal(new byte[]{42,233},result.Frames[0].Pixels.ToArray());
        Assert.Equal(new Rgb24(255,255,255),PaletteQuantizer.Create(input,SpriteTextureFormat.IndexAlpha, cancellationToken: TestContext.Current.CancellationToken).Palette[255]);
    }

    [Fact]
    public void MapPreservesPaletteAndExcludesTransparentSlotForOpaquePixels()
    {
        var palette=Enumerable.Repeat(new Rgb24(0,0,0),256).ToArray(); palette[7]=new(200,100,50);palette[255]=new(201,100,50);
        var original=palette.ToImmutableArray();
        var frame=PaletteQuantizer.Map([Image(1,1,[201,100,50,255])],original,SpriteTextureFormat.AlphaTest, cancellationToken: TestContext.Current.CancellationToken)[0];
        Assert.Equal(7,frame.Pixels[0]); Assert.Equal(palette,original.ToArray());
    }

    [Fact]
    public void QuantizerRejectsInvalidInputsAndNonopaqueNormalModes()
    {
        var translucent=new[]{Image(1,1,[1,2,3,254])};
        var opaque=new[]{Image(1,1,[1,2,3,255])};
        Assert.Throws<ArgumentException>(()=>PaletteQuantizer.Create(translucent,SpriteTextureFormat.Normal, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(()=>PaletteQuantizer.Create(translucent,SpriteTextureFormat.Additive, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(()=>PaletteQuantizer.Create([],SpriteTextureFormat.Normal, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(()=>PaletteQuantizer.Create([Image(4097,1,[])],SpriteTextureFormat.Normal, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(()=>PaletteQuantizer.Create([Image(1,1,[])],SpriteTextureFormat.Normal, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(()=>PaletteQuantizer.Create(translucent,(SpriteTextureFormat)99, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(()=>PaletteQuantizer.Map(opaque,default,SpriteTextureFormat.Normal, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(()=>PaletteQuantizer.Map(translucent,[new(0,0,0)],SpriteTextureFormat.AlphaTest, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(()=>PaletteQuantizer.Create(opaque,SpriteTextureFormat.Normal,indexAlphaColor:new(1,2,3), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(()=>PaletteQuantizer.Create(Enumerable.Repeat(opaque[0],4097).ToArray(),SpriteTextureFormat.Normal, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(()=>PaletteQuantizer.Create([null!],SpriteTextureFormat.Normal, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<OperationCanceledException>(()=>PaletteQuantizer.Create(translucent,SpriteTextureFormat.IndexAlpha,cancellationToken:new(true)));
        Assert.Throws<OperationCanceledException>(()=>PaletteQuantizer.Map(opaque,[new(0,0,0)],SpriteTextureFormat.Normal,cancellationToken:new(true)));
    }

    private static RgbaImage Image(int width,int height,byte[] pixels)=>new(width,height,pixels);
    private sealed class ReportedLargeStream : MemoryStream
    {
        public override long Length => 256L*1024*1024+1;
    }
}
