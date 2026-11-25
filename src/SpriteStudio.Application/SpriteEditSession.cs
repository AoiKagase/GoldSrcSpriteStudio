using System.Collections.Immutable;
using System.Runtime.InteropServices;
using SpriteStudio.Core;
using SpriteStudio.Formats;

namespace SpriteStudio.Application;

/// <summary>Bounded immutable history. The saved snapshot remains a stable dirty marker.</summary>
public sealed class SpriteEditSession
{
    private readonly List<SpriteDocument> undo = [];
    private readonly List<SpriteDocument> redo = [];
    private readonly long maxHistoryBytes;
    private readonly int maxHistoryEntries;
    private SpriteDocument? saved;
    public SpriteDocument Document { get; private set; }
    public bool IsDirty => !ReferenceEquals(Document, saved);
    public bool CanUndo => undo.Count != 0;
    public bool CanRedo => redo.Count != 0;

    public SpriteEditSession(SpriteDocument document, bool initiallySaved = true, long maxHistoryBytes = 128L * 1024 * 1024, int maxHistoryEntries = 100)
    {
        if (maxHistoryBytes < 0 || maxHistoryEntries < 0) throw new ArgumentOutOfRangeException(nameof(maxHistoryBytes));
        Validate(document);
        Document = document; saved = initiallySaved ? document : null;
        this.maxHistoryBytes = maxHistoryBytes; this.maxHistoryEntries = maxHistoryEntries;
    }

    public void Apply(SpriteDocument document)
    {
        Validate(document);
        Commit(document);
    }

    public async Task<bool> ApplyAsync(Func<SpriteDocument, SpriteDocument> edit, CancellationToken cancellationToken = default)
    {
        var original = Document;
        var next = await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = edit(original); Validate(result); return result;
        }, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(original, Document)) throw new InvalidOperationException("The document changed during edit preparation.");
        if (ReferenceEquals(next, Document)) return false;
        Commit(next); return true;
    }

    private void Commit(SpriteDocument document)
    {
        if (ReferenceEquals(document, Document)) return;
        undo.Add(Document); redo.Clear(); Document = document;
        Trim();
    }

    public bool Undo()
    {
        if (!CanUndo) return false;
        redo.Add(Document); Document = undo[^1]; undo.RemoveAt(undo.Count - 1); Trim(); return true;
    }

    public bool Redo()
    {
        if (!CanRedo) return false;
        undo.Add(Document); Document = redo[^1]; redo.RemoveAt(redo.Count - 1); Trim(); return true;
    }

    public void MarkSaved(SpriteDocument document) { saved = document; Trim(); }

    private static void Validate(SpriteDocument document)
    {
        try { SprEncoder.Validate(document); }
        catch (SpriteFormatException error) { throw new ArgumentException("The edit would produce an invalid SPR document.", nameof(document), error); }
    }

    private void Trim()
    {
        while (undo.Count + redo.Count > maxHistoryEntries || ExtraHistoryBytes() > maxHistoryBytes)
        {
            if (undo.Count > 0) undo.RemoveAt(0);
            else if (redo.Count > 0) redo.RemoveAt(0);
            else break;
        }
    }

    private long ExtraHistoryBytes()
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Count(Document); if (saved is not null) Count(saved);
        long total = 0;
        foreach (var document in undo.Concat(redo)) total += Count(document);
        return total;

        long Array<T>(ImmutableArray<T> array, int elementBytes)
        {
            var backing = ImmutableCollectionsMarshal.AsArray(array);
            return backing is not null && seen.Add(backing) ? 32L + (long)array.Length * elementBytes : 0;
        }
        long Count(SpriteDocument document)
        {
            if (!seen.Add(document)) return 0;
            long bytes = 128 + Array(document.Palette, 3) + Array(document.FrameEntries, 8);
            foreach (var entry in document.FrameEntries)
            {
                if (!seen.Add(entry)) continue;
                bytes += 32;
                var frames = entry is FrameGroup group ? group.Frames : [((SingleFrame)entry).Frame];
                if (entry is FrameGroup g) bytes += Array(g.Frames, 8) + Array(g.Intervals, 4);
                foreach (var frame in frames)
                    if (seen.Add(frame)) bytes += 64 + Array(frame.Pixels, 1);
            }
            return bytes;
        }
    }
}
