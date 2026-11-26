using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Immutable;
using SpriteStudio.Core;

namespace SpriteStudio.Formats;

public static class QuakeSprDecoder
{
    /// <summary>Reads from the current position. Always leaves the caller's stream open.</summary>
    public static SpriteDocument Read(Stream stream, ReadOnlySpan<Rgb24> palette, DecodeOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (palette.Length != 256)
            throw new SpriteFormatException(SpriteErrorCode.InvalidPalette, 0, "Quake requires exactly 256 RGB colors.");
        options ??= new();
        if (options.MaxInputBytes < 1 || options.MaxDimension < 1 || options.MaxFrames < 1 || options.MaxTotalPixels < 1)
            throw new ArgumentOutOfRangeException(nameof(options));
        cancellationToken.ThrowIfCancellationRequested();
        if (!stream.CanRead) throw new ArgumentException("The stream must be readable.", nameof(stream));
        var expected = stream.CanSeek ? stream.Length - stream.Position : 0;
        if (expected < 0 || expected > options.MaxInputBytes)
            throw new SpriteFormatException(SpriteErrorCode.LimitExceeded, 0, "Input byte budget exceeded.");
        using var input = new MemoryStream((int)expected);
        var buffer = ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, options.MaxInputBytes - input.Length + 1));
                if (count == 0) break;
                if (input.Length + count > options.MaxInputBytes)
                    throw new SpriteFormatException(SpriteErrorCode.LimitExceeded, input.Length, "Input byte budget exceeded.");
                // Explicitly cap MemoryStream's growth even for non-power-of-two custom limits.
                if (input.Length + count > input.Capacity)
                    input.Capacity = (int)Math.Min(options.MaxInputBytes, Math.Max(input.Length + count, (long)input.Capacity * 2));
                input.Write(buffer, 0, count);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
        cancellationToken.ThrowIfCancellationRequested();
        var reader = new Cursor(input.GetBuffer().AsSpan(0, (int)input.Length));
        if (!reader.Bytes(4).SequenceEqual("IDSP"u8)) reader.Fail(SpriteErrorCode.InvalidMagic, 0, "Expected IDSP.");
        var version = reader.Int();
        if (version != 1) reader.Fail(SpriteErrorCode.UnsupportedVersion, 4, $"SPR version {version} is unsupported.");
        var orientation = reader.EnumValue(4);
        var radius = reader.FiniteNonNegative();
        var maxWidth = reader.Dimension(options.MaxDimension);
        var maxHeight = reader.Dimension(options.MaxDimension);
        var entryCount = reader.Count(options.MaxFrames);
        var beamLength = reader.FiniteNonNegative();
        var sync = reader.EnumValue(1);
        reader.Require(entryCount * 21L); // Smallest entry = type + frame header + one pixel.
        var entries = ImmutableArray.CreateBuilder<FrameEntry>(entryCount);
        var frameCount = 0;
        long totalPixels = 0;
        for (var entry = 0; entry < entryCount; entry++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var type = reader.EnumValue(1);
            if (type == 0)
            {
                AddFrames(ref reader, 1, ref frameCount, options.MaxFrames);
                entries.Add(new SingleFrame(ReadFrame(ref reader, options, maxWidth, maxHeight, ref totalPixels)));
            }
            else
            {
                var count = reader.Count(options.MaxFrames);
                AddFrames(ref reader, count, ref frameCount, options.MaxFrames);
                reader.Require(count * 21L);
                var intervals = ImmutableArray.CreateBuilder<float>(count);
                float previous = 0;
                for (var i = 0; i < count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var offset = reader.Offset;
                    var interval = reader.Float();
                    if (!float.IsFinite(interval) || interval <= previous)
                        reader.Fail(SpriteErrorCode.InvalidValue, offset, "Group intervals must be finite, positive, and strictly increasing.");
                    intervals.Add(interval); previous = interval;
                }
                var frames = ImmutableArray.CreateBuilder<SpriteFrame>(count);
                for (var i = 0; i < count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    frames.Add(ReadFrame(ref reader, options, maxWidth, maxHeight, ref totalPixels));
                }
                entries.Add(new FrameGroup(intervals.MoveToImmutable(), frames.MoveToImmutable()));
            }
        }
        if (!reader.AtEnd) reader.Fail(SpriteErrorCode.TrailingData, reader.Offset, "Trailing bytes are not part of standard Quake SPR v1.");
        cancellationToken.ThrowIfCancellationRequested();
        return new(version, (SpriteOrientation)orientation, SpriteTextureFormat.AlphaTest,
            radius, maxWidth, maxHeight, beamLength, (SpriteSyncType)sync, ImmutableArray.Create(palette), entries.MoveToImmutable());
    }

    /// <summary>Reads a raw 256-color RGB palette from the current position and leaves the stream open.</summary>
    public static ImmutableArray<Rgb24> ReadPalette(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();
        if (!stream.CanRead) throw new ArgumentException("The stream must be readable.", nameof(stream));

        Span<byte> bytes = stackalloc byte[768];
        var offset = 0;
        while (offset < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = stream.Read(bytes[offset..]);
            if (count == 0)
                throw new SpriteFormatException(SpriteErrorCode.InvalidPalette, offset, "Quake palette must contain exactly 768 bytes.");
            offset += count;
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (stream.ReadByte() != -1)
            throw new SpriteFormatException(SpriteErrorCode.InvalidPalette, offset, "Quake palette must contain exactly 768 bytes.");
        cancellationToken.ThrowIfCancellationRequested();

        var colors = ImmutableArray.CreateBuilder<Rgb24>(256);
        for (var i = 0; i < bytes.Length; i += 3)
            colors.Add(new(bytes[i], bytes[i + 1], bytes[i + 2]));
        return colors.MoveToImmutable();
    }

    /// <summary>Explicitly converts indexed Quake data to GoldSrc SPR v2 with index 255 transparency.</summary>
    public static SpriteDocument ToGoldSrc(SpriteDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Version != 1)
            throw new SpriteFormatException(SpriteErrorCode.UnsupportedVersion, 4, "Conversion requires Quake SPR v1.");
        if (document.TextureFormat != SpriteTextureFormat.AlphaTest)
            throw new SpriteFormatException(SpriteErrorCode.InvalidValue, 0, "Quake SPR v1 must use index 255 transparency.");
        var converted = document with { Version = 2 };
        SprEncoder.Validate(converted);
        return converted;
    }

    private static void AddFrames(ref Cursor reader, int count, ref int total, int max)
    {
        if (count > max - total) reader.Fail(SpriteErrorCode.LimitExceeded, reader.Offset, "Flattened frame budget exceeded.");
        total += count;
    }

    private static SpriteFrame ReadFrame(ref Cursor reader, DecodeOptions options, int maxWidth, int maxHeight, ref long totalPixels)
    {
        var originX = reader.Int(); var originY = reader.Int();
        var widthOffset = reader.Offset;
        var width = reader.Dimension(options.MaxDimension);
        var height = reader.Dimension(options.MaxDimension);
        if (width > maxWidth || height > maxHeight)
            reader.Fail(SpriteErrorCode.InvalidValue, widthOffset, "Frame exceeds declared maximum dimensions.");
        var size = (long)width * height;
        if (size > options.MaxTotalPixels - totalPixels || size > int.MaxValue)
            reader.Fail(SpriteErrorCode.LimitExceeded, widthOffset, "Total pixel budget exceeded.");
        totalPixels += size;
        // A full 256-color palette defines every value that can occur in indexed pixel data.
        var pixels = reader.Bytes((int)size);
        return new(originX, originY, width, height, ImmutableArray.Create(pixels));
    }

    private ref struct Cursor
    {
        private readonly ReadOnlySpan<byte> data;
        public Cursor(ReadOnlySpan<byte> data) { this.data = data; Offset = 0; }
        public int Offset { get; private set; }
        public bool AtEnd => Offset == data.Length;
        public readonly void Require(long count)
        {
            if (count < 0 || count > data.Length - Offset) Fail(SpriteErrorCode.Truncated, Offset, $"Need {count} bytes; {data.Length - Offset} remain.");
        }
        public ReadOnlySpan<byte> Bytes(int count)
        {
            Require(count); var result = data.Slice(Offset, count); Offset += count; return result;
        }
        public int Int() => BinaryPrimitives.ReadInt32LittleEndian(Bytes(4));
        public float Float() => BinaryPrimitives.ReadSingleLittleEndian(Bytes(4));
        public int EnumValue(int max)
        {
            var offset = Offset; var value = Int();
            if (value < 0 || value > max) Fail(SpriteErrorCode.UnsupportedType, offset, $"Unsupported enum value {value}.");
            return value;
        }
        public int Dimension(int max) => Count(max);
        public int Count(int max)
        {
            var offset = Offset; var value = Int();
            if (value <= 0) Fail(SpriteErrorCode.InvalidValue, offset, "Value must be positive.");
            if (value > max) Fail(SpriteErrorCode.LimitExceeded, offset, $"Value exceeds application limit {max}.");
            return value;
        }
        public float FiniteNonNegative()
        {
            var offset = Offset; var value = Float();
            if (!float.IsFinite(value) || value < 0) Fail(SpriteErrorCode.InvalidValue, offset, "Value must be finite and nonnegative.");
            return value;
        }
        public readonly void Fail(SpriteErrorCode code, long offset, string message) => throw new SpriteFormatException(code, offset, message);
    }
}
