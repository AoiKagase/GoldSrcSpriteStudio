using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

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
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }
    private void OnTick(object? sender, EventArgs e) => ViewModel.Tick();
    private async void OnOpened(object? sender, EventArgs e)
    {
        timer.Start();
        if (initialPath is not null) { await ViewModel.OpenPathAsync(initialPath); PreviewSurface.Fit(); }
    }
    private void OnClosed(object? sender, EventArgs e)
    {
        timer.Stop(); timer.Tick -= OnTick;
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
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new()
            {
                Title = ViewModel.Strings["Open"], AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType(ViewModel.Strings["SpriteFiles"]) { Patterns = ["*.spr"] }]
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            { await ViewModel.OpenPathAsync(path); PreviewSurface.Fit(); }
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
                Title = ViewModel.Strings["ExportFrame"], DefaultExtension = "png",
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
            var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = ViewModel.Strings["ChooseFolder"], AllowMultiple = false });
            if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) await ViewModel.ExportAsync(path, true, selection: selection);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { ViewModel.ReportError(ex); }
    }
    private void ZoomInClicked(object? sender, RoutedEventArgs e) => PreviewSurface.ZoomAt(new Point(PreviewSurface.Bounds.Width / 2, PreviewSurface.Bounds.Height / 2), 2);
    private void ZoomOutClicked(object? sender, RoutedEventArgs e) => PreviewSurface.ZoomAt(new Point(PreviewSurface.Bounds.Width / 2, PreviewSurface.Bounds.Height / 2), .5);
    private void FitClicked(object? sender, RoutedEventArgs e) => PreviewSurface.Fit();
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var file = e.DataTransfer.TryGetFiles()?.FirstOrDefault();
        if (file?.TryGetLocalPath() is { } path)
        { await ViewModel.OpenPathAsync(path); PreviewSurface.Fit(); }
        e.Handled = true;
    }
    private async void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.O && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        { e.Handled = true; await ChooseOpenAsync(); return; }
        if (e.Source is Visual visual && (visual is TextBox || visual.FindAncestorOfType<TextBox>() is not null || visual is NumericUpDown || visual.FindAncestorOfType<NumericUpDown>() is not null || visual is ComboBox || visual.FindAncestorOfType<ComboBox>() is not null)) return;
        switch (e.Key)
        {
            case Key.Space: ViewModel.TogglePlayback(); e.Handled = true; break;
            case Key.Left: ViewModel.MoveFrame(-1); e.Handled = true; break;
            case Key.Right: ViewModel.MoveFrame(1); e.Handled = true; break;
            case Key.F: PreviewSurface.Fit(); e.Handled = true; break;
        }
    }
}
