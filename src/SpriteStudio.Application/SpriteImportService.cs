using System.Collections.Immutable;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using SpriteStudio.Imaging;

namespace SpriteStudio.Application;

public sealed record SpriteImportSettings(SpriteTextureFormat Format, bool KeepPalette, byte AlphaThreshold, Rgb24 Tint,
    Rgb24? ColorKey = null, bool LuminanceAlpha = false);

public static class SpriteImportService
{
    public static Task<ImmutableArray<RgbaImage>> LoadAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            if (paths.Count is < 1 or > 4096) throw new ArgumentException("Choose between one and 4096 images.");
            var result = ImmutableArray.CreateBuilder<RgbaImage>(paths.Count);
            long pixels = 0;
            foreach (var path in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var remaining = 64L * 1024 * 1024 - pixels;
                if (remaining <= 0) throw new ArgumentException("Total image pixel budget exceeded.");
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var image = ImageImporter.Read(stream, cancellationToken, maxPixels: remaining);
                pixels += (long)image.Width * image.Height;
                if (pixels > 64L * 1024 * 1024) throw new ArgumentException("Total image pixel budget exceeded.");
                result.Add(image);
            }
            return result.MoveToImmutable();
        }, cancellationToken);

    public static SpriteDocument Build(SpriteDocument? document, IReadOnlyList<RgbaImage> images, SpriteImportSettings settings,
        bool replaceSelected, int selectedIndex, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (images.Count > 4096 || (document is null && images.Count == 0) ||
            (replaceSelected && (document is null || images.Count != 1))) throw new ArgumentException("Invalid image selection.");
        if ((settings.ColorKey is not null && (settings.Format != SpriteTextureFormat.AlphaTest || settings.AlphaThreshold == 0)) ||
            (settings.LuminanceAlpha && settings.Format != SpriteTextureFormat.IndexAlpha))
            throw new ArgumentException("Transparency source is incompatible with the texture mode.");
        if (document is not null) SprEncoder.Validate(document);
        var sourceFrames = document?.Flatten();
        if (document is not null && (uint)selectedIndex >= (uint)sourceFrames!.Value.Length)
            throw new ArgumentOutOfRangeException(nameof(selectedIndex));
        long pixels = sourceFrames?.Sum(reference => (long)reference.Frame.Width * reference.Frame.Height) ?? 0;
        if (replaceSelected) pixels -= (long)sourceFrames!.Value[selectedIndex].Frame.Width * sourceFrames.Value[selectedIndex].Frame.Height;
        foreach (var image in images)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (image.Width is < 1 or > 4096 || image.Height is < 1 or > 4096 || image.Pixels is null ||
                image.Pixels.LongLength != (long)image.Width * image.Height * 4)
                throw new ArgumentException("Invalid source image.");
            pixels += (long)image.Width * image.Height;
            if (pixels > 64L * 1024 * 1024) throw new ArgumentException("Total image pixel budget exceeded.");
        }
        if (document is null)
        {
            var indexed = PaletteQuantizer.Create(Transparency(images, settings, cancellationToken), settings.Format, settings.AlphaThreshold,
                settings.Format == SpriteTextureFormat.IndexAlpha ? settings.Tint : null, cancellationToken);
            var width = indexed.Frames.Max(frame => frame.Width);
            var height = indexed.Frames.Max(frame => frame.Height);
            var result = new SpriteDocument(2, SpriteOrientation.Parallel, settings.Format,
                (float)Math.Sqrt((double)width * width / 4 + (double)height * height / 4), width, height, 0,
                SpriteSyncType.Synchronized, indexed.Palette, [.. indexed.Frames.Select(frame => (FrameEntry)new SingleFrame(frame))]);
            SprEncoder.Validate(result); return result;
        }
        var existing = document.Flatten();
        if ((uint)selectedIndex >= (uint)existing.Length || existing.Length + (replaceSelected ? 0 : images.Count) > 4096)
            throw new ArgumentOutOfRangeException(nameof(selectedIndex));
        SpriteDocument next;
        if (settings.KeepPalette)
        {
            if (images.Count == 0 || settings.Format != document.TextureFormat)
                throw new ArgumentException("Palette-preserving import requires images and the current texture mode.");
            var frames = PaletteQuantizer.Map(Transparency(images, settings, cancellationToken), document.Palette, document.TextureFormat, settings.AlphaThreshold, cancellationToken);
            next = replaceSelected
                ? SpriteEdits.ReplaceFrame(document, selectedIndex, frames[0] with
                    { OriginX = existing[selectedIndex].Frame.OriginX, OriginY = existing[selectedIndex].Frame.OriginY })
                : SpriteEdits.AppendFrames(document, frames);
        }
        else
        {
            var all = new List<RgbaImage>(existing.Length + images.Count);
            foreach (var reference in existing)
                all.Add(SpriteRenderer.Render(document, reference.Frame, cancellationToken: cancellationToken));
            if (replaceSelected) all[selectedIndex] = images[0]; else all.AddRange(images);
            var indexed = PaletteQuantizer.Create(Transparency(all, settings, cancellationToken), settings.Format, settings.AlphaThreshold,
                settings.Format == SpriteTextureFormat.IndexAlpha ? settings.Tint : null, cancellationToken);
            next = SpriteEdits.ReplaceAllPixels(document with { TextureFormat = settings.Format }, indexed.Palette,
                indexed.Frames.Take(existing.Length).ToArray());
            if (!replaceSelected) next = SpriteEdits.AppendFrames(next, indexed.Frames.Skip(existing.Length));
        }
        cancellationToken.ThrowIfCancellationRequested(); SprEncoder.Validate(next); return next;
    }

    private static IReadOnlyList<RgbaImage> Transparency(IReadOnlyList<RgbaImage> images, SpriteImportSettings settings, CancellationToken token)
    {
        if (settings.ColorKey is null && !settings.LuminanceAlpha) return images;
        var result = new List<RgbaImage>(images.Count);
        foreach (var image in images)
        {
            token.ThrowIfCancellationRequested();
            var rgba = (byte[])image.Pixels.Clone();
            for (var offset = 0; offset < rgba.Length; offset += 4)
            {
                if ((offset & 65535) == 0) token.ThrowIfCancellationRequested();
                if (settings.ColorKey is { } key && rgba[offset] == key.R && rgba[offset + 1] == key.G && rgba[offset + 2] == key.B)
                    rgba[offset + 3] = 0;
                if (settings.LuminanceAlpha)
                {
                    var luminance = (77 * rgba[offset] + 150 * rgba[offset + 1] + 29 * rgba[offset + 2] + 128) >> 8;
                    rgba[offset + 3] = (byte)((luminance * rgba[offset + 3] + 127) / 255);
                }
            }
            result.Add(new(image.Width, image.Height, rgba));
        }
        return result;
    }

    public static Task<RgbaImage> PreviewAsync(SpriteDocument? document, IReadOnlyList<RgbaImage> images, SpriteImportSettings settings,
        bool replaceSelected, int selectedIndex, CancellationToken cancellationToken = default, int previewImageIndex = 0)
        => Task.Run(() =>
        {
            var next = Build(document, images, settings, replaceSelected, selectedIndex, cancellationToken);
            if (previewImageIndex < 0 || previewImageIndex >= Math.Max(1, images.Count))
                throw new ArgumentOutOfRangeException(nameof(previewImageIndex));
            var index = document is null ? previewImageIndex : replaceSelected || images.Count == 0 ? selectedIndex : document.Flatten().Length + previewImageIndex;
            return SpriteRenderer.Render(next, next.Flatten()[index].Frame, new(BackgroundKind.Checker), cancellationToken);
        }, cancellationToken);
}
