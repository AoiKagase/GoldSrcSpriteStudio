using System.Buffers.Binary;
using SpriteStudio.Core;

namespace SpriteStudio.Formats;

public static class SprEncoder
{
    /// <summary>Checks the entire document and encoded size without producing output.</summary>
    public static void Validate(SpriteDocument document, EncodeOptions? options = null)
        => ValidateDocument(document, options ?? new(), CancellationToken.None);

    /// <summary>Writes at the current position after validation. Leaves the caller's stream open, including on failure.</summary>
    public static void Write(Stream stream, SpriteDocument document, EncodeOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ValidateDocument(document, options ?? new(), cancellationToken);
        if (!stream.CanWrite) throw new ArgumentException("The stream must be writable.", nameof(stream));
        var writer = new Output(stream, cancellationToken);
        writer.Bytes("IDSP"u8);
        writer.Int(document.Version);
        writer.Int((int)document.Orientation);
        writer.Int((int)document.TextureFormat);
        writer.Float(document.BoundingRadius);
        writer.Int(document.MaxWidth);
        writer.Int(document.MaxHeight);
        writer.Int(document.FrameEntries.Length);
        writer.Float(document.BeamLength);
        writer.Int((int)document.SyncType);
        Span<byte> color = stackalloc byte[3];
        BinaryPrimitives.WriteUInt16LittleEndian(color, (ushort)document.Palette.Length);
        writer.Bytes(color[..2]);
        foreach (var rgb in document.Palette)
        {
            color[0] = rgb.R; color[1] = rgb.G; color[2] = rgb.B;
            writer.Bytes(color);
        }
        foreach (var entry in document.FrameEntries)
        {
            if (entry is SingleFrame single)
            {
                writer.Int(0);
                writer.Frame(single.Frame);
            }
            else if (entry is FrameGroup group)
            {
                writer.Int(1);
                writer.Int(group.Frames.Length);
                foreach (var interval in group.Intervals) writer.Float(interval);
                foreach (var frame in group.Frames) writer.Frame(frame);
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static void ValidateDocument(SpriteDocument document, EncodeOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (options.MaxOutputBytes < 1 || options.MaxDimension < 1 || options.MaxFrames < 1 || options.MaxTotalPixels < 1)
            throw new ArgumentOutOfRangeException(nameof(options));
        cancellationToken.ThrowIfCancellationRequested();
        if (document.Version != 2) Fail(SpriteErrorCode.UnsupportedVersion, 4, "Only SPR version 2 is supported.");
        EnumValue((int)document.Orientation, 4, 8);
        EnumValue((int)document.TextureFormat, 3, 12);
        FiniteNonNegative(document.BoundingRadius, 16);
        Dimension(document.MaxWidth, options.MaxDimension, 20);
        Dimension(document.MaxHeight, options.MaxDimension, 24);
        if (document.FrameEntries.IsDefaultOrEmpty) Fail(SpriteErrorCode.InvalidValue, 28, "Frame entries must not be default or empty.");
        Dimension(document.FrameEntries.Length, options.MaxFrames, 28);
        FiniteNonNegative(document.BeamLength, 32);
        EnumValue((int)document.SyncType, 1, 36);
        if (document.Palette.IsDefaultOrEmpty || document.Palette.Length > 256 ||
            (document.TextureFormat is SpriteTextureFormat.IndexAlpha or SpriteTextureFormat.AlphaTest && document.Palette.Length != 256))
            Fail(SpriteErrorCode.InvalidPalette, 40, "Palette must contain 1–256 colors; alpha modes require 256.");
        long offset = 0;
        AddBytes(ref offset, 42L + document.Palette.Length * 3L, options);
        var frameCount = 0;
        long totalPixels = 0;
        foreach (var entry in document.FrameEntries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entryOffset = offset;
            AddBytes(ref offset, 4, options);
            switch (entry)
            {
                case SingleFrame single:
                    AddFrames(1, ref frameCount, options, entryOffset);
                    ValidateFrame(single.Frame, document, options, ref offset, ref totalPixels, cancellationToken);
                    break;
                case FrameGroup group:
                    if (group.Frames.IsDefaultOrEmpty || group.Intervals.IsDefault || group.Intervals.Length != group.Frames.Length)
                        Fail(SpriteErrorCode.InvalidValue, offset, "Group frames and intervals must be nonempty and have equal counts.");
                    AddFrames(group.Frames.Length, ref frameCount, options, offset);
                    AddBytes(ref offset, 4, options);
                    float previous = 0;
                    foreach (var interval in group.Intervals)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!float.IsFinite(interval) || interval <= previous)
                            Fail(SpriteErrorCode.InvalidValue, offset, "Group intervals must be finite, positive, and strictly increasing.");
                        previous = interval;
                        AddBytes(ref offset, 4, options);
                    }
                    foreach (var frame in group.Frames)
                        ValidateFrame(frame, document, options, ref offset, ref totalPixels, cancellationToken);
                    break;
                default:
                    Fail(SpriteErrorCode.UnsupportedType, entryOffset, "Unsupported or null frame entry.");
                    break;
            }
        }
    }

    private static void ValidateFrame(SpriteFrame? frame, SpriteDocument document, EncodeOptions options,
        ref long offset, ref long totalPixels, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (frame is null) Fail(SpriteErrorCode.InvalidValue, offset, "Frame must not be null.");
        Dimension(frame!.Width, options.MaxDimension, offset + 8);
        Dimension(frame.Height, options.MaxDimension, offset + 12);
        if (frame.Width > document.MaxWidth || frame.Height > document.MaxHeight)
            Fail(SpriteErrorCode.InvalidValue, offset + 8, "Frame exceeds declared maximum dimensions.");
        var pixels = (long)frame.Width * frame.Height;
        if (pixels > int.MaxValue || pixels > options.MaxTotalPixels - totalPixels)
            Fail(SpriteErrorCode.LimitExceeded, offset + 8, "Total pixel budget exceeded.");
        if (frame.Pixels.IsDefault || frame.Pixels.Length != pixels)
            Fail(SpriteErrorCode.InvalidValue, offset + 16, "Pixel count must equal width times height.");
        totalPixels += pixels;
        AddBytes(ref offset, 16, options);
        var pixelOffset = offset;
        AddBytes(ref offset, pixels, options);
        for (var i = 0; i < frame.Pixels.Length; i++)
        {
            if ((i & 65535) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (frame.Pixels[i] >= document.Palette.Length)
                Fail(SpriteErrorCode.InvalidIndex, pixelOffset + i, "Pixel index is outside the palette.");
        }
    }

    private static void AddFrames(int count, ref int total, EncodeOptions options, long offset)
    {
        if (count > options.MaxFrames - total) Fail(SpriteErrorCode.LimitExceeded, offset, "Flattened frame budget exceeded.");
        total += count;
    }

    private static void AddBytes(ref long offset, long count, EncodeOptions options)
    {
        if (count > options.MaxOutputBytes - offset) Fail(SpriteErrorCode.LimitExceeded, offset, "Output byte budget exceeded.");
        offset += count;
    }

    private static void EnumValue(int value, int max, long offset)
    {
        if (value < 0 || value > max) Fail(SpriteErrorCode.UnsupportedType, offset, "Unsupported enum value.");
    }

    private static void Dimension(int value, int max, long offset)
    {
        if (value <= 0) Fail(SpriteErrorCode.InvalidValue, offset, "Value must be positive.");
        if (value > max) Fail(SpriteErrorCode.LimitExceeded, offset, "Value exceeds application limit.");
    }

    private static void FiniteNonNegative(float value, long offset)
    {
        if (!float.IsFinite(value) || value < 0) Fail(SpriteErrorCode.InvalidValue, offset, "Value must be finite and nonnegative.");
    }

    private static void Fail(SpriteErrorCode code, long offset, string message) => throw new SpriteFormatException(code, offset, message);

    private readonly struct Output(Stream stream, CancellationToken cancellationToken)
    {
        public void Bytes(ReadOnlySpan<byte> bytes)
        {
            while (!bytes.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = Math.Min(bytes.Length, 65536);
                stream.Write(bytes[..count]);
                bytes = bytes[count..];
            }
        }

        public void Int(int value)
        {
            Span<byte> bytes = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            Bytes(bytes);
        }

        public void Float(float value) => Int(BitConverter.SingleToInt32Bits(value));

        public void Frame(SpriteFrame frame)
        {
            Int(frame.OriginX); Int(frame.OriginY); Int(frame.Width); Int(frame.Height);
            Bytes(frame.Pixels.AsSpan());
        }
    }
}
