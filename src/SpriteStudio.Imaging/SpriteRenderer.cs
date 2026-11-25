using SpriteStudio.Core;

namespace SpriteStudio.Imaging;

public enum BackgroundKind { Transparent, Solid, Checker }
public sealed record RenderSettings(BackgroundKind Background = BackgroundKind.Transparent, Rgb24 Color = default);
public sealed record RgbaImage(int Width, int Height, byte[] Pixels);

public static class SpriteRenderer
{
    public static RgbaImage Render(SpriteDocument document, SpriteFrame frame, RenderSettings? settings = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(frame);
        settings ??= new();
        cancellationToken.ThrowIfCancellationRequested();
        if (frame.Width is < 1 or > 4096 || frame.Height is < 1 or > 4096 ||
            (long)frame.Width * frame.Height != frame.Pixels.Length || document.Palette.Length is < 1 or > 256)
            throw new ArgumentException("Invalid frame or palette.");
        if (!Enum.IsDefined(settings.Background) || !Enum.IsDefined(document.TextureFormat))
            throw new ArgumentException("Unsupported render settings.");
        if (document.TextureFormat is SpriteTextureFormat.IndexAlpha or SpriteTextureFormat.AlphaTest && document.Palette.Length != 256)
            throw new ArgumentException("Alpha modes require 256 palette colors.");
        var rgba = new byte[checked(frame.Pixels.Length * 4)];
        for (var y = 0; y < frame.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var x = 0; x < frame.Width; x++)
            {
                var pixel = y * frame.Width + x;
                var index = frame.Pixels[pixel];
                if (index >= document.Palette.Length) throw new ArgumentException("Pixel index exceeds palette.");
                var color = document.Palette[document.TextureFormat == SpriteTextureFormat.IndexAlpha ? 255 : index];
                var alpha = document.TextureFormat switch
                {
                    SpriteTextureFormat.IndexAlpha => index,
                    SpriteTextureFormat.AlphaTest when index == 255 => (byte)0,
                    _ => (byte)255
                };
                var offset = pixel * 4;
                if (settings.Background == BackgroundKind.Transparent)
                {
                    rgba[offset] = color.R; rgba[offset + 1] = color.G; rgba[offset + 2] = color.B; rgba[offset + 3] = alpha;
                    continue;
                }
                var background = settings.Background == BackgroundKind.Checker
                    ? ((x / 8 + y / 8) % 2 == 0 ? new Rgb24(48, 48, 48) : new Rgb24(72, 72, 72)) : settings.Color;
                var additive = document.TextureFormat == SpriteTextureFormat.Additive;
                rgba[offset] = Composite(color.R, background.R, alpha, additive);
                rgba[offset + 1] = Composite(color.G, background.G, alpha, additive);
                rgba[offset + 2] = Composite(color.B, background.B, alpha, additive);
                rgba[offset + 3] = 255;
            }
        }
        return new(frame.Width, frame.Height, rgba);
    }

    private static byte Composite(byte source, byte destination, byte alpha, bool additive)
        => additive ? (byte)Math.Min(255, source + destination) : (byte)((source * alpha + destination * (255 - alpha) + 127) / 255);
}
