using System.Collections.Immutable;
using SpriteStudio.Core;

namespace SpriteStudio.Imaging;

public sealed record IndexedImages(ImmutableArray<Rgb24> Palette, ImmutableArray<SpriteFrame> Frames);

public static class PaletteQuantizer
{
    private const long MaxPixels = 64L * 1024 * 1024;

    public static IndexedImages Create(IReadOnlyList<RgbaImage> images, SpriteTextureFormat textureFormat,
        byte alphaThreshold = 128, Rgb24? indexAlphaColor = null, CancellationToken cancellationToken = default)
    {
        Validate(images, textureFormat, cancellationToken);
        if (indexAlphaColor.HasValue && textureFormat != SpriteTextureFormat.IndexAlpha)
            throw new ArgumentException("A tint is supported only for Index Alpha.", nameof(indexAlphaColor));
        var palette = new Rgb24[256];
        if (textureFormat == SpriteTextureFormat.IndexAlpha)
            palette[255] = indexAlphaColor ?? new Rgb24(255, 255, 255);
        else
        {
            var limit = textureFormat == SpriteTextureFormat.AlphaTest ? 255 : 256;
            var exact = new SortedSet<int>();
            var bins = new Bin[32768];
            foreach (var image in images)
            {
                for (var p = 0; p < image.Pixels.Length; p += 4)
                {
                    if ((p & 65535) == 0) cancellationToken.ThrowIfCancellationRequested();
                    if (textureFormat == SpriteTextureFormat.AlphaTest && image.Pixels[p + 3] < alphaThreshold) continue;
                    var r = image.Pixels[p]; var g = image.Pixels[p + 1]; var b = image.Pixels[p + 2];
                    if (exact.Count <= limit) exact.Add((r << 16) | (g << 8) | b);
                    ref var bin = ref bins[((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3)];
                    bin.Count++; bin.R += r; bin.G += g; bin.B += b;
                }
            }
            if (exact.Count <= limit)
            {
                var i = 0;
                foreach (var rgb in exact) palette[i++] = new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            }
            else
            {
                var colors = bins.Where(b => b.Count > 0).Select(b => new WeightedColor(
                    new((byte)(b.R / b.Count), (byte)(b.G / b.Count), (byte)(b.B / b.Count)), b.Count)).ToArray();
                var boxes = new List<WeightedColor[]> { colors };
                while (boxes.Count < limit)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var selected = -1; long best = -1;
                    for (var i = 0; i < boxes.Count; i++)
                    {
                        if (boxes[i].Length < 2) continue;
                        var score = (long)Range(boxes[i], out _) * boxes[i].Sum(c => (long)c.Count);
                        if (score > best) { best = score; selected = i; }
                    }
                    if (selected < 0) break;
                    var box = boxes[selected]; Range(box, out var channel);
                    Array.Sort(box, (a, b) =>
                    {
                        var compared = Component(a.Color, channel).CompareTo(Component(b.Color, channel));
                        return compared != 0 ? compared : Key(a.Color).CompareTo(Key(b.Color));
                    });
                    var half = box.Sum(c => (long)c.Count) / 2; long accumulated = 0; var split = 0;
                    do { accumulated += box[split++].Count; } while (split < box.Length - 1 && accumulated < half);
                    boxes[selected] = box[..split]; boxes.Add(box[split..]);
                }
                for (var i = 0; i < boxes.Count; i++)
                {
                    long count = 0, r = 0, g = 0, b = 0;
                    foreach (var c in boxes[i]) { count += c.Count; r += (long)c.Color.R * c.Count; g += (long)c.Color.G * c.Count; b += (long)c.Color.B * c.Count; }
                    palette[i] = new((byte)((r + count / 2) / count), (byte)((g + count / 2) / count), (byte)((b + count / 2) / count));
                }
            }
        }
        var immutablePalette = palette.ToImmutableArray();
        return new(immutablePalette, MapValidated(images, immutablePalette, textureFormat, alphaThreshold, cancellationToken));
    }

    public static ImmutableArray<SpriteFrame> Map(IReadOnlyList<RgbaImage> images, ImmutableArray<Rgb24> palette,
        SpriteTextureFormat textureFormat, byte alphaThreshold = 128, CancellationToken cancellationToken = default)
    {
        Validate(images, textureFormat, cancellationToken);
        if (palette.IsDefaultOrEmpty || palette.Length > 256 ||
            (textureFormat is SpriteTextureFormat.IndexAlpha or SpriteTextureFormat.AlphaTest && palette.Length != 256))
            throw new ArgumentException("Invalid palette for the selected texture format.", nameof(palette));
        return MapValidated(images, palette, textureFormat, alphaThreshold, cancellationToken);
    }

    private static ImmutableArray<SpriteFrame> MapValidated(IReadOnlyList<RgbaImage> images, ImmutableArray<Rgb24> palette,
        SpriteTextureFormat format, byte threshold, CancellationToken cancellationToken)
    {
        var frames = ImmutableArray.CreateBuilder<SpriteFrame>(images.Count);
        var cache = new Dictionary<int, byte>();
        var limit = format == SpriteTextureFormat.AlphaTest ? 255 : palette.Length;
        foreach (var image in images)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var indices = new byte[image.Width * image.Height];
            for (var pixel = 0; pixel < indices.Length; pixel++)
            {
                if ((pixel & 16383) == 0) cancellationToken.ThrowIfCancellationRequested();
                var p = pixel * 4; var alpha = image.Pixels[p + 3];
                if (format == SpriteTextureFormat.IndexAlpha) { indices[pixel] = alpha; continue; }
                if (format == SpriteTextureFormat.AlphaTest && alpha < threshold) { indices[pixel] = 255; continue; }
                var color = new Rgb24(image.Pixels[p], image.Pixels[p + 1], image.Pixels[p + 2]); var key = Key(color);
                if (!cache.TryGetValue(key, out var index))
                {
                    var distance = int.MaxValue; index = 0;
                    for (var i = 0; i < limit; i++)
                    {
                        var c = palette[i]; var r = color.R - c.R; var g = color.G - c.G; var b = color.B - c.B;
                        var candidate = r * r + g * g + b * b;
                        if (candidate < distance) { distance = candidate; index = (byte)i; if (distance == 0) break; }
                    }
                    if (cache.Count < 65536) cache.Add(key, index);
                }
                indices[pixel] = index;
            }
            frames.Add(new(-image.Width / 2, image.Height / 2, image.Width, image.Height, indices.ToImmutableArray()));
        }
        return frames.MoveToImmutable();
    }

    private static void Validate(IReadOnlyList<RgbaImage> images, SpriteTextureFormat format, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(images);
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(format) || images.Count is < 1 or > 4096) throw new ArgumentException("Invalid image count or texture format.");
        long total = 0;
        foreach (var image in images)
        {
            if (image is null || image.Pixels is null || image.Width is < 1 or > 4096 || image.Height is < 1 or > 4096 ||
                (long)image.Width * image.Height * 4 != image.Pixels.Length)
                throw new ArgumentException("Invalid RGBA image.", nameof(images));
            total += (long)image.Width * image.Height;
            if (total > MaxPixels) throw new ArgumentException("Image pixel budget exceeded.", nameof(images));
        }
        if (format is SpriteTextureFormat.Normal or SpriteTextureFormat.Additive)
            foreach (var image in images)
                for (var p = 3; p < image.Pixels.Length; p += 4)
                {
                    if ((p & 65535) == 3) cancellationToken.ThrowIfCancellationRequested();
                    if (image.Pixels[p] != 255) throw new ArgumentException("Normal and Additive require opaque input.", nameof(images));
                }
    }

    private static int Key(Rgb24 c) => (c.R << 16) | (c.G << 8) | c.B;
    private static int Component(Rgb24 c, int channel) => channel == 0 ? c.R : channel == 1 ? c.G : c.B;
    private static int Range(WeightedColor[] colors, out int channel)
    {
        var range = -1; channel = 0;
        for (var c = 0; c < 3; c++)
        {
            var min = 255; var max = 0;
            foreach (var color in colors) { var value = Component(color.Color, c); min = Math.Min(min, value); max = Math.Max(max, value); }
            if (max - min > range) { range = max - min; channel = c; }
        }
        return range;
    }
    private struct Bin { public int Count; public long R; public long G; public long B; }
    private readonly record struct WeightedColor(Rgb24 Color, int Count);
}
