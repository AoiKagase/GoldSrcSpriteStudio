using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;

namespace SpriteStudio.Desktop;

public sealed partial class MainWindow
{
    private async void BrowseFolderClicked(object? sender, RoutedEventArgs e)
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = ViewModel.Strings["ChooseFolder"], AllowMultiple = false });
            if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } path) return;
            this.FindControl<TabControl>("NavigationTabs")!.SelectedIndex = 1;
            await ViewModel.Browser.ScanAsync(path);
        }
        catch (Exception error) when (IsLibraryError(error)) { LibraryError("LibraryFailed"); }
    }
    private void CancelLibraryClicked(object? sender, RoutedEventArgs e) => ViewModel.Browser.Cancel();
    private async void RefreshFolderClicked(object? sender, RoutedEventArgs e) => await ViewModel.Browser.RefreshAsync();
    private async void AssetDoubleTapped(object? sender, TappedEventArgs e)
    {
        _ = sender; _ = e;
        if (ViewModel.Browser.SelectedAsset is { } asset) await OpenAssetPathAsync(asset.Path);
    }
    public async Task<bool> OpenAssetPathAsync(string path, bool confirmLeave = true)
    {
        if (Directory.Exists(path))
        {
            this.FindControl<TabControl>("NavigationTabs")!.SelectedIndex = 1;
            return await ViewModel.Browser.ScanAsync(path);
        }
        if (confirmLeave && !await CanLeaveDocumentAsync()) return false;
        try
        {
            var previous = ViewModel.Current;
            await ViewModel.OpenPathAsync(path, quakePalette: ChooseQuakePaletteAsync);
            PreviewSurface.Fit();
            return !ViewModel.HasError && !ReferenceEquals(previous, ViewModel.Current);
        }
        catch (Exception error) when (IsLibraryError(error)) { LibraryError("LibraryOpenFailed"); return false; }
    }
    private async void ImportQuakeClicked(object? sender, RoutedEventArgs e)
    {
        if (!await CanLeaveDocumentAsync()) return;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new() { Title = ViewModel.Strings["ImportQuake"], AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType(ViewModel.Strings["SpriteFiles"]) { Patterns = ["*.spr"] }] });
            if (files.Count != 0 && files[0].TryGetLocalPath() is { } path) await ImportQuakePathAsync(path);
        }
        catch (Exception error) when (IsLibraryError(error)) { LibraryError("EditFailed"); }
    }
    private async Task<bool> ImportQuakePathAsync(string path)
    {
        var palette = await ChooseQuakePaletteAsync(CancellationToken.None);
        if (palette is null) return false;
        var imported = await ViewModel.ImportQuakeAsync(path, palette);
        if (imported) PreviewSurface.Fit();
        return imported;
    }
    private async Task<string?> ChooseQuakePaletteAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!await EditorDialogs.ConfirmAsync(this, ViewModel.Strings, ViewModel.Strings["QuakeImportWarning"], token)) return null;
        var palettes = await StorageProvider.OpenFilePickerAsync(new() { Title = ViewModel.Strings["ChooseQuakePalette"], AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(ViewModel.Strings["RawPaletteFiles"]) { Patterns = ["*.lmp", "*.pal"] }] });
        token.ThrowIfCancellationRequested();
        return palettes.Count == 0 ? null : palettes[0].TryGetLocalPath();
    }
    private async void ImportSheetClicked(object? sender, RoutedEventArgs e)
    {
        if (!await CanLeaveDocumentAsync()) return;
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = ViewModel.Strings["ImportSheet"], AllowMultiple = false });
            if (folders.Count != 0 && folders[0].TryGetLocalPath() is { } path && await ViewModel.ImportSheetAsync(path)) PreviewSurface.Fit();
        }
        catch (Exception error) when (IsLibraryError(error)) { LibraryError("EditFailed"); }
    }
    private async void ExportSheetClicked(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanInteract) return;
        ViewModel.CaptureExportSelection();
        try
        {
            if (await ChooseOutputDirectoryAsync() is { } path) await ViewModel.ExportSheetAsync(path);
        }
        catch (Exception error) when (IsLibraryError(error)) { LibraryError("EditFailed"); }
    }
    private async void BatchFramesClicked(object? sender, RoutedEventArgs e) => await BatchLibraryAsync(false);
    private async void BatchSheetsClicked(object? sender, RoutedEventArgs e) => await BatchLibraryAsync(true);
    private async Task BatchLibraryAsync(bool sheets)
    {
        if (ViewModel.IsBusy) return;
        var selection = ViewModel.Browser.VisibleAssets.ToArray();
        var paths = selection.Select(asset => asset.Path).ToArray();
        if (paths.Length == 0) { LibraryError("LibraryEmpty"); return; }
        if (paths.Length > 4096) { LibraryError("BatchTooLarge"); return; }
        try
        {
            if (await ChooseOutputDirectoryAsync() is not { } path) return;
            var result = await ViewModel.BatchExportAsync(paths, path, sheets);
            if (result is null) return;
            var lines = result.Items.Select((item, index) => $"{index + 1:D4}  {selection[index].RelativePath} — {ViewModel.DescribeBatchItem(item)}").ToArray();
            await ShowLibraryNoticeAsync("BatchExport", ViewModel.Status, lines);
        }
        catch (Exception error) when (IsLibraryError(error)) { LibraryError("EditFailed"); }
    }
    private async Task<string?> ChooseOutputDirectoryAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = ViewModel.Strings["ChooseOutputParent"], AllowMultiple = false });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } parent) return null;
        var name = await EditorDialogs.OutputNameAsync(this, ViewModel.Strings);
        return name is null ? null : Path.Combine(parent, name);
    }
    private async void CodecCapabilitiesClicked(object? sender, RoutedEventArgs e)
        => await ShowLibraryNoticeAsync("CodecCapabilities", ViewModel.Strings["CodecCapabilitiesText"], []);
    private async Task ShowLibraryNoticeAsync(string title, string message, IReadOnlyList<string> lines)
    {
        var grid = new Grid { RowDefinitions = new("Auto,*,Auto"), Margin = new(24), RowSpacing = 16 };
        grid.Children.Add(new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var items = new ListBox { ItemsSource = lines }; Grid.SetRow(items, 1); grid.Children.Add(items);
        var close = new Button { Content = ViewModel.Strings["Close"], IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right };
        var dialog = new Window { Title = ViewModel.Strings[title], Width = 640, Height = 420, MinWidth = 400, MinHeight = 260,
            Content = grid, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        close.Click += (_, _) => dialog.Close(); Grid.SetRow(close, 2); grid.Children.Add(close);
        await dialog.ShowDialog(this);
    }
    private static bool IsLibraryError(Exception error)
        => error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException;
    private void LibraryError(string key) => ViewModel.ReportError(new InvalidOperationException(ViewModel.Strings[key]));
}
