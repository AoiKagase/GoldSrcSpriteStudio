using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Immutable;
using SpriteStudio.Core;

namespace SpriteStudio.Formats;

public static class SprDecoder
{
    /// <summary>Reads from the current position. Always leaves the caller's stream open.</summary>
    public static SpriteDocument Read(Stream stream, DecodeOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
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
                var count = stream.Read(buffer, 0, buffer.Length);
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
        var reader = new Cursor(input.GetBuffer().AsSpan(0, (int)input.Length));
        if (!reader.Bytes(4).SequenceEqual("IDSP"u8)) reader.Fail(SpriteErrorCode.InvalidMagic, 0, "Expected IDSP.");
        var version = reader.Int();
        if (version != 2) reader.Fail(SpriteErrorCode.UnsupportedVersion, 4, $"SPR version {version} is unsupported.");
        var orientation = reader.EnumValue(4);
        var textureFormat = reader.EnumValue(3);
        var radius = reader.FiniteNonNegative();
        var maxWidth = reader.Dimension(options.MaxDimension);
        var maxHeight = reader.Dimension(options.MaxDimension);
        var entryCount = reader.Count(options.MaxFrames);
        var beamLength = reader.FiniteNonNegative();
        var sync = reader.EnumValue(1);
        var paletteOffset = reader.Offset;
        var paletteCount = reader.UShort();
        if (paletteCount is < 1 or > 256 || (textureFormat is 2 or 3 && paletteCount != 256))
            reader.Fail(SpriteErrorCode.InvalidPalette, paletteOffset, "Palette must contain 1–256 colors; alpha modes require 256.");
        reader.Require(paletteCount * 3L);
        var palette = ImmutableArray.CreateBuilder<Rgb24>(paletteCount);
        for (var i = 0; i < paletteCount; i++)
        {
            var rgb = reader.Bytes(3); palette.Add(new(rgb[0], rgb[1], rgb[2]));
        }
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
                entries.Add(new SingleFrame(ReadFrame(ref reader, options, maxWidth, maxHeight, paletteCount, ref totalPixels)));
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
                    frames.Add(ReadFrame(ref reader, options, maxWidth, maxHeight, paletteCount, ref totalPixels));
                }
                entries.Add(new FrameGroup(intervals.MoveToImmutable(), frames.MoveToImmutable()));
            }
        }
        if (!reader.AtEnd) reader.Fail(SpriteErrorCode.TrailingData, reader.Offset, "Trailing bytes are not part of standard SPR v2.");
        return new(version, (SpriteOrientation)orientation, (SpriteTextureFormat)textureFormat,
            radius, maxWidth, maxHeight, beamLength, (SpriteSyncType)sync, palette.MoveToImmutable(), entries.MoveToImmutable());
    }

    private static void AddFrames(ref Cursor reader, int count, ref int total, int max)
    {
        if (count > max - total) reader.Fail(SpriteErrorCode.LimitExceeded, reader.Offset, "Flattened frame budget exceeded.");
        total += count;
    }

    private static SpriteFrame ReadFrame(ref Cursor reader, DecodeOptions options, int maxWidth, int maxHeight, int paletteCount, ref long totalPixels)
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
        var pixelOffset = reader.Offset;
        var pixels = reader.Bytes((int)size);
        for (var i = 0; i < pixels.Length; i++)
            if (pixels[i] >= paletteCount) reader.Fail(SpriteErrorCode.InvalidIndex, pixelOffset + i, "Pixel index is outside the palette.");
        return new(originX, originY, width, height, ImmutableArray.Create(pixels.ToArray()));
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
        public ushort UShort() => BinaryPrimitives.ReadUInt16LittleEndian(Bytes(2));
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
