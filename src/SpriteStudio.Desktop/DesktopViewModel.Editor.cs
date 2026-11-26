using System.Collections.Immutable;
using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Imaging;

namespace SpriteStudio.Desktop;

public sealed partial class DesktopViewModel
{
    private SpriteEditSession? editor;
    private CancellationTokenSource? editing;
    private TaskCompletionSource? idleSignal;
    public bool IsDirty => editor?.IsDirty ?? false;
    public bool CanUndo => CanInteract && (editor?.CanUndo ?? false);
    public bool CanRedo => CanInteract && (editor?.CanRedo ?? false);
    public bool CanSave => CanInteract;
    public bool CanDeleteFrame => CanInteract && FrameCount > 1;
    public bool CanMoveFrameUp => CanMoveFrame(-1);
    public bool CanMoveFrameDown => CanMoveFrame(1);
    public bool CanStartDocument => !IsBusy;
    public string WindowTitle => (IsDirty ? "* " : "") + (HasDocument ? FileName + " — " : "") + "GoldSrc Sprite Studio";
    public Task WaitForIdleAsync() => idleSignal?.Task ?? Task.CompletedTask;

    private bool CanMoveFrame(int direction)
    {
        if (!CanInteract || (uint)SelectedFrameIndex >= (uint)frames.Length || Current is null) return false;
        var reference = frames[SelectedFrameIndex];
        if (reference.GroupIndex is { } child && Current.Document.FrameEntries[reference.EntryIndex] is FrameGroup group)
            return (uint)(child + direction) < (uint)group.Frames.Length;
        return (uint)(reference.EntryIndex + direction) < (uint)Current.Document.FrameEntries.Length;
    }

    public Task<bool> NewDocumentAsync(CancellationToken cancellationToken = default)
        => RunEditorAsync(async token =>
        {
            var version = ++openVersion;
            var document = await Task.Run(() => SpriteEdits.New(), token);
            return await AdoptNewAsync(new("", document), new(document, initiallySaved: false), version, token);
        }, "NewSprite", cancellationToken);

    public Task<bool> EditAsync(Func<SpriteDocument, SpriteDocument> edit, CancellationToken cancellationToken = default)
        => EditCoreAsync((document, _) => edit(document), null, cancellationToken);

    private Task<bool> EditCoreAsync(Func<SpriteDocument, CancellationToken, SpriteDocument> edit,
        Func<SpriteDocument, int>? select, CancellationToken cancellationToken)
        => RunEditorAsync(async token =>
        {
            var session = editor;
            var source = Current;
            if (session is null || source is null) return false;
            var applied = await session.ApplyAsync(document => edit(document, token), token);
            if (!applied || disposed || !ReferenceEquals(editor, session)) return false;
            PublishEdit(source with { Document = session.Document });
            if (select is not null) SelectedFrameIndex = Math.Clamp(select(session.Document), 0, FrameCount - 1);
            return true;
        }, "ApplyingEdit", cancellationToken);

    public Task<bool> MoveFrameAsync(int direction, bool wholeEntry = false, CancellationToken cancellationToken = default)
    {
        if (!CanInteract || Current is null) return Task.FromResult(false);
        var index = SelectedFrameIndex;
        var reference = frames[index];
        var insideGroup = reference.GroupIndex is not null && !wholeEntry;
        var entry = reference.EntryIndex + (insideGroup ? 0 : direction);
        var child = insideGroup ? reference.GroupIndex + direction : reference.GroupIndex;
        return EditCoreAsync((doc, _) => wholeEntry ? SpriteEdits.MoveEntry(doc, index, direction) : SpriteEdits.MoveFrame(doc, index, direction),
            doc => doc.Flatten().Single(frame => frame.EntryIndex == entry && frame.GroupIndex == child).Index, cancellationToken);
    }

    public void UndoEdit()
    {
        if (!CanUndo || editor is null || Current is null) return;
        Pause(); editor.Undo(); PublishEdit(Current with { Document = editor.Document });
    }

    public void RedoEdit()
    {
        if (!CanRedo || editor is null || Current is null) return;
        Pause(); editor.Redo(); PublishEdit(Current with { Document = editor.Document });
    }

    public Task<bool> SaveSpriteAsync(string path, bool overwrite, CancellationToken cancellationToken = default)
        => RunEditorAsync(async token =>
        {
            var session = editor;
            var source = Current;
            if (session is null || source is null) return false;
            var saved = await new SpriteSaveService().SaveAsync(source, path, overwrite, token);
            // A completed rename remains a successful save even if cancel arrives just after the commit point.
            if (disposed || !ReferenceEquals(editor, session) || !ReferenceEquals(Current?.Document, source.Document)) return false;
            session.MarkSaved(source.Document); Current = saved; RefreshEditor(); return true;
        }, "SavingSprite", cancellationToken);

    public async Task<ImmutableArray<RgbaImage>> ReadImagesAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken = default)
    {
        ImmutableArray<RgbaImage> images = [];
        await RunEditorAsync(async token => { images = await SpriteImportService.LoadAsync(paths, token); return true; }, "ImportingImages", cancellationToken);
        return images;
    }

    public Task<bool> ImportImagesAsync(IReadOnlyList<RgbaImage> images, SpriteImportSettings settings,
        bool replaceSelected = false, CancellationToken cancellationToken = default)
    {
        if (Current is not null)
        {
            var selected = SelectedFrameIndex;
            var target = replaceSelected || images.Count == 0 ? selected : FrameCount;
            return EditCoreAsync((doc, token) => SpriteImportService.Build(doc, images, settings, replaceSelected, selected, token), _ => target, cancellationToken);
        }
        return RunEditorAsync(async token =>
        {
            var version = ++openVersion;
            var document = await Task.Run(() => SpriteImportService.Build(null, images, settings, false, 0, token), token);
            var session = await Task.Run(() => new SpriteEditSession(document, initiallySaved: false), token);
            return await AdoptNewAsync(new("", document), session, version, token);
        }, "ImportingImages", cancellationToken);
    }

    private async Task<bool> AdoptNewAsync(OpenedSprite sprite, SpriteEditSession session, int version, CancellationToken token)
    {
        var nextFrames = sprite.Document.Flatten((double)SingleFps);
        var settings = PreviewSettings;
        var image = await renderFrame(sprite.Document, nextFrames[0].Frame, settings, token);
        token.ThrowIfCancellationRequested();
        if (disposed || version != openVersion) return false;
        ++renderVersion; rendering?.Cancel(); pendingRender = null;
        editor = session; frames = nextFrames; Current = sprite;
        BuildClock(); RebuildFrameLabels();
        suppressSelection = true; SelectedFrameIndex = 0; suppressSelection = false;
        PreviewFrame = nextFrames[0].Frame; RenderedSettings = settings; PreviewImage = image;
        RefreshSelection(); RefreshEditor();
        if (settings != PreviewSettings) QueueRender();
        return true;
    }

    private void PublishEdit(OpenedSprite sprite)
    {
        Pause();
        var selection = SelectedFrameIndex;
        ++renderVersion; rendering?.Cancel(); pendingRender = null;
        Current = sprite; frames = sprite.Document.Flatten((double)SingleFps);
        BuildClock(); RebuildFrameLabels();
        suppressSelection = true; SelectedFrameIndex = Math.Clamp(selection, 0, frames.Length - 1); suppressSelection = false;
        clock!.Seek(SelectedFrameIndex);
        RefreshSelection(); RefreshEditor(); QueueRender();
        Status = Strings[IsDirty ? "Modified" : "Ready"];
    }

    private async Task<bool> RunEditorAsync(Func<CancellationToken, Task<bool>> action, string status, CancellationToken cancellationToken)
    {
        if (disposed || IsBusy) return false;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        editing = source; ChangeBusy(1); Pause(); ErrorMessage = ""; Status = Strings[status];
        try
        {
            var success = await action(source.Token);
            if (!disposed) { RefreshEditor(); Status = Strings[IsDirty ? "Modified" : "Ready"]; }
            return success;
        }
        catch (OperationCanceledException) { if (!disposed) Status = Strings["Cancelled"]; return false; }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            if (!disposed)
            {
                var key = status switch
                {
                    "SavingSprite" => "SaveFailed", "ExportSheet" => "SheetExportFailed", "ImportSheet" => "SheetImportFailed",
                    "ImportQuake" => "QuakeImportFailed", "BatchExport" => "BatchFailed", _ => "EditFailed"
                };
                ErrorMessage = Strings["Error"] + "\n" + Strings[key];
                Status = Strings["Ready"];
            }
            return false;
        }
        finally { if (ReferenceEquals(editing, source)) editing = null; if (!disposed) ChangeBusy(-1); }
    }

    private void RefreshEditor()
    {
        OnPropertyChanged(nameof(IsDirty)); OnPropertyChanged(nameof(CanUndo)); OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(CanSave)); OnPropertyChanged(nameof(CanStartDocument)); OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(CanDeleteFrame)); OnPropertyChanged(nameof(CanMoveFrameUp)); OnPropertyChanged(nameof(CanMoveFrameDown));
    }

    partial void OnCurrentChanged(OpenedSprite? value) { _ = value; RefreshEditor(); }
    partial void OnIsBusyChanged(bool value) { _ = value; RefreshEditor(); }
}
