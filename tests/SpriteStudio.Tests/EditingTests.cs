using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class EditingTests
{
    private static SpriteDocument Document(bool group = false) => SprDecoder.Read(new MemoryStream(SpriteFixture.Create(group: group)));

    [Fact]
    public void OriginAndPaletteEditsLeavePixelsAndOtherMetadataUntouched()
    {
        var original = Document(true);
        var changed = SpriteEdits.SetOrigin(original, 1, -12, 23);
        Assert.Equal(-12, changed.Flatten()[1].Frame.OriginX);
        Assert.Equal(23, changed.Flatten()[1].Frame.OriginY);
        Assert.Equal(original.Flatten()[1].Frame.Pixels, changed.Flatten()[1].Frame.Pixels);
        Assert.Same(original.FrameEntries[0], changed.FrameEntries[0]);
        Assert.Equal(original.Palette, changed.Palette);
        Assert.Equal(original.BoundingRadius, changed.BoundingRadius);
        var recolored = SpriteEdits.SetPaletteColor(changed, 2, new(7, 11, 19));
        Assert.Equal(new Rgb24(7, 11, 19), recolored.Palette[2]);
        Assert.Equal(changed.FrameEntries, recolored.FrameEntries);
        Assert.NotEqual(recolored.Palette[2], original.Palette[2]);
    }

    [Fact]
    public void GroupReorderMovesDurationsWithFramesAndDoesNotFlatten()
    {
        var original = Document(true);
        var changed = SpriteEdits.MoveFrame(original, 1, 1);
        var group = Assert.IsType<FrameGroup>(changed.FrameEntries[1]);
        Assert.Equal(original.Flatten()[2].Frame, group.Frames[0]);
        Assert.Equal(new[] { .375f, .5f }, group.Intervals);
        Assert.Same(original.FrameEntries[0], changed.FrameEntries[0]);
        Assert.Throws<InvalidOperationException>(() => SpriteEdits.MoveFrame(original, 1, -1));
    }

    [Fact]
    public void RemovalAndGroupingHaveExplicitBoundaries()
    {
        var original = Document();
        Assert.Throws<InvalidOperationException>(() => SpriteEdits.RemoveFrame(original, 0));
        var expanded = SpriteEdits.AppendFrames(original, [original.Flatten()[0].Frame]);
        var grouped = SpriteEdits.GroupFrames(expanded, 0, 2, .2f);
        var group = Assert.IsType<FrameGroup>(Assert.Single(grouped.FrameEntries));
        Assert.Equal(new[] { .2f, .4f }, group.Intervals);
        var singles = SpriteEdits.Ungroup(grouped, 0);
        Assert.All(singles.FrameEntries, entry => Assert.IsType<SingleFrame>(entry));
        Assert.Equal(original.Flatten()[0].Frame.Pixels, singles.Flatten()[1].Frame.Pixels);
        var one = SpriteEdits.RemoveFrame(grouped, 0);
        Assert.Single(Assert.IsType<FrameGroup>(Assert.Single(one.FrameEntries)).Frames);
    }

    [Fact]
    public void DurationEditRejectsUnrepresentableCumulativeTimes()
    {
        var original = Document(true);
        var changed = SpriteEdits.SetDuration(original, 1, .25f);
        Assert.Equal(new[] { .25f, .625f }, Assert.IsType<FrameGroup>(changed.FrameEntries[1]).Intervals);
        Assert.Throws<ArgumentOutOfRangeException>(() => SpriteEdits.SetDuration(original, 1, float.NaN));
        Assert.Throws<ArgumentException>(() => SpriteEdits.SetDuration(original, 1, float.MaxValue));
        Assert.Equal(new[] { .125f, .5f }, Assert.IsType<FrameGroup>(original.FrameEntries[1]).Intervals);
    }

    [Fact]
    public void UndoRedoAndSaveMarkerFollowSnapshotsAcrossBranches()
    {
        var original = Document();
        var session = new SpriteEditSession(original);
        var edited = SpriteEdits.SetOrigin(original, 0, 10, 20);
        session.Apply(edited);
        Assert.True(session.IsDirty);
        session.MarkSaved(edited);
        Assert.False(session.IsDirty);
        Assert.True(session.Undo());
        Assert.Same(original, session.Document);
        Assert.True(session.IsDirty);
        Assert.True(session.Redo());
        Assert.False(session.IsDirty);
        session.Undo();
        session.Apply(SpriteEdits.SetOrigin(original, 0, 30, 40));
        Assert.False(session.CanRedo);
        Assert.True(session.IsDirty);
    }

    [Fact]
    public void InvalidChangesCannotEnterHistoryAndHistoryIsBounded()
    {
        var original = Document();
        var session = new SpriteEditSession(original, maxHistoryEntries: 2);
        Assert.ThrowsAny<ArgumentException>(() => { session.Apply(original with { MaxWidth = 0 }); });
        Assert.False(session.CanUndo);
        Assert.Same(original, session.Document);
        for (var i = 1; i <= 4; i++) session.Apply(SpriteEdits.SetOrigin(session.Document, 0, i, 0));
        Assert.True(session.Undo()); Assert.True(session.Undo()); Assert.False(session.Undo());
        Assert.Equal(2, session.Document.Flatten()[0].Frame.OriginX);
    }

    [Fact]
    public async Task CancelledPreparationNeverChangesTheDocumentOrHistory()
    {
        var original = Document();
        var session = new SpriteEditSession(original);
        using var source = new CancellationTokenSource(); source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.ApplyAsync(doc => SpriteEdits.SetOrigin(doc, 0, 1, 2), source.Token));
        Assert.Same(original, session.Document);
        Assert.False(session.CanUndo);
    }

    [Fact]
    public void HistoryBudgetCountsSharedPixelsOnlyOnce()
    {
        var original = SpriteEdits.New(1024, 1024);
        var session = new SpriteEditSession(original, maxHistoryBytes: 512);
        session.Apply(SpriteEdits.SetOrigin(original, 0, 1, 2));
        session.Apply(SpriteEdits.SetOrigin(session.Document, 0, 3, 4));
        Assert.True(session.Undo()); Assert.True(session.Undo());
        Assert.Same(original, session.Document);
    }

    [Fact]
    public void ApplyingAnUnchangedDisplayedGroupDurationPreservesStoredBits()
    {
        var original = Document(true);
        var group = Assert.IsType<FrameGroup>(original.FrameEntries[1]) with
        {
            Intervals = [BitConverter.Int32BitsToSingle(0x216568c9), BitConverter.Int32BitsToSingle(0x21fe0835)]
        };
        original = original with { FrameEntries = original.FrameEntries.SetItem(1, group) };
        var displayedDuration = (float)original.Flatten()[2].DurationSeconds;
        var result = SpriteEdits.SetDuration(original, 2, displayedDuration);
        Assert.Same(original, result);
        Assert.Equal(0x21fe0835, BitConverter.SingleToInt32Bits(Assert.IsType<FrameGroup>(result.FrameEntries[1]).Intervals[1]));
    }
}
