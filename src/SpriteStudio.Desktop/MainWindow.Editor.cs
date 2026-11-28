using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Imaging;

namespace SpriteStudio.Desktop;

public sealed partial class MainWindow
{
    private bool closingApproved;
    private bool closingPromptRunning;

    public async Task<bool> NewDocumentAsync()
    {
        if (!await CanLeaveDocumentAsync()) return false;
        var created = await ViewModel.NewDocumentAsync();
        if (created) PreviewSurface.Fit();
        return created;
    }

    private async void NewClicked(object? sender, RoutedEventArgs e) => await NewDocumentAsync();
    private async void SaveSpriteClicked(object? sender, RoutedEventArgs e) => await SaveCurrentAsync(false);
    private async void SaveAsClicked(object? sender, RoutedEventArgs e) => await SaveCurrentAsync(true);
    private void UndoClicked(object? sender, RoutedEventArgs e) => ViewModel.UndoEdit();
    private void RedoClicked(object? sender, RoutedEventArgs e) => ViewModel.RedoEdit();

    private async Task<bool> SaveCurrentAsync(bool saveAs)
    {
        if (!ViewModel.CanSave || ViewModel.Current is null) return false;
        if (!saveAs && ViewModel.Current.SourcePath.Length != 0)
            return await ViewModel.SaveSpriteAsync(ViewModel.Current.SourcePath, true);
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = ViewModel.Strings["SaveAs"], DefaultExtension = "spr", SuggestedFileName = ViewModel.FileName,
                ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType(ViewModel.Strings["SpriteFiles"]) { Patterns = ["*.spr"] }]
            });
            return file?.TryGetLocalPath() is { } path && await ViewModel.SaveSpriteAsync(path, File.Exists(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        { ViewModel.ReportError(new IOException(ViewModel.Strings["SaveFailed"])); return false; }
    }

    private async Task<bool> CanLeaveDocumentAsync()
    {
        if (ViewModel.IsBusy) return false;
        ViewModel.CaptureExportSelection();
        if (!ViewModel.IsDirty) return true;
        return await EditorDialogs.UnsavedAsync(this, ViewModel.Strings, ViewModel.FileName) switch
        {
            UnsavedChoice.Discard => true,
            UnsavedChoice.Save => await SaveCurrentAsync(false),
            _ => false
        };
    }

    private async void OnEditorClosing(object? sender, WindowClosingEventArgs e)
    {
        if (closingApproved || (!ViewModel.IsDirty && !ViewModel.IsBusy)) return;
        e.Cancel = true;
        if (closingPromptRunning) return;
        closingPromptRunning = true;
        try
        {
            ViewModel.Cancel(); await ViewModel.WaitForIdleAsync();
            if (await CanLeaveDocumentAsync()) { closingApproved = true; Close(); }
        }
        finally { closingPromptRunning = false; }
    }

    private async void ImportClicked(object? sender, RoutedEventArgs e) => await ChooseImagesAsync(false);
    private async void ReplaceImageClicked(object? sender, RoutedEventArgs e) => await ChooseImagesAsync(true);
    private async Task ChooseImagesAsync(bool replace)
    {
        if (ViewModel.IsBusy || (replace && !ViewModel.CanInteract)) return;
        ViewModel.CaptureExportSelection();
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new()
            {
                Title = ViewModel.Strings[replace ? "ReplaceImage" : "ImportImages"], AllowMultiple = !replace,
                FileTypeFilter = [new FilePickerFileType(ViewModel.Strings["ImageFiles"]) { Patterns = ["*.png", "*.bmp", "*.gif", "*.webp"] }]
            });
            var paths = files.Select(file => file.TryGetLocalPath()).OfType<string>().ToArray();
            if (paths.Length != 0) await ImportFilesAsync(paths, replace);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        { ViewModel.ReportError(new IOException(ViewModel.Strings["EditFailed"])); }
    }

    private async Task ImportFilesAsync(IReadOnlyList<string> paths, bool replace)
    {
        var images = await ViewModel.ReadImagesAsync(paths);
        if (images.IsEmpty) return;
        await ReviewImportAsync(images, replace, paths.Select(Path.GetFileName).ToArray());
    }

    private async void RegeneratePaletteClicked(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.CanInteract) await ReviewImportAsync([], false);
    }

    private async Task ReviewImportAsync(IReadOnlyList<RgbaImage> images, bool replace, IReadOnlyList<string?>? names = null)
    {
        var document = ViewModel.Current?.Document;
        var index = Math.Max(0, ViewModel.SelectedFrameIndex);
        ViewModel.CaptureExportSelection();
        var context = new ImportDialogContext(document is not null, document?.TextureFormat ?? SpriteTextureFormat.AlphaTest, images.Count,
            RegenerateOnly: document is not null && images.Count == 0,
            ExistingTint: document?.Palette.Length == 256 ? document.Palette[255] : null,
            Sources: images.Select((image, i) => new ImportSource(names?[i] ?? (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), image)).ToArray());
        var choice = await EditorDialogs.ImportAsync(this, ViewModel.Strings, context, (options, imageIndex, token) =>
            SpriteImportService.PreviewAsync(document, images, Settings(options), replace, index, token, imageIndex));
        if (choice is not null && ReferenceEquals(document, ViewModel.Current?.Document))
        {
            if (await ViewModel.ImportImagesAsync(images, Settings(choice), replace)) PreviewSurface.Fit();
        }
        static SpriteImportSettings Settings(ImportChoice choice) => new(choice.Format, choice.KeepPalette, choice.AlphaThreshold, choice.Tint,
            choice.ColorKey, choice.LuminanceAlpha);
    }

    private async void DeleteFrameClicked(object? sender, RoutedEventArgs e)
    {
        var index = ViewModel.SelectedFrameIndex;
        if (ViewModel.CanInteract) await ViewModel.EditAsync(doc => SpriteEdits.RemoveFrame(doc, index));
    }
    private async void FrameUpClicked(object? sender, RoutedEventArgs e)
    { await ViewModel.MoveFrameAsync(-1); }
    private async void FrameDownClicked(object? sender, RoutedEventArgs e)
    { await ViewModel.MoveFrameAsync(1); }
    private async void EntryUpClicked(object? sender, RoutedEventArgs e)
    { await ViewModel.MoveFrameAsync(-1, true); }
    private async void EntryDownClicked(object? sender, RoutedEventArgs e)
    { await ViewModel.MoveFrameAsync(1, true); }

    private async void HeaderClicked(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanInteract || ViewModel.Current is not { Document: var doc }) return;
        ViewModel.CaptureExportSelection();
        var change = await EditorDialogs.HeaderAsync(this, ViewModel.Strings, doc);
        if (change is not null && ReferenceEquals(doc, ViewModel.Current?.Document))
            await ViewModel.EditAsync(current => SpriteEdits.SetHeader(current, change.Orientation, change.Format, change.Radius, change.Beam, change.Sync));
    }

    private async void FramePropertiesClicked(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanInteract || ViewModel.Current is not { Document: var doc }) return;
        ViewModel.CaptureExportSelection();
        var index = ViewModel.SelectedFrameIndex;
        var change = await EditorDialogs.FrameAsync(this, ViewModel.Strings, doc, index);
        if (change is not null && ReferenceEquals(doc, ViewModel.Current?.Document))
            await ViewModel.EditAsync(current =>
            {
                var next = SpriteEdits.SetOrigin(current, index, change.OriginX, change.OriginY);
                return change.DurationSeconds is { } seconds ? SpriteEdits.SetDuration(next, index, seconds) : next;
            });
    }

    private async void PaletteClicked(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanInteract || ViewModel.Current is not { Document: var doc }) return;
        ViewModel.CaptureExportSelection();
        var change = await EditorDialogs.PaletteAsync(this, ViewModel.Strings, doc);
        if (change is not null && ReferenceEquals(doc, ViewModel.Current?.Document))
            await ViewModel.EditAsync(current => SpriteEdits.SetPaletteColor(current, change.Index, change.Color));
    }

    private async void GroupClicked(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanInteract || ViewModel.Current is not { Document: var doc }) return;
        ViewModel.CaptureExportSelection();
        var index = ViewModel.SelectedFrameIndex;
        var reference = doc.Flatten()[index];
        var count = 0;
        for (var i = reference.EntryIndex; i < doc.FrameEntries.Length && doc.FrameEntries[i] is SingleFrame; i++) count++;
        if (count < 2) { ViewModel.ReportError(new ArgumentException(ViewModel.Strings["EditorInvalidNumbers"])); return; }
        var change = await EditorDialogs.GroupAsync(this, ViewModel.Strings, count);
        if (change is not null && ReferenceEquals(doc, ViewModel.Current?.Document))
            await ViewModel.EditAsync(current => SpriteEdits.GroupFrames(current, index, change.Count, change.DurationSeconds));
    }

    private async void UngroupClicked(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanInteract || ViewModel.Current is not { Document: var doc }) return;
        ViewModel.CaptureExportSelection(); var index = ViewModel.SelectedFrameIndex;
        if (await EditorDialogs.ConfirmAsync(this, ViewModel.Strings, ViewModel.Strings["UngroupWarning"]) && ReferenceEquals(doc, ViewModel.Current?.Document))
            await ViewModel.EditAsync(current => SpriteEdits.Ungroup(current, index));
    }

    private static bool IsEditingText(object? source)
        => source is Avalonia.Visual visual && (visual is TextBox or NumericUpDown or ComboBox || visual.FindAncestorOfType<TextBox>() is not null ||
            visual.FindAncestorOfType<NumericUpDown>() is not null || visual.FindAncestorOfType<ComboBox>() is not null);
}
