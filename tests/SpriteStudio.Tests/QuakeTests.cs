using SpriteStudio.Core;
using SpriteStudio.Formats;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class QuakeTests
{
    private static Rgb24[] Palette => Enumerable.Range(0, 256).Select(i => new Rgb24((byte)i, 15, 30)).ToArray();

    [Fact]
    public void ReadsSingleAndGroupAndExplicitlyConvertsToGoldSrc()
    {
        using var stream = new MemoryStream(CreateSprite());
        var source = QuakeSprDecoder.Read(stream, Palette, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(stream.CanRead);
        Assert.Equal(1, source.Version);
        Assert.Equal(SpriteTextureFormat.AlphaTest, source.TextureFormat);
        Assert.Equal(SpriteOrientation.Oriented, source.Orientation);
        Assert.Equal(SpriteSyncType.Random, source.SyncType);
        Assert.Equal(2.5f, source.BoundingRadius);
        Assert.Equal(0.5f, source.BeamLength);
        Assert.Equal(Palette, source.Palette);
        Assert.Equal(new byte[] { 1, 255 }, Assert.IsType<SingleFrame>(source.FrameEntries[0]).Frame.Pixels);
        var group = Assert.IsType<FrameGroup>(source.FrameEntries[1]);
        Assert.Equal(new float[] { 0.125f, 0.375f }, group.Intervals);
        Assert.Equal(-1, group.Frames[0].OriginX);
        Assert.Equal(3, group.Frames[1].OriginY);
        Assert.Throws<SpriteFormatException>(() => SprEncoder.Validate(source));

        var target = QuakeSprDecoder.ToGoldSrc(source);
        Assert.Equal(source with { Version = 2 }, target);
        using var output = new MemoryStream();
        SprEncoder.Write(output, target, cancellationToken: TestContext.Current.CancellationToken);
        output.Position = 0;
        var decoded = SprDecoder.Read(output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(Palette, decoded.Palette);
        Assert.Equal(new byte[] { 1, 255 }, decoded.Flatten()[0].Frame.Pixels);
        Assert.Throws<SpriteFormatException>(() => QuakeSprDecoder.ToGoldSrc(target));
    }

    [Fact]
    public void PaletteRequiresExactly768BytesAndLeavesStreamOpen()
    {
        var bytes = Palette.SelectMany(color => new[] { color.R, color.G, color.B }).ToArray();
        using var stream = new MemoryStream(bytes);
        Assert.Equal(Palette, QuakeSprDecoder.ReadPalette(stream, TestContext.Current.CancellationToken));
        Assert.True(stream.CanRead);
        Assert.Equal(SpriteErrorCode.InvalidPalette, Assert.Throws<SpriteFormatException>(() =>
            QuakeSprDecoder.ReadPalette(new MemoryStream(bytes[..^1]), TestContext.Current.CancellationToken)).Code);
        Assert.Equal(SpriteErrorCode.InvalidPalette, Assert.Throws<SpriteFormatException>(() =>
            QuakeSprDecoder.ReadPalette(new MemoryStream([..bytes, 0]), TestContext.Current.CancellationToken)).Code);
    }

    [Fact]
    public void ReaderRequiresCompleteFramesExactPaletteAndBoundedInput()
    {
        var bytes = CreateSprite();
        var token = TestContext.Current.CancellationToken;
        for (var length = 0; length < bytes.Length; length++)
            Assert.Equal(SpriteErrorCode.Truncated, Assert.Throws<SpriteFormatException>(() =>
                QuakeSprDecoder.Read(new MemoryStream(bytes[..length]), Palette, cancellationToken: token)).Code);
        Assert.Equal(SpriteErrorCode.TrailingData, Assert.Throws<SpriteFormatException>(() =>
            QuakeSprDecoder.Read(new MemoryStream([..bytes, 0]), Palette, cancellationToken: token)).Code);
        Assert.Equal(SpriteErrorCode.InvalidPalette, Assert.Throws<SpriteFormatException>(() =>
            QuakeSprDecoder.Read(new MemoryStream(bytes), Palette[..255], cancellationToken: token)).Code);
        Assert.Equal(SpriteErrorCode.LimitExceeded, Assert.Throws<SpriteFormatException>(() =>
            QuakeSprDecoder.Read(new MemoryStream(bytes), Palette, new(MaxFrames: 2), token)).Code);
        Assert.Equal(SpriteErrorCode.LimitExceeded, Assert.Throws<SpriteFormatException>(() =>
            QuakeSprDecoder.Read(new MemoryStream(bytes), Palette, new(MaxTotalPixels: 5), token)).Code);
        using var streaming = new NonSeekableStream(bytes);
        Assert.Equal(SpriteErrorCode.LimitExceeded, Assert.Throws<SpriteFormatException>(() =>
            QuakeSprDecoder.Read(streaming, Palette, new(MaxInputBytes: bytes.Length - 1), token)).Code);
        Assert.True(streaming.CanRead);
        Assert.Throws<OperationCanceledException>(() =>
            QuakeSprDecoder.Read(new MemoryStream(bytes), Palette, cancellationToken: new(true)));
    }

    [Theory]
    [InlineData(0, 0, SpriteErrorCode.InvalidMagic)]
    [InlineData(4, 2, SpriteErrorCode.UnsupportedVersion)]
    [InlineData(8, 5, SpriteErrorCode.UnsupportedType)]
    [InlineData(12, 0x7f800000, SpriteErrorCode.InvalidValue)]
    [InlineData(16, 0, SpriteErrorCode.InvalidValue)]
    [InlineData(24, -1, SpriteErrorCode.InvalidValue)]
    [InlineData(32, 2, SpriteErrorCode.UnsupportedType)]
    [InlineData(36, 2, SpriteErrorCode.UnsupportedType)]
    [InlineData(48, 3, SpriteErrorCode.InvalidValue)]
    [InlineData(62, 0, SpriteErrorCode.InvalidValue)]
    [InlineData(70, 0x3e000000, SpriteErrorCode.InvalidValue)]
    public void RejectsInvalidFieldsAtTheirOffsets(int offset, int value, SpriteErrorCode expected)
    {
        var bytes = CreateSprite();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);
        var error = Assert.Throws<SpriteFormatException>(() => QuakeSprDecoder.Read(
            new MemoryStream(bytes), Palette, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(expected, error.Code);
        Assert.Equal(offset, error.Offset);
    }

    private static byte[] CreateSprite()
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        writer.Write("IDSP"u8);
        writer.Write(1);
        writer.Write((int)SpriteOrientation.Oriented);
        writer.Write(2.5f);
        writer.Write(2);
        writer.Write(1);
        writer.Write(2);
        writer.Write(0.5f);
        writer.Write((int)SpriteSyncType.Random);
        writer.Write(0);
        WriteFrame(writer, 1, 255);
        writer.Write(1);
        writer.Write(2);
        writer.Write(0.125f);
        writer.Write(0.375f);
        WriteFrame(writer, 2, 3);
        WriteFrame(writer, 4, 5);
        return bytes.ToArray();
    }

    private static void WriteFrame(BinaryWriter writer, byte first, byte second)
    {
        writer.Write(-1);
        writer.Write(3);
        writer.Write(2);
        writer.Write(1);
        writer.Write(first);
        writer.Write(second);
    }

    private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    }
}
