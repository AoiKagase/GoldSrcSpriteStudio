using System.Collections.Immutable;
using SpriteStudio.Core;

namespace SpriteStudio.Application;

/// <summary>Explicit indexed edits. Unchanged arrays and metadata remain shared.</summary>
public static class SpriteEdits
{
    public static SpriteDocument SetOrigin(SpriteDocument document, int index, int x, int y)
    {
        var frame = document.Flatten()[index].Frame;
        return frame.OriginX == x && frame.OriginY == y ? document : ReplaceFrame(document, index, frame with { OriginX = x, OriginY = y });
    }

    public static SpriteDocument SetPaletteColor(SpriteDocument document, int index, Rgb24 color)
    {
        if ((uint)index >= (uint)document.Palette.Length) throw new ArgumentOutOfRangeException(nameof(index));
        return document.Palette[index] == color ? document : document with { Palette = document.Palette.SetItem(index, color) };
    }

    public static SpriteDocument SetHeader(SpriteDocument document, SpriteOrientation orientation, SpriteTextureFormat format,
        float radius, float beam, SpriteSyncType sync)
        => document.Orientation == orientation && document.TextureFormat == format && document.BoundingRadius == radius &&
            document.BeamLength == beam && document.SyncType == sync ? document :
            document with { Orientation = orientation, TextureFormat = format, BoundingRadius = radius, BeamLength = beam, SyncType = sync };

    public static SpriteDocument AppendFrames(SpriteDocument document, IEnumerable<SpriteFrame> frames)
    {
        var added = frames.Select(frame => (FrameEntry)new SingleFrame(frame)).ToImmutableArray();
        if (added.IsEmpty) return document;
        return ExpandBounds(document with { FrameEntries = document.FrameEntries.AddRange(added) });
    }

    public static SpriteDocument ReplaceFrame(SpriteDocument document, int index, SpriteFrame frame)
    {
        var (entryIndex, childIndex) = Locate(document, index);
        var entry = document.FrameEntries[entryIndex];
        var replacement = entry is FrameGroup group
            ? (FrameEntry)(group with { Frames = group.Frames.SetItem(childIndex, frame) }) : new SingleFrame(frame);
        return ExpandBounds(document with { FrameEntries = document.FrameEntries.SetItem(entryIndex, replacement) });
    }

    public static SpriteDocument RemoveFrame(SpriteDocument document, int index)
    {
        if (document.Flatten().Length == 1) throw new InvalidOperationException("The last frame cannot be removed.");
        var (entryIndex, childIndex) = Locate(document, index);
        var entries = document.FrameEntries;
        if (entries[entryIndex] is FrameGroup group && group.Frames.Length > 1)
        {
            var durations = Durations(group).ToList();
            durations.RemoveAt(childIndex);
            entries = entries.SetItem(entryIndex, new FrameGroup(Intervals(durations), group.Frames.RemoveAt(childIndex)));
        }
        else entries = entries.RemoveAt(entryIndex);
        return document with { FrameEntries = entries };
    }

    public static SpriteDocument MoveFrame(SpriteDocument document, int index, int direction)
    {
        CheckDirection(direction);
        var (entryIndex, childIndex) = Locate(document, index);
        if (document.FrameEntries[entryIndex] is not FrameGroup group) return MoveEntry(document, index, direction);
        var target = childIndex + direction;
        if ((uint)target >= (uint)group.Frames.Length) throw new InvalidOperationException("A frame cannot cross its group boundary implicitly.");
        var frames = group.Frames.ToArray();
        (frames[childIndex], frames[target]) = (frames[target], frames[childIndex]);
        var durations = Durations(group);
        (durations[childIndex], durations[target]) = (durations[target], durations[childIndex]);
        return document with { FrameEntries = document.FrameEntries.SetItem(entryIndex, new FrameGroup(Intervals(durations), [.. frames])) };
    }

    public static SpriteDocument MoveEntry(SpriteDocument document, int index, int direction)
    {
        CheckDirection(direction);
        var (entry, _) = Locate(document, index);
        var target = entry + direction;
        if ((uint)target >= (uint)document.FrameEntries.Length) throw new InvalidOperationException("The entry is already at the boundary.");
        var entries = document.FrameEntries.ToArray();
        (entries[entry], entries[target]) = (entries[target], entries[entry]);
        return document with { FrameEntries = [.. entries] };
    }

    public static SpriteDocument GroupFrames(SpriteDocument document, int startIndex, int count, float duration)
    {
        CheckDuration(duration);
        var (entry, child) = Locate(document, startIndex);
        if (count < 2 || child >= 0 || count > document.FrameEntries.Length - entry)
            throw new ArgumentException("Choose at least two consecutive single frames.");
        var frames = new List<SpriteFrame>(count);
        for (var i = entry; i < entry + count; i++)
            if (document.FrameEntries[i] is SingleFrame single) frames.Add(single.Frame);
            else throw new ArgumentException("Grouping cannot silently absorb another group.");
        var group = new FrameGroup(Intervals(Enumerable.Repeat((double)duration, count)), [.. frames]);
        return document with { FrameEntries = document.FrameEntries.RemoveRange(entry, count).Insert(entry, group) };
    }

    public static SpriteDocument Ungroup(SpriteDocument document, int index)
    {
        var (entry, _) = Locate(document, index);
        if (document.FrameEntries[entry] is not FrameGroup group) throw new ArgumentException("Choose a group.");
        return document with { FrameEntries = document.FrameEntries.RemoveAt(entry).InsertRange(entry, group.Frames.Select(frame => (FrameEntry)new SingleFrame(frame))) };
    }

    public static SpriteDocument SetDuration(SpriteDocument document, int index, float duration)
    {
        CheckDuration(duration);
        var (entry, child) = Locate(document, index);
        if (document.FrameEntries[entry] is not FrameGroup group) throw new ArgumentException("Single frames have no stored duration.");
        var durations = Durations(group);
        if ((float)durations[child] == duration) return document;
        durations[child] = duration;
        return document with { FrameEntries = document.FrameEntries.SetItem(entry, group with { Intervals = Intervals(durations) }) };
    }

    public static SpriteDocument ReplaceAllPixels(SpriteDocument document, ImmutableArray<Rgb24> palette, IReadOnlyList<SpriteFrame> mapped)
    {
        if (mapped.Count != document.Flatten().Length) throw new ArgumentException("Frame count must be preserved.");
        var entries = document.FrameEntries.ToBuilder();
        var index = 0;
        SpriteFrame Replace(SpriteFrame original)
        {
            var frame = mapped[index++];
            return frame with { OriginX = original.OriginX, OriginY = original.OriginY };
        }
        for (var i = 0; i < entries.Count; i++)
            entries[i] = entries[i] is FrameGroup group
                ? group with { Frames = [.. group.Frames.Select(Replace)] }
                : new SingleFrame(Replace(((SingleFrame)entries[i]).Frame));
        return ExpandBounds(document with { Palette = palette, FrameEntries = entries.ToImmutable() });
    }

    public static SpriteDocument New(int width = 16, int height = 16)
    {
        if (width is < 1 or > 4096 || height is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(width));
        var palette = Enumerable.Range(0, 256).Select(i => new Rgb24((byte)i, (byte)i, (byte)i)).ToImmutableArray().SetItem(255, new(0, 0, 255));
        var frame = new SpriteFrame(-width / 2, height / 2, width, height, [.. Enumerable.Repeat((byte)255, checked(width * height))]);
        return new(2, SpriteOrientation.Parallel, SpriteTextureFormat.AlphaTest, Radius(width, height), width, height, 0,
            SpriteSyncType.Synchronized, palette, [new SingleFrame(frame)]);
    }

    private static SpriteDocument ExpandBounds(SpriteDocument document)
    {
        var frames = document.Flatten();
        var width = Math.Max(document.MaxWidth, frames.Max(frame => frame.Frame.Width));
        var height = Math.Max(document.MaxHeight, frames.Max(frame => frame.Frame.Height));
        return width == document.MaxWidth && height == document.MaxHeight ? document :
            document with { MaxWidth = width, MaxHeight = height, BoundingRadius = Math.Max(document.BoundingRadius, Radius(width, height)) };
    }

    private static float Radius(int width, int height) => (float)Math.Sqrt((double)width * width / 4 + (double)height * height / 4);
    private static void CheckDirection(int direction) { if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction)); }
    private static void CheckDuration(float duration) { if (!float.IsFinite(duration) || duration <= 0) throw new ArgumentOutOfRangeException(nameof(duration)); }

    private static (int Entry, int Child) Locate(SpriteDocument document, int index)
    {
        if (index < 0) throw new ArgumentOutOfRangeException(nameof(index));
        for (var i = 0; i < document.FrameEntries.Length; i++)
        {
            var count = document.FrameEntries[i] is FrameGroup group ? group.Frames.Length : 1;
            if (index < count) return (i, document.FrameEntries[i] is FrameGroup ? index : -1);
            index -= count;
        }
        throw new ArgumentOutOfRangeException(nameof(index));
    }

    private static double[] Durations(FrameGroup group)
        => group.Intervals.Select((end, i) => (double)end - (i == 0 ? 0 : group.Intervals[i - 1])).ToArray();

    private static ImmutableArray<float> Intervals(IEnumerable<double> durations)
    {
        var intervals = ImmutableArray.CreateBuilder<float>();
        double sum = 0;
        float previous = 0;
        foreach (var duration in durations)
        {
            sum += duration;
            var next = (float)sum;
            if (!double.IsFinite(duration) || duration <= 0 || !float.IsFinite(next) || next <= previous)
                throw new ArgumentException("Durations must remain finite and strictly increasing in SPR float32 precision.");
            intervals.Add(next); previous = next;
        }
        return intervals.ToImmutable();
    }
}
