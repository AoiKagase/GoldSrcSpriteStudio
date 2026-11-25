using System.Buffers.Binary;
using SpriteStudio.Core;

namespace SpriteStudio.Tests;

public static class SpriteFixture
{
    public static byte[] Create(SpriteTextureFormat format = SpriteTextureFormat.Normal, bool group = false, int paletteCount = 256)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        writer.Write("IDSP"u8);
        writer.Write(2); writer.Write(2); writer.Write((int)format);
        writer.Write(2f); writer.Write(2); writer.Write(1); writer.Write(group ? 2 : 1);
        writer.Write(0f); writer.Write(1); writer.Write((ushort)paletteCount);
        for (var i = 0; i < paletteCount; i++)
        {
            writer.Write((byte)i); writer.Write((byte)(255 - i)); writer.Write((byte)(i / 2));
        }
        writer.Write(0); WriteFrame(writer, -1, 1, [0, (byte)(paletteCount - 1)]);
        if (group)
        {
            writer.Write(1); writer.Write(2); writer.Write(0.125f); writer.Write(0.5f);
            WriteFrame(writer, 3, -4, [1, 2]); WriteFrame(writer, -2, 5, [3, 4]);
        }
        return data.ToArray();
    }

    private static void WriteFrame(BinaryWriter writer, int x, int y, byte[] pixels)
    {
        writer.Write(x); writer.Write(y); writer.Write(2); writer.Write(1); writer.Write(pixels);
    }

    public static byte[] WithInt(byte[] bytes, int offset, int value)
    {
        var copy = (byte[])bytes.Clone(); BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(offset), value); return copy;
    }
}
