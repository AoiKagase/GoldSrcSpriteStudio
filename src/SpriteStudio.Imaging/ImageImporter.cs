using System.Buffers.Binary;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace SpriteStudio.Imaging;

public static class ImageImporter
{
    private const int MaxSourceBytes = 256 * 1024 * 1024;
    private static readonly uint[] CrcTable = CreateCrcTable();

    /// <summary>Reads a static PNG, BMP, GIF, or WebP as straight RGBA without closing the caller's stream.</summary>
    public static RgbaImage Read(Stream source, CancellationToken cancellationToken = default, long maxPixels = 64L * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (maxPixels is < 1 or > 64L * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(maxPixels));
        cancellationToken.ThrowIfCancellationRequested();
        if (!source.CanRead) throw new ArgumentException("The source must be readable.", nameof(source));
        if (source.CanSeek && (source.Length - source.Position is < 0 or > MaxSourceBytes))
            throw new InvalidDataException("Image source exceeds the byte budget.");
        using var buffer = new MemoryStream();
        var block = new byte[81920];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = source.Read(block, 0, (int)Math.Min(block.Length, MaxSourceBytes - buffer.Length + 1));
            if (count == 0) break;
            if (buffer.Length + count > MaxSourceBytes) throw new InvalidDataException("Image source exceeds the byte budget.");
            buffer.Write(block, 0, count);
        }
        var bytes = buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length));
        ValidateContainer(bytes, cancellationToken, maxPixels);
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("Invalid image data.");
        if (codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Bmp or
            SKEncodedImageFormat.Gif or SKEncodedImageFormat.Webp))
            throw new InvalidDataException("Only static PNG, BMP, GIF, and WebP images are supported.");
        var info = codec.Info;
        ValidateDimensions(info.Width, info.Height, maxPixels);
        if (codec.FrameCount > 1) throw new InvalidDataException("Animated images are not supported.");
        cancellationToken.ThrowIfCancellationRequested();
        var outputInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(outputInfo);
        if (bitmap.GetPixels() == IntPtr.Zero) throw new IOException("Image allocation failed.");
        if (codec.GetPixels(outputInfo, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException("Image decoding failed or was incomplete.");
        cancellationToken.ThrowIfCancellationRequested();
        var pixels = new byte[checked(info.Width * info.Height * 4)];
        Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
        cancellationToken.ThrowIfCancellationRequested();
        return new(info.Width, info.Height, pixels);
    }

    private static void ValidateDimensions(int width, int height, long maxPixels)
    {
        if (width is < 1 or > 4096 || height is < 1 or > 4096 || (long)width * height > maxPixels)
            throw new InvalidDataException("Invalid image dimensions or pixel budget.");
    }

    private static void ValidateContainer(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken, long maxPixels)
    {
        if (bytes.Length >= 26 && bytes[0] == 'B' && bytes[1] == 'M')
        {
            var dibSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes[14..]);
            if (dibSize < 40 || dibSize > bytes.Length - 14 || bytes.Length < 54)
                throw new InvalidDataException("Unsupported or truncated BMP header.");
            var width = BinaryPrimitives.ReadInt32LittleEndian(bytes[18..]);
            var height = BinaryPrimitives.ReadInt32LittleEndian(bytes[22..]);
            if (height == int.MinValue) throw new InvalidDataException("Invalid BMP height.");
            ValidateDimensions(width, Math.Abs(height), maxPixels);
            return;
        }
        if (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8))
        {
            ValidateGif(bytes, cancellationToken, maxPixels);
            return;
        }
        if (bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            ValidateWebp(bytes, cancellationToken);
            return;
        }
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (!bytes.StartsWith(signature)) throw new InvalidDataException("Only PNG, BMP, GIF, and WebP sources are supported.");
        var offset = 8;
        var first = true;
        while (offset <= bytes.Length - 12)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = BinaryPrimitives.ReadUInt32BigEndian(bytes[offset..]);
            if (length > bytes.Length - offset - 12) throw new InvalidDataException("Truncated PNG chunk.");
            var type = bytes.Slice(offset + 4, 4);
            if (first)
            {
                if (!type.SequenceEqual("IHDR"u8) || length != 13) throw new InvalidDataException("Invalid PNG header.");
                ValidateDimensions(BinaryPrimitives.ReadInt32BigEndian(bytes[(offset + 8)..]), BinaryPrimitives.ReadInt32BigEndian(bytes[(offset + 12)..]), maxPixels);
                first = false;
            }
            if (type.SequenceEqual("acTL"u8) || type.SequenceEqual("fcTL"u8) || type.SequenceEqual("fdAT"u8))
                throw new InvalidDataException("Animated PNG is not supported.");
            var chunk = bytes.Slice(offset + 4, checked((int)length + 4));
            var crc = uint.MaxValue;
            for (var i = 0; i < chunk.Length; i++)
            {
                if ((i & 65535) == 0) cancellationToken.ThrowIfCancellationRequested();
                crc = CrcTable[(crc ^ chunk[i]) & 255] ^ (crc >> 8);
            }
            if (~crc != BinaryPrimitives.ReadUInt32BigEndian(bytes[(offset + 8 + (int)length)..]))
                throw new InvalidDataException("PNG chunk checksum mismatch.");
            offset += checked((int)length + 12);
            if (type.SequenceEqual("IEND"u8))
            {
                if (length != 0 || offset != bytes.Length) throw new InvalidDataException("Invalid PNG end marker.");
                return;
            }
        }
        throw new InvalidDataException("Missing PNG end marker.");
    }

    private static void ValidateGif(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken, long maxPixels)
    {
        if (bytes.Length < 13) throw new InvalidDataException("Truncated GIF header.");
        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        ValidateDimensions(width, height, maxPixels);
        var offset = 13 + GifColorTableBytes(bytes[10]);
        var hasFrame = false;
        while (offset < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (bytes[offset++])
            {
                case 0x3b: // Trailer
                    if (!hasFrame || offset != bytes.Length) throw new InvalidDataException("Invalid GIF trailer.");
                    return;
                case 0x21: // Extension label followed by data sub-blocks
                    if (offset >= bytes.Length) throw new InvalidDataException("Truncated GIF extension.");
                    offset++;
                    break;
                case 0x2c: // Image descriptor and LZW data
                    if (hasFrame) throw new InvalidDataException("Animated GIF is not supported.");
                    if (bytes.Length - offset < 9) throw new InvalidDataException("Truncated GIF image descriptor.");
                    var left = BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..]);
                    var top = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 2)..]);
                    var frameWidth = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 4)..]);
                    var frameHeight = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(offset + 6)..]);
                    if (frameWidth == 0 || frameHeight == 0 || left + frameWidth > width || top + frameHeight > height)
                        throw new InvalidDataException("GIF image rectangle exceeds canvas bounds.");
                    offset += 9 + GifColorTableBytes(bytes[offset + 8]);
                    if (offset >= bytes.Length) throw new InvalidDataException("Truncated GIF image data.");
                    offset++; // LZW minimum code size
                    hasFrame = true;
                    break;
                default:
                    throw new InvalidDataException("Invalid GIF block marker.");
            }

            offset = SkipGifSubBlocks(bytes, offset, cancellationToken);
        }
        throw new InvalidDataException("Missing GIF trailer.");
    }

    private static int GifColorTableBytes(byte flags) => (flags & 0x80) == 0 ? 0 : 3 * (2 << (flags & 7));

    private static int SkipGifSubBlocks(ReadOnlySpan<byte> bytes, int offset, CancellationToken cancellationToken)
    {
        while (offset < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = bytes[offset++];
            if (length == 0) return offset;
            if (length > bytes.Length - offset) break;
            offset += length;
        }
        throw new InvalidDataException("Truncated GIF data sub-block.");
    }

    private static void ValidateWebp(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]) != bytes.Length - 8)
            throw new InvalidDataException("WebP RIFF length does not match the source.");
        var offset = 12;
        while (offset <= bytes.Length - 8)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var type = bytes.Slice(offset, 4);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(offset + 4)..]);
            var paddedLength = (long)length + (length & 1);
            if (paddedLength > bytes.Length - offset - 8)
                throw new InvalidDataException("Truncated WebP chunk.");
            if (type.SequenceEqual("ANIM"u8) || type.SequenceEqual("ANMF"u8) ||
                (type.SequenceEqual("VP8X"u8) && length > 0 && (bytes[offset + 8] & 2) != 0))
                throw new InvalidDataException("Animated WebP is not supported.");
            offset += 8 + (int)paddedLength;
        }
        if (offset != bytes.Length) throw new InvalidDataException("Truncated WebP chunk header.");
    }

    private static uint[] CreateCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            var crc = i;
            for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ (0xedb88320u & (uint)-(int)(crc & 1));
            table[i] = crc;
        }
        return table;
    }
}
