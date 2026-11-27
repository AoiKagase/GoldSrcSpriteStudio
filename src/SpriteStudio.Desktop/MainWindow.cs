using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Media;

namespace SpriteStudio.Desktop;

public sealed partial class MainWindow : Window
{
    public DesktopViewModel ViewModel { get; } = new();
    private readonly DispatcherTimer timer;
    private readonly string? initialPath;
    public PreviewControl PreviewSurface => this.FindControl<PreviewControl>("Preview")!;
    public MainWindow() : this(null) { }
    public MainWindow(string? path)
    {
        initialPath = path;
        InitializeComponent(); DataContext = ViewModel;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += OnTick;
        Opened += OnOpened;
        Closed += OnClosed;
        ViewModel.PropertyChanged += OnModelChanged;
        ApplyTheme();
        Closing += OnEditorClosing;
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }
    private void OnTick(object? sender, EventArgs e) => ViewModel.Tick();
    private async void OnOpened(object? sender, EventArgs e)
    {
        timer.Start();
        if (initialPath is not null) await OpenAssetPathAsync(initialPath, confirmLeave: false);
    }
    private void OnClosed(object? sender, EventArgs e)
    {
        timer.Stop(); timer.Tick -= OnTick;
        Closing -= OnEditorClosing;
        ViewModel.PropertyChanged -= OnModelChanged;
        ViewModel.Dispose();
    }
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DesktopViewModel.ThemeIndex)) ApplyTheme();
    }
    private void ApplyTheme()
    {
        if (Avalonia.Application.Current is { } app)
            app.RequestedThemeVariant = ViewModel.ThemeIndex switch { 1 => ThemeVariant.Light, 2 => ThemeVariant.Dark, _ => ThemeVariant.Default };
    }
    private async void OpenClicked(object? sender, RoutedEventArgs e) => await ChooseOpenAsync();
    private async Task ChooseOpenAsync()
    {
        if (!await CanLeaveDocumentAsync()) return;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new()
            {
                Title = ViewModel.Strings["Open"], AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType(ViewModel.Strings["SpriteFiles"]) { Patterns = ["*.spr"] }]
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            { await OpenAssetPathAsync(path, confirmLeave: false); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        { ViewModel.ReportError(ex); }
    }
    private async void ExportClicked(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanInteract) return;
        var selection = ViewModel.CaptureExportSelection();
        if (selection is null) return;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new()
            {
                Title = $"{ViewModel.Strings["ExportFrame"]} — {ViewModel.Strings[ViewModel.ExportModeIndex == 0 ? "Raw" : "Composite"]}", DefaultExtension = "png",
                SuggestedFileName = $"frame{selection.FrameIndex:D4}.png", ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType(ViewModel.Strings["PngFiles"]) { Patterns = ["*.png"] }]
            });
            if (file?.TryGetLocalPath() is { } path) await ViewModel.ExportAsync(path, false, selection: selection);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { ViewModel.ReportError(ex); }
    }
    private async void ExportAllClicked(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanInteract) return;
        var selection = ViewModel.CaptureExportSelection();
        if (selection is null) return;
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = $"{ViewModel.Strings["ChooseFolder"]} — {ViewModel.Strings[ViewModel.ExportModeIndex == 0 ? "Raw" : "Composite"]}", AllowMultiple = false });
            if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) await ViewModel.ExportAsync(path, true, selection: selection);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { ViewModel.ReportError(ex); }
    }
    private void ZoomInClicked(object? sender, RoutedEventArgs e) => PreviewSurface.ZoomAt(new Point(PreviewSurface.Bounds.Width / 2, PreviewSurface.Bounds.Height / 2), 2);
    private void ZoomOutClicked(object? sender, RoutedEventArgs e) => PreviewSurface.ZoomAt(new Point(PreviewSurface.Bounds.Width / 2, PreviewSurface.Bounds.Height / 2), .5);
    private void FitClicked(object? sender, RoutedEventArgs e) => PreviewSurface.Fit();
    private void ExitClicked(object? sender, RoutedEventArgs e) => Close();
    private async void DetailsClicked(object? sender, RoutedEventArgs e) => await ShowDetailsAsync();
    public async Task ShowDetailsAsync()
    {
        if (!ViewModel.CanInteract) return;
        var close = new Button { Content = ViewModel.Strings["Close"], HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, IsDefault = true };
        var content = new StackPanel { Spacing = 16, Margin = new Thickness(24) };
        content.Children.Add(new TextBlock { Text = ViewModel.FileName, FontSize = 17, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new SelectableTextBlock { Text = ViewModel.FrameStatus, FontSize = 13 });
        content.Children.Add(new SelectableTextBlock { Name = "DetailsText", Text = ViewModel.Metadata, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 24 });
        content.Children.Add(new TextBlock { Text = ViewModel.Strings["Palette"], FontWeight = FontWeight.SemiBold });
        content.Children.Add(new PaletteControl { Document = ViewModel.Current!.Document, Width = 256, Height = 256, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left });
        content.Children.Add(close);
        var dialog = new Window { Title = ViewModel.Strings["SpriteDetails"], Width = 520, Height = 680, MinWidth = 400, MinHeight = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new ScrollViewer { Content = content } };
        close.Click += (_, _) => dialog.Close();
        dialog.KeyDown += (_, key) => { if (key.Key == Key.Escape) { key.Handled = true; dialog.Close(); } };
        await dialog.ShowDialog(this);
    }
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (ViewModel.IsBusy) return;
        var paths = e.DataTransfer.TryGetFiles()?.Select(file => file.TryGetLocalPath()).OfType<string>().ToArray() ?? [];
        if (paths.Length == 1 && Directory.Exists(paths[0]))
        {
            this.FindControl<TabControl>("NavigationTabs")!.SelectedIndex = 1;
            await ViewModel.Browser.ScanAsync(paths[0]);
        }
        else if (paths.Length != 0 && paths.All(path => Path.GetExtension(path).ToLowerInvariant() is ".png" or ".bmp" or ".gif" or ".webp"))
            await ImportFilesAsync(paths, false);
        else if (paths.FirstOrDefault() is { } path && await CanLeaveDocumentAsync())
        { await OpenAssetPathAsync(path, confirmLeave: false); }
        e.Handled = true;
    }
    private async void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            switch (e.Key)
            {
                case Key.N: e.Handled = true; await NewDocumentAsync(); return;
                case Key.S: e.Handled = true; await SaveCurrentAsync(e.KeyModifiers.HasFlag(KeyModifiers.Shift)); return;
                case Key.I: e.Handled = true; await ChooseImagesAsync(false); return;
                case Key.Z when !IsEditingText(e.Source): e.Handled = true; ViewModel.UndoEdit(); return;
                case Key.Y when !IsEditingText(e.Source): e.Handled = true; ViewModel.RedoEdit(); return;
            }
        }
        if (e.Key == Key.O && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        { e.Handled = true; await ChooseOpenAsync(); return; }
        if (e.KeyModifiers != KeyModifiers.None) return;
        if (this.FindControl<ListBox>("AssetList")?.IsKeyboardFocusWithin == true)
        {
            if (e.Key == Key.Space)
            { ViewModel.TogglePlayback(); e.Handled = true; return; }
            if (e.Key == Key.Enter && ViewModel.Browser.SelectedAsset is { } asset)
            { e.Handled = true; await OpenAssetPathAsync(asset.Path); }
            return;
        }
        if (e.Source is Visual menuVisual && (menuVisual is MenuItem or Menu || menuVisual.FindAncestorOfType<MenuItem>() is not null || menuVisual.FindAncestorOfType<Menu>() is not null)) return;
        if (e.Source is Visual visual && (visual is TextBox || visual.FindAncestorOfType<TextBox>() is not null || visual is NumericUpDown || visual.FindAncestorOfType<NumericUpDown>() is not null || visual is ComboBox || visual.FindAncestorOfType<ComboBox>() is not null)) return;
        switch (e.Key)
        {
            case Key.Delete: DeleteFrameClicked(this, e); e.Handled = true; break;
            case Key.Space: ViewModel.TogglePlayback(); e.Handled = true; break;
            case Key.Left: ViewModel.MoveFrame(-1); e.Handled = true; break;
            case Key.Right: ViewModel.MoveFrame(1); e.Handled = true; break;
            case Key.F: PreviewSurface.Fit(); e.Handled = true; break;
        }
    }
}
