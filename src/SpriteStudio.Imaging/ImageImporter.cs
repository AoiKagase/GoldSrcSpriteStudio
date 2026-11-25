using System.Buffers.Binary;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace SpriteStudio.Imaging;

public static class ImageImporter
{
    private const int MaxSourceBytes = 256 * 1024 * 1024;
    private static readonly uint[] CrcTable = CreateCrcTable();

    /// <summary>Reads a static PNG or BMP as straight RGBA without closing the caller's stream.</summary>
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
        if (codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Bmp) || codec.FrameCount > 1)
            throw new InvalidDataException("Only static PNG and BMP images are supported.");
        var info = codec.Info;
        ValidateDimensions(info.Width, info.Height, maxPixels);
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
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (!bytes.StartsWith(signature)) throw new InvalidDataException("Only PNG and BMP sources are supported.");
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
