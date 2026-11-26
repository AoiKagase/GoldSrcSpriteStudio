using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using SpriteStudio.Imaging;

namespace SpriteStudio.Application;

public sealed class SpriteSheetService
{
    private const string PngName = "sheet.png";
    private const string ManifestName = "sheet.json";
    private const int MaxDimension = 4096;
    private const int MaxFrames = 4096;
    private const long MaxPixels = 64L * 1024 * 1024;
    private const int MaxManifestBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        MaxDepth = 12,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false
    };

    public Task ExportAsync(OpenedSprite sprite, string directory, CancellationToken cancellationToken = default)
        => Task.Run(() => Export(sprite.Document, directory, cancellationToken), cancellationToken);

    /// <summary>Restores the saved palette and visuals. Equal palette colors may resolve to a different index.</summary>
    public Task<SpriteDocument> ImportAsync(string directory, CancellationToken cancellationToken = default)
        => Task.Run(() => Import(directory, cancellationToken), cancellationToken);

    private static void Export(SpriteDocument document, string directory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var staging = new StagedExportDirectory(directory);
        SprEncoder.Validate(document);
        var frames = document.Flatten();
        var (width, height, placements) = Pack(frames, cancellationToken);
        var canvas = new RgbaImage(width, height, new byte[checked(width * height * 4)]);
        for (var i = 0; i < frames.Length; i++)
        {
            var frame = SpriteRenderer.Render(document, frames[i].Frame, cancellationToken: cancellationToken);
            var placement = placements[i];
            for (var row = 0; row < frame.Height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var offset = ((placement.Y + row) * width + placement.X) * 4;
                frame.Pixels.AsSpan(row * frame.Width * 4, frame.Width * 4).CopyTo(canvas.Pixels.AsSpan(offset));
            }
        }

        var entries = new SheetEntry[document.FrameEntries.Length];
        var start = 0;
        for (var i = 0; i < entries.Length; i++)
        {
            var intervals = (document.FrameEntries[i] as FrameGroup)?.Intervals.ToArray();
            var count = intervals?.Length ?? 1;
            entries[i] = new(intervals, placements.AsSpan(start, count).ToArray());
            start += count;
        }

        var manifest = new SheetManifest(1, document.Version, width, height, document.Orientation,
            document.TextureFormat, document.BoundingRadius, document.MaxWidth, document.MaxHeight,
            document.BeamLength, document.SyncType,
            document.Palette.Select(color => new SheetColor(color.R, color.G, color.B)).ToArray(), entries);
        var json = JsonSerializer.SerializeToUtf8Bytes(manifest, JsonOptions);
        if (json.Length > MaxManifestBytes) throw new InvalidDataException("Sheet manifest exceeds its byte budget.");

        using (var pngOutput = CreateArtifact(staging.PathInProgress, PngName))
        {
            PngEncoder.Write(pngOutput, canvas, cancellationToken);
            if (pngOutput.Length < 24) throw new IOException("Incomplete sheet PNG.");
            pngOutput.Flush(flushToDisk: true);
        }
        using (var manifestOutput = CreateArtifact(staging.PathInProgress, ManifestName))
        {
            cancellationToken.ThrowIfCancellationRequested();
            manifestOutput.Write(json);
            if (manifestOutput.Length != json.Length) throw new IOException("Incomplete sheet manifest.");
            manifestOutput.Flush(flushToDisk: true);
        }
        staging.Commit(cancellationToken);
    }

    private static FileStream CreateArtifact(string directory, string name)
        => new(Path.Combine(directory, name), FileMode.CreateNew, FileAccess.Write, FileShare.None);

    private static (int Width, int Height, SheetFrame[] Frames) Pack(
        ImmutableArray<FrameReference> frames, CancellationToken cancellationToken)
    {
        // Try shelf widths in order, preserving file order in the manifest.
        var sorted = frames.OrderByDescending(frame => frame.Frame.Height)
            .ThenByDescending(frame => frame.Frame.Width).ToArray();
        var area = sorted.Sum(frame => (long)frame.Frame.Width * frame.Frame.Height);
        var candidate = new SheetFrame[frames.Length];
        var best = new SheetFrame[frames.Length];
        var bestArea = long.MaxValue;
        var bestWidth = 0;
        var bestHeight = 0;
        var minWidth = sorted.Max(frame => frame.Frame.Width);
        for (var width = minWidth; width <= MaxDimension; width++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ((long)width * MaxDimension < area) continue;
            var x = 0;
            var y = 0;
            var shelfHeight = 0;
            var usedWidth = 0;
            foreach (var reference in sorted)
            {
                var frame = reference.Frame;
                if (x + frame.Width > width)
                {
                    y += shelfHeight;
                    x = 0;
                    shelfHeight = 0;
                }
                shelfHeight = Math.Max(shelfHeight, frame.Height);
                if (y + shelfHeight > MaxDimension) break;
                candidate[reference.Index] = new(x, y, frame.Width, frame.Height, frame.OriginX, frame.OriginY);
                x += frame.Width;
                usedWidth = Math.Max(usedWidth, x);
            }
            var height = y + shelfHeight;
            var candidateArea = (long)usedWidth * height;
            if (height > MaxDimension || candidateArea > MaxPixels || candidateArea >= bestArea) continue;
            candidate.CopyTo(best, 0);
            (bestWidth, bestHeight, bestArea) = (usedWidth, height, candidateArea);
            if (bestArea == area) break;
        }
        if (bestWidth == 0) throw new InvalidDataException("The frames cannot fit within the sprite sheet limits.");
        return (bestWidth, bestHeight, best);
    }

    private static SpriteDocument Import(string directory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = Path.GetFullPath(directory);
        var manifest = ReadManifest(fullPath, cancellationToken);
        var frames = ValidateManifest(manifest, cancellationToken);
        using var input = OpenArtifact(fullPath, PngName);
        Span<byte> header = stackalloc byte[24];
        ReadOnlySpan<byte> pngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (input.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) != header.Length ||
            !header.StartsWith(pngSignature) || !header[12..16].SequenceEqual("IHDR"u8) ||
            BinaryPrimitives.ReadInt32BigEndian(header[16..20]) != manifest.CanvasWidth ||
            BinaryPrimitives.ReadInt32BigEndian(header[20..24]) != manifest.CanvasHeight)
            throw new InvalidDataException("Sheet PNG dimensions or format do not match the manifest.");
        input.Position = 0;
        var canvas = ImageImporter.Read(input, cancellationToken, MaxPixels);
        var images = new RgbaImage[frames.Count];
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            var pixels = new byte[checked(frame.Width * frame.Height * 4)];
            for (var row = 0; row < frame.Height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var offset = ((frame.Y + row) * canvas.Width + frame.X) * 4;
                canvas.Pixels.AsSpan(offset, frame.Width * 4).CopyTo(pixels.AsSpan(row * frame.Width * 4));
            }
            images[i] = new(frame.Width, frame.Height, pixels);
        }

        var palette = manifest.Palette.Select(color => new Rgb24(color.R, color.G, color.B)).ToImmutableArray();
        ImmutableArray<SpriteFrame> mapped;
        try { mapped = PaletteQuantizer.Map(images, palette, manifest.TextureFormat, cancellationToken: cancellationToken); }
        catch (ArgumentException error) { throw new InvalidDataException("Sheet pixels do not match the texture mode.", error); }
        var index = 0;
        var entries = ImmutableArray.CreateBuilder<FrameEntry>(manifest.Entries.Length);
        foreach (var entry in manifest.Entries)
        {
            var restored = ImmutableArray.CreateBuilder<SpriteFrame>(entry.Frames.Length);
            foreach (var frame in entry.Frames)
                restored.Add(mapped[index++] with { OriginX = frame.OriginX, OriginY = frame.OriginY });
            entries.Add(entry.Intervals is null
                ? new SingleFrame(restored[0])
                : new FrameGroup(entry.Intervals.ToImmutableArray(), restored.MoveToImmutable()));
        }
        return new(manifest.Version, manifest.Orientation, manifest.TextureFormat, manifest.BoundingRadius,
            manifest.MaxWidth, manifest.MaxHeight, manifest.BeamLength, manifest.SyncType, palette,
            entries.MoveToImmutable());
    }

    private static FileStream OpenArtifact(string directory, string name)
    {
        var path = Path.Combine(directory, name);
        if ((File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            throw new InvalidDataException("Sheet artifacts must be regular files.");
        return new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    private static SheetManifest ReadManifest(string directory, CancellationToken cancellationToken)
    {
        using var input = OpenArtifact(directory, ManifestName);
        if (input.Length is < 1 or > MaxManifestBytes)
            throw new InvalidDataException("Invalid sheet manifest size.");
        var bytes = new byte[(int)input.Length];
        if (input.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false) != bytes.Length || input.ReadByte() != -1)
            throw new InvalidDataException("Sheet manifest size changed during reading.");
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return JsonSerializer.Deserialize<SheetManifest>(bytes, JsonOptions)
                ?? throw new InvalidDataException("Missing sheet manifest.");
        }
        catch (JsonException error) { throw new InvalidDataException("Invalid sheet manifest.", error); }
    }

    private static List<SheetFrame> ValidateManifest(SheetManifest manifest, CancellationToken cancellationToken)
    {
        if (manifest.Schema != 1 || manifest.Version != 2 ||
            !Enum.IsDefined(manifest.Orientation) || !Enum.IsDefined(manifest.TextureFormat) ||
            !Enum.IsDefined(manifest.SyncType) || !float.IsFinite(manifest.BoundingRadius) ||
            manifest.BoundingRadius < 0 || !float.IsFinite(manifest.BeamLength) || manifest.BeamLength < 0 ||
            manifest.MaxWidth is < 1 or > MaxDimension || manifest.MaxHeight is < 1 or > MaxDimension ||
            manifest.CanvasWidth is < 1 or > MaxDimension || manifest.CanvasHeight is < 1 or > MaxDimension ||
            (long)manifest.CanvasWidth * manifest.CanvasHeight > MaxPixels ||
            manifest.Palette is not { Length: >= 1 and <= 256 } ||
            (manifest.TextureFormat is SpriteTextureFormat.IndexAlpha or SpriteTextureFormat.AlphaTest &&
             manifest.Palette.Length != 256) ||
            manifest.Entries is not { Length: >= 1 and <= MaxFrames })
            throw new InvalidDataException("Invalid sheet metadata.");

        var frames = new List<SheetFrame>();
        foreach (var entry in manifest.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry?.Frames is not { Length: >= 1 } || entry.Frames.Length > MaxFrames - frames.Count ||
                (entry.Intervals?.Length ?? 1) != entry.Frames.Length)
                throw new InvalidDataException("Invalid sheet frame count.");
            if (entry.Intervals is { } intervals)
            {
                var previous = 0f;
                foreach (var interval in intervals)
                {
                    if (!float.IsFinite(interval) || interval <= previous)
                        throw new InvalidDataException("Invalid cumulative group interval.");
                    previous = interval;
                }
            }
            foreach (var frame in entry.Frames)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (frame.Width < 1 || frame.Width > manifest.MaxWidth ||
                    frame.Height < 1 || frame.Height > manifest.MaxHeight ||
                    frame.X < 0 || frame.X > manifest.CanvasWidth - frame.Width ||
                    frame.Y < 0 || frame.Y > manifest.CanvasHeight - frame.Height)
                    throw new InvalidDataException("A frame rectangle is outside the sheet bounds.");
                foreach (var existing in frames)
                {
                    if (frame.X < existing.X + existing.Width && existing.X < frame.X + frame.Width &&
                        frame.Y < existing.Y + existing.Height && existing.Y < frame.Y + frame.Height)
                        throw new InvalidDataException("Sheet frame rectangles overlap.");
                }
                frames.Add(frame);
            }
        }
        return frames;
    }

    private sealed record SheetManifest(int Schema, int Version, int CanvasWidth, int CanvasHeight,
        SpriteOrientation Orientation, SpriteTextureFormat TextureFormat, float BoundingRadius, int MaxWidth,
        int MaxHeight, float BeamLength, SpriteSyncType SyncType, SheetColor[] Palette, SheetEntry[] Entries);

    private sealed record SheetEntry(float[]? Intervals, SheetFrame[] Frames);
    [method: JsonConstructor]
    private readonly record struct SheetFrame(int X, int Y, int Width, int Height, int OriginX, int OriginY);

    [method: JsonConstructor]
    private readonly record struct SheetColor(byte R, byte G, byte B);
}
