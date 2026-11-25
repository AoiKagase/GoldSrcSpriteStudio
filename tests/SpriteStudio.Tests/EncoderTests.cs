using System.Collections.Immutable;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class EncoderTests
{
    [Theory]
    [InlineData(SpriteTextureFormat.Normal, false, 1)]
    [InlineData(SpriteTextureFormat.Normal, true, 256)]
    [InlineData(SpriteTextureFormat.Additive, true, 256)]
    [InlineData(SpriteTextureFormat.IndexAlpha, true, 256)]
    [InlineData(SpriteTextureFormat.AlphaTest, true, 256)]
    public void ReproducesFixtureBytesAndDecodedContent(SpriteTextureFormat mode, bool group, int colors)
    {
        var bytes = SpriteFixture.Create(mode, group, colors);
        bytes = SpriteFixture.WithInt(bytes, 16, int.MinValue);
        bytes = SpriteFixture.WithInt(bytes, 32, int.MinValue);
        var document = Read(bytes);
        using var output = new MemoryStream();
        SprEncoder.Validate(document);
        SprEncoder.Write(output, document, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(bytes, output.ToArray());
        Assert.True(output.CanWrite);
        var decoded = Read(output.ToArray());
        Assert.Equal(document.Flatten().Select(f => f.Frame.OriginX), decoded.Flatten().Select(f => f.Frame.OriginX));
        Assert.Equal(document.Palette.ToArray(), decoded.Palette.ToArray());
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(decoded.BoundingRadius));
    }

    [Fact]
    public void RejectsMalformedModelsBeforeChangingOutput()
    {
        var valid = Read(SpriteFixture.Create(group: true));
        var frame = ((SingleFrame)valid.FrameEntries[0]).Frame;
        var group = (FrameGroup)valid.FrameEntries[1];
        SpriteDocument Frame(SpriteFrame value) => valid with { FrameEntries = [new SingleFrame(value)] };
        SpriteDocument Group(FrameGroup value) => valid with { FrameEntries = [value] };
        SpriteDocument[] broken =
        [
            valid with { Version = 1 }, valid with { Orientation = (SpriteOrientation)99 },
            valid with { TextureFormat = (SpriteTextureFormat)(-1) }, valid with { SyncType = (SpriteSyncType)2 },
            valid with { BoundingRadius = float.NaN }, valid with { BeamLength = -1 },
            valid with { MaxWidth = 0 }, valid with { MaxHeight = int.MaxValue },
            valid with { Palette = default }, valid with { Palette = [] },
            valid with { Palette = ImmutableArray.CreateRange(new Rgb24[257]) },
            valid with { TextureFormat = SpriteTextureFormat.AlphaTest, Palette = [new(0, 0, 0)] },
            valid with { TextureFormat = SpriteTextureFormat.IndexAlpha, Palette = [new(0, 0, 0)] },
            valid with { FrameEntries = default }, valid with { FrameEntries = [] },
            valid with { FrameEntries = [null!] }, valid with { FrameEntries = [new UnknownEntry()] },
            valid with { FrameEntries = [new SingleFrame(null!)] },
            Frame(frame with { Pixels = default }), Frame(frame with { Pixels = [] }),
            Frame(frame with { Width = -1 }), Frame(frame with { Width = 3 }),
            Frame(frame with { Height = int.MaxValue }),
            valid with { Palette = [new(0, 0, 0)] },
            Group(group with { Frames = default }), Group(group with { Frames = [] }),
            Group(group with { Frames = [null!, frame] }),
            Group(group with { Intervals = default }), Group(group with { Intervals = [.1f] }),
            Group(group with { Intervals = [.1f, .1f] }), Group(group with { Intervals = [0, .1f] }),
            Group(group with { Intervals = [.1f, float.PositiveInfinity] })
        ];
        foreach (var document in broken)
        {
            using var output = new MemoryStream();
            output.WriteByte(42);
            Assert.Throws<SpriteFormatException>(() => SprEncoder.Write(output, document, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal(new byte[] { 42 }, output.ToArray());
            Assert.Equal(1, output.Position);
        }
    }

    [Fact]
    public void EnforcesAllBudgetsAndRejectsInvalidOptionsBeforeWriting()
    {
        var bytes = SpriteFixture.Create(group: true);
        var document = Read(bytes);
        foreach (var options in new[] { new EncodeOptions(MaxOutputBytes: bytes.Length - 1),
            new EncodeOptions(MaxDimension: 1), new EncodeOptions(MaxFrames: 2), new EncodeOptions(MaxTotalPixels: 5) })
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<SpriteFormatException>(() => SprEncoder.Write(stream, document, options, TestContext.Current.CancellationToken));
            Assert.Equal(SpriteErrorCode.LimitExceeded, error.Code);
            Assert.Empty(stream.ToArray());
        }
        foreach (var options in new[] { new EncodeOptions(MaxOutputBytes: 0), new EncodeOptions(MaxDimension: 0),
            new EncodeOptions(MaxFrames: 0), new EncodeOptions(MaxTotalPixels: 0) })
            Assert.Throws<ArgumentOutOfRangeException>(() => SprEncoder.Validate(document, options));
        SprEncoder.Validate(document, new EncodeOptions(MaxOutputBytes: bytes.Length, MaxFrames: 3, MaxTotalPixels: 6));
        var huge = document with { MaxWidth = int.MaxValue, MaxHeight = int.MaxValue,
            FrameEntries = [new SingleFrame(new(0, 0, int.MaxValue, int.MaxValue, [0]))] };
        Assert.Throws<SpriteFormatException>(() => SprEncoder.Validate(huge,
            new EncodeOptions(MaxDimension: int.MaxValue, MaxTotalPixels: long.MaxValue)));
    }

    [Fact]
    public void PreservesCallerStreamOnCancellationAndWriteFailure()
    {
        var document = Read(SpriteFixture.Create(group: true));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        using var output = new MemoryStream();
        Assert.Throws<OperationCanceledException>(() => SprEncoder.Write(output, document, cancellationToken: cancelled.Token));
        Assert.Empty(output.ToArray());
        Assert.True(output.CanWrite);
        using var failure = new ControlledStream(throwAfter: 20);
        Assert.Throws<IOException>(() => SprEncoder.Write(failure, document, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(failure.Disposed);
        using var duringWrite = new CancellationTokenSource();
        using var cancelling = new ControlledStream(onWrite: duringWrite.Cancel);
        Assert.Throws<OperationCanceledException>(() => SprEncoder.Write(cancelling, document, cancellationToken: duringWrite.Token));
        Assert.False(cancelling.Disposed);
    }

    [Fact]
    public void WritesAtCurrentPositionWithoutSeekingOrClosing()
    {
        var bytes = SpriteFixture.Create();
        using var output = new MemoryStream();
        output.WriteByte(42);
        SprEncoder.Write(output, Read(bytes), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new byte[] { 42 }.Concat(bytes), output.ToArray());
        using var nonSeekable = new ControlledStream();
        SprEncoder.Write(nonSeekable, Read(bytes), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(bytes, nonSeekable.Bytes);
        Assert.Throws<ArgumentNullException>(() => SprEncoder.Validate(null!));
        Assert.Throws<ArgumentNullException>(() => SprEncoder.Write(null!, Read(bytes), cancellationToken: TestContext.Current.CancellationToken));
        using var readOnly = new MemoryStream(bytes, writable: false);
        Assert.Throws<ArgumentException>(() => SprEncoder.Write(readOnly, Read(bytes), cancellationToken: TestContext.Current.CancellationToken));
    }

    private static SpriteDocument Read(byte[] bytes) => SprDecoder.Read(new MemoryStream(bytes), cancellationToken: TestContext.Current.CancellationToken);
    private sealed record UnknownEntry : FrameEntry;
    private sealed class ControlledStream(int throwAfter = int.MaxValue, Action? onWrite = null) : Stream
    {
        private readonly MemoryStream inner = new();
        public byte[] Bytes => inner.ToArray();
        public bool Disposed { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => !Disposed;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (inner.Length + buffer.Length > throwAfter) throw new IOException("Synthetic write failure.");
            inner.Write(buffer); onWrite?.Invoke();
        }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { Disposed = true; if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }
}
