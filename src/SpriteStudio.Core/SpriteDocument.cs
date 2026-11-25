using System.Collections.Immutable;

namespace SpriteStudio.Core;

public enum SpriteOrientation { ParallelUpright, FacingUpright, Parallel, Oriented, ParallelOriented }
public enum SpriteTextureFormat { Normal, Additive, IndexAlpha, AlphaTest }
public enum SpriteSyncType { Synchronized, Random }
public readonly record struct Rgb24(byte R, byte G, byte B);

public sealed record SpriteFrame(int OriginX, int OriginY, int Width, int Height, ImmutableArray<byte> Pixels);
public abstract record FrameEntry;
public sealed record SingleFrame(SpriteFrame Frame) : FrameEntry;
public sealed record FrameGroup(ImmutableArray<float> Intervals, ImmutableArray<SpriteFrame> Frames) : FrameEntry;
public sealed record FrameReference(int Index, int EntryIndex, int? GroupIndex, SpriteFrame Frame, double DurationSeconds);

public sealed record SpriteDocument(
    int Version, SpriteOrientation Orientation, SpriteTextureFormat TextureFormat,
    float BoundingRadius, int MaxWidth, int MaxHeight, float BeamLength,
    SpriteSyncType SyncType, ImmutableArray<Rgb24> Palette, ImmutableArray<FrameEntry> FrameEntries)
{
    /// <summary>Viewer order: entries in file order, then group children in file order. Singles have no stored FPS.</summary>
    public ImmutableArray<FrameReference> Flatten(double singleFramesPerSecond = 10)
    {
        if (!double.IsFinite(singleFramesPerSecond) || singleFramesPerSecond is < 0.1 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(singleFramesPerSecond));
        var result = ImmutableArray.CreateBuilder<FrameReference>();
        for (var entryIndex = 0; entryIndex < FrameEntries.Length; entryIndex++)
        {
            switch (FrameEntries[entryIndex])
            {
                case SingleFrame single:
                    result.Add(new(result.Count, entryIndex, null, single.Frame, 1 / singleFramesPerSecond));
                    break;
                case FrameGroup group:
                    for (var i = 0; i < group.Frames.Length; i++)
                        result.Add(new(result.Count, entryIndex, i, group.Frames[i],
                            (double)group.Intervals[i] - (i == 0 ? 0 : group.Intervals[i - 1])));
                    break;
            }
        }
        return result.ToImmutable();
    }
}
