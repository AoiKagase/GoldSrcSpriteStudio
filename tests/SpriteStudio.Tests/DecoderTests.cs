using System.Collections.Immutable;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class DecoderTests
{
    [Fact]
    public void ReadsMetadataPaletteAndOriginalIndicesWithoutClosingStream()
    {
        using var stream = new MemoryStream(SpriteFixture.Create());
        var doc = Read(stream);
        Assert.Equal(2, doc.Version); Assert.Equal(SpriteOrientation.Parallel, doc.Orientation);
        Assert.Equal(SpriteSyncType.Random, doc.SyncType); Assert.Equal(2f, doc.BoundingRadius);
        Assert.Equal(new Rgb24(255, 0, 127), doc.Palette[255]);
        var single = Assert.IsType<SingleFrame>(Assert.Single(doc.FrameEntries));
        Assert.Equal(-1, single.Frame.OriginX); Assert.Equal(1, single.Frame.OriginY);
        Assert.Equal(new byte[] { 0, 255 }, single.Frame.Pixels.ToArray());
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void PreservesGroupBoundariesOriginsAndCumulativeIntervals()
    {
        var doc = Read(new MemoryStream(SpriteFixture.Create(group: true)));
        var group = Assert.IsType<FrameGroup>(doc.FrameEntries[1]);
        Assert.Equal(new float[] { .125f, .5f }, group.Intervals.ToArray());
        Assert.Equal(3, group.Frames[0].OriginX); Assert.Equal(-4, group.Frames[0].OriginY);
        var flat = doc.Flatten();
        Assert.Equal(3, flat.Length); Assert.Null(flat[0].GroupIndex);
        Assert.Equal(.125, flat[1].DurationSeconds); Assert.Equal(.375, flat[2].DurationSeconds);
    }

    [Fact]
    public void FlattensMultipleGroupsAndSinglesInFileOrder()
    {
        var original = SpriteFixture.Create(group: true);
        var mixed = SpriteFixture.WithInt([.. original, .. original[832..], .. original[810..832]], 28, 4);
        var doc = Read(new MemoryStream(mixed));
        var flat = doc.Flatten();
        Assert.Equal(4, doc.FrameEntries.Length);
        Assert.Equal(new[] { 0, 1, 1, 2, 2, 3 }, flat.Select(frame => frame.EntryIndex));
        Assert.Equal(new double[] { .1, .125, .375, .125, .375, .1 }, flat.Select(frame => frame.DurationSeconds));
        Assert.Equal(2, doc.FrameEntries.Count(entry => entry is FrameGroup));
    }

    [Fact]
    public void RejectsEveryTruncationWithBoundedOffset()
    {
        var valid = SpriteFixture.Create(group: true);
        for (var n = 0; n < valid.Length; n++)
        {
            var ex = Assert.Throws<SpriteFormatException>(() => Read(new MemoryStream(valid[..n])));
            Assert.Equal(SpriteErrorCode.Truncated, ex.Code); Assert.InRange(ex.Offset, 0, n);
        }
    }

    [Theory]
    [InlineData(0, 0, SpriteErrorCode.InvalidMagic)]
    [InlineData(4, 1, SpriteErrorCode.UnsupportedVersion)]
    [InlineData(8, 5, SpriteErrorCode.UnsupportedType)]
    [InlineData(12, 4, SpriteErrorCode.UnsupportedType)]
    [InlineData(16, 0x7FC00000, SpriteErrorCode.InvalidValue)]
    [InlineData(20, int.MaxValue, SpriteErrorCode.LimitExceeded)]
    [InlineData(24, -1, SpriteErrorCode.InvalidValue)]
    [InlineData(28, int.MaxValue, SpriteErrorCode.LimitExceeded)]
    [InlineData(28, 0, SpriteErrorCode.InvalidValue)]
    [InlineData(32, 0x7F800000, SpriteErrorCode.InvalidValue)]
    [InlineData(36, 2, SpriteErrorCode.UnsupportedType)]
    [InlineData(810, 7, SpriteErrorCode.UnsupportedType)]
    [InlineData(822, int.MaxValue, SpriteErrorCode.LimitExceeded)]
    public void RejectsMalformedHeaderAndFrame(int offset, int value, SpriteErrorCode expected)
    {
        var bytes = SpriteFixture.WithInt(SpriteFixture.Create(), offset, value);
        var ex = Assert.Throws<SpriteFormatException>(() => Read(new MemoryStream(bytes)));
        Assert.Equal(expected, ex.Code); Assert.Equal(offset, ex.Offset);
    }

    [Fact]
    public void ValidatesPaletteIndicesAndSpecialModePalette()
    {
        var small = SpriteFixture.Create(paletteCount: 2);
        Assert.Equal(2, Read(new MemoryStream(small)).Palette.Length);
        small[^1] = 2;
        Assert.Equal(SpriteErrorCode.InvalidIndex, Assert.Throws<SpriteFormatException>(() => Read(new MemoryStream(small))).Code);
        foreach (var mode in new[] { SpriteTextureFormat.IndexAlpha, SpriteTextureFormat.AlphaTest })
            Assert.Equal(SpriteErrorCode.InvalidPalette, Assert.Throws<SpriteFormatException>(() =>
                Read(new MemoryStream(SpriteFixture.Create(mode, paletteCount: 2)))).Code);
        var invalid = SpriteFixture.Create(); invalid[40] = 0; invalid[41] = 0;
        Assert.Equal(SpriteErrorCode.InvalidPalette, Assert.Throws<SpriteFormatException>(() => Read(new MemoryStream(invalid))).Code);
    }

    [Fact]
    public void EnforcesInputPixelAndFlattenedFrameBudgets()
    {
        var bytes = SpriteFixture.Create(group: true);
        foreach (var options in new[] { new DecodeOptions(MaxInputBytes: bytes.Length - 1), new DecodeOptions(MaxTotalPixels: 5), new DecodeOptions(MaxFrames: 2) })
            Assert.Equal(SpriteErrorCode.LimitExceeded, Assert.Throws<SpriteFormatException>(() => Read(new MemoryStream(bytes), options)).Code);
        Assert.Equal(SpriteErrorCode.TrailingData, Assert.Throws<SpriteFormatException>(() => Read(new MemoryStream([.. bytes, 0]))).Code);
    }

    [Fact]
    public void RejectsNonIncreasingAndNonFiniteGroupIntervals()
    {
        var bytes = SpriteFixture.Create(group: true);
        foreach (var value in new[] { 0f, .125f, float.NaN, float.PositiveInfinity })
        {
            var broken = SpriteFixture.WithInt(bytes, 844, BitConverter.SingleToInt32Bits(value));
            Assert.Equal(SpriteErrorCode.InvalidValue, Assert.Throws<SpriteFormatException>(() => Read(new MemoryStream(broken))).Code);
        }
    }

    [Fact]
    public void SupportsShortReadsAndNonSeekableStreamAndCancellation()
    {
        using var stream = new ShortReadStream(SpriteFixture.Create());
        Assert.Single(Read(stream).FrameEntries);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => SprDecoder.Read(new MemoryStream(SpriteFixture.Create()), cancellationToken: cancelled.Token));
    }

    [Fact]
    public void BoundedRandomInputsOnlyReturnFormatErrors()
    {
        var random = new Random(20261125);
        for (var i = 0; i < 300; i++)
        {
            var bytes = new byte[random.Next(0, 2048)]; random.NextBytes(bytes);
            Assert.Throws<SpriteFormatException>(() => Read(new MemoryStream(bytes)));
        }
    }

    private static SpriteDocument Read(Stream stream, DecodeOptions? options = null)
        => SprDecoder.Read(stream, options, TestContext.Current.CancellationToken);

    private sealed class ShortReadStream(byte[] data) : Stream
    {
        private readonly MemoryStream inner = new(data);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, Math.Min(count, 3));
        public override int Read(Span<byte> buffer) => inner.Read(buffer[..Math.Min(buffer.Length, 3)]);
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }
}
