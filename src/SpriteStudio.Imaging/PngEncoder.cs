using System.Runtime.InteropServices;
using SkiaSharp;

namespace SpriteStudio.Imaging;

public static class PngEncoder
{
    /// <summary>Encodes straight RGBA; does not own the destination stream.</summary>
    public static void Write(Stream destination, RgbaImage image, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (image.Width is < 1 or > 4096 || image.Height is < 1 or > 4096 ||
            (long)image.Width * image.Height * 4 != image.Pixels.Length)
            throw new ArgumentException("Invalid RGBA image.", nameof(image));
        using var bitmap = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        if (bitmap.GetPixels() == IntPtr.Zero) throw new IOException("Cannot allocate PNG bitmap.");
        Marshal.Copy(image.Pixels, 0, bitmap.GetPixels(), image.Pixels.Length);
        using var skImage = SKImage.FromBitmap(bitmap);
        using var encoded = skImage.Encode(SKEncodedImageFormat.Png, 100) ?? throw new IOException("PNG encoding failed.");
        cancellationToken.ThrowIfCancellationRequested();
        encoded.SaveTo(destination);
        cancellationToken.ThrowIfCancellationRequested();
    }
}
