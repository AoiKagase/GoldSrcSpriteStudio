using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Imaging;

namespace SpriteStudio.Desktop;

public sealed record ExportSelection(OpenedSprite Sprite, int FrameIndex);
public sealed record PropertyItem(string Label, string Value);

public sealed partial class DesktopViewModel : ObservableObject, IDisposable
{
    private readonly Func<SpriteDocument, SpriteFrame, RenderSettings, CancellationToken, Task<RgbaImage>> renderFrame;
    private readonly Func<string, CancellationToken, Task<bool>> detectQuake;
    private readonly SpriteService service = new();
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? opening;
    private CancellationTokenSource? rendering;
    private CancellationTokenSource? exporting;
    private ImmutableArray<FrameReference> frames = [];
    private AnimationClock? clock;
    private Task renderTask = Task.CompletedTask;
    private int openVersion;
    private int renderVersion;
    private int busyCount;
    private bool disposed;
    private bool changingFromClock;
    private bool suppressSelection;
    private bool renderLoopRunning;
    private RenderRequest? pendingRender;
    private sealed record RenderRequest(SpriteDocument Document, SpriteFrame Frame, RenderSettings Settings, int Version);

    public Localization Strings { get; } = new();
    public AssetBrowserViewModel Browser { get; }
    public ObservableCollection<string> Frames { get; } = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDocument)), NotifyPropertyChangedFor(nameof(CanInteract)), NotifyPropertyChangedFor(nameof(FileName))]
    private OpenedSprite? current;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsEmpty))] private RgbaImage? previewImage;
    [ObservableProperty] private SpriteFrame? previewFrame;
    [ObservableProperty] private RenderSettings renderedSettings = new(BackgroundKind.Solid);
    [ObservableProperty] private int selectedFrameIndex = -1;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PlayLabel))] private bool isPlaying;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanInteract))] private bool isBusy;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasError))] private string errorMessage = "";
    [ObservableProperty] private string status = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ZoomLabel))] private double zoom = 1;
    [ObservableProperty] private int languageIndex;
    [ObservableProperty] private int themeIndex = 2;
    [ObservableProperty] private int backgroundIndex;
    [ObservableProperty] private string customColor = "#202020";
    [ObservableProperty] private bool showOrigin = true;
    [ObservableProperty] private bool showSpriteDetails = true;
    [ObservableProperty] private bool nearestNeighbor = true;
    [ObservableProperty] private bool loop = true;
    [ObservableProperty] private decimal playbackSpeed = 1;
    [ObservableProperty] private decimal singleFps = 10;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ExportHint))] private int exportModeIndex;
    [ObservableProperty] private bool overwrite;

    public DesktopViewModel(Func<SpriteDocument, SpriteFrame, RenderSettings, CancellationToken, Task<RgbaImage>>? renderer = null,
        Func<string, CancellationToken, Task<bool>>? quakeDetector = null)
    {
        renderFrame = renderer ?? ((document, frame, settings, token) => Task.Run(() => SpriteRenderer.Render(document, frame, settings, token), token));
        detectQuake = quakeDetector ?? DetectQuakeAsync;
        Status = Strings["Ready"];
        Browser = new(Strings);
        PreviousCommand = new RelayCommand(() => MoveFrame(-1));
        NextCommand = new RelayCommand(() => MoveFrame(1));
        PlaybackCommand = new RelayCommand(TogglePlayback);
        CancelCommand = new RelayCommand(Cancel);
    }

    public IRelayCommand PreviousCommand { get; }
    public IRelayCommand NextCommand { get; }
    public IRelayCommand PlaybackCommand { get; }
    public IRelayCommand CancelCommand { get; }
    public int FrameCount => frames.Length;
    public int LastFrameIndex => Math.Max(0, frames.Length - 1);
    public string FramePosition => frames.IsEmpty || SelectedFrameIndex < 0 ? "— / —" : $"{SelectedFrameIndex:D3} / {LastFrameIndex:D3}";
    public string FileSummary => Current is { Document: var doc } ? $"{doc.TextureFormat}  ·  {doc.MaxWidth} × {doc.MaxHeight}" : "SPR v2";
    public bool HasDocument => Current is not null;
    public bool IsEmpty => PreviewImage is null;
    public bool CanInteract => HasDocument && !IsBusy;
    public bool HasError => ErrorMessage.Length > 0;
    public string FileName => Current is null ? "" : Current.SourcePath.Length == 0 ? Strings["Untitled"] : Path.GetFileName(Current.SourcePath);
    public string PlayLabel => Strings[IsPlaying ? "Pause" : "Play"];
    public string ZoomLabel => Zoom.ToString("P0", CultureInfo.InvariantCulture);
    public string ExportHint => Strings[ExportModeIndex == 0 ? "RawHint" : "CompositeHint"];
    public SpriteFrame? SelectedFrame => (uint)SelectedFrameIndex < (uint)frames.Length ? frames[SelectedFrameIndex].Frame : null;
    public string FrameStatus => SelectedFrame is { } frame
        ? Strings.Format("StatusFrame", SelectedFrameIndex, FrameCount - 1, frame.Width, frame.Height) : "";
    public RenderSettings PreviewSettings => BackgroundIndex switch
    {
        1 => new(BackgroundKind.Solid, new(255, 255, 255)),
        2 => new(BackgroundKind.Checker),
        3 => new(BackgroundKind.Solid, ParseColor()),
        _ => new(BackgroundKind.Solid, new(0, 0, 0))
    };

    public string Metadata => string.Join("\n", Properties.Select(item => $"{item.Label}: {item.Value}"));
    public IReadOnlyList<PropertyItem> Properties
    {
        get
        {
            if (Current is not { Document: var doc }) return [];
            PropertyItem Line(string key, object value) => new(Strings[key], Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
            var lines = new List<PropertyItem>
            {
                Line("Version", $"SPR v{doc.Version}"), Line("TextureFormat", doc.TextureFormat), Line("Orientation", doc.Orientation),
                Line("Bounds", $"{doc.MaxWidth} × {doc.MaxHeight}"), Line("Radius", doc.BoundingRadius),
                Line("Beam", doc.BeamLength), Line("Sync", doc.SyncType),
                Line("EntryCount", $"{doc.FrameEntries.Length} / {frames.Length}"), Line("PaletteCount", doc.Palette.Length)
            };
            if (SelectedFrame is { } frame)
            {
                lines.Add(Line("FrameSize", $"{frame.Width} × {frame.Height}"));
                lines.Add(Line("FrameOrigin", $"({frame.OriginX}, {frame.OriginY})"));
                lines.Add(Line("Duration", frames[SelectedFrameIndex].DurationSeconds.ToString("0.######", CultureInfo.InvariantCulture)));
                if (doc.FrameEntries[frames[SelectedFrameIndex].EntryIndex] is FrameGroup group)
                    lines.Add(Line("Intervals", string.Join(", ", group.Intervals.Select(x => x.ToString("G", CultureInfo.InvariantCulture)))));
            }
            return lines;
        }
    }

    public async Task OpenPathAsync(string path, CancellationToken cancellationToken = default,
        Func<CancellationToken, Task<string?>>? quakePalette = null)
    {
        if (disposed) return;
        opening?.Cancel();
        var version = ++openVersion;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        opening = source;
        ChangeBusy(1); Pause(); ErrorMessage = ""; Status = Strings["Loading"];
        try
        {
            OpenedSprite result;
            var converted = quakePalette is not null && await detectQuake(path, source.Token);
            source.Token.ThrowIfCancellationRequested();
            if (converted)
            {
                var palettePath = await quakePalette!(source.Token);
                source.Token.ThrowIfCancellationRequested();
                if (palettePath is null) { Status = Strings["Cancelled"]; return; }
                result = new("", await Task.Run(() => ReadQuakeDocument(path, palettePath, source.Token), source.Token));
            }
            else result = await service.OpenAsync(path, source.Token);
            var nextEditor = await Task.Run(() => new SpriteEditSession(result.Document, initiallySaved: !converted), source.Token);
            if (disposed || source.IsCancellationRequested || version != openVersion) return;
            var newFrames = result.Document.Flatten((double)SingleFps);
            var background = BackgroundIndex; var color = CustomColor;
            var settings = PreviewSettings;
            var image = await renderFrame(result.Document, newFrames[0].Frame, settings, source.Token);
            if (disposed || source.IsCancellationRequested || version != openVersion) return;
            ++renderVersion; rendering?.Cancel(); pendingRender = null;
            frames = newFrames;
            editor = nextEditor; Current = result;
            BuildClock(); RebuildFrameLabels();
            suppressSelection = true; SelectedFrameIndex = 0; suppressSelection = false;
            RefreshSelection();
            PreviewFrame = newFrames[0].Frame; RenderedSettings = settings; PreviewImage = image;
            Status = Strings[IsDirty ? "Modified" : "Ready"];
            if (background != BackgroundIndex || color != CustomColor) QueueRender();
        }
        catch (OperationCanceledException) { if (!disposed && version == openVersion) Status = Strings["Cancelled"]; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { if (!disposed && version == openVersion) ReportError(ex); }
        finally
        {
            if (ReferenceEquals(opening, source)) opening = null;
            if (!disposed) ChangeBusy(-1);
        }
    }

    public ExportSelection? CaptureExportSelection()
    {
        Pause();
        if (SelectedFrameIndex >= 0) clock?.Seek(SelectedFrameIndex);
        return Current is { } sprite ? new(sprite, SelectedFrameIndex) : null;
    }
    public async Task ExportAsync(string path, bool all, CancellationToken cancellationToken = default, ExportSelection? selection = null)
    {
        var sprite = selection?.Sprite ?? Current;
        var frameIndex = selection?.FrameIndex ?? SelectedFrameIndex;
        if (sprite is null || disposed || IsBusy) return;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        exporting = source; ChangeBusy(1); Pause(); ErrorMessage = ""; Status = Strings["Exporting"];
        try
        {
            var settings = ExportModeIndex == 0 ? new RenderSettings() : PreviewSettings;
            if (all) await service.ExportAllAsync(sprite, path, settings, Overwrite, source.Token);
            else await service.ExportAsync(sprite, frameIndex, path, settings, Overwrite, source.Token);
            if (!disposed) Status = Strings["Exported"];
        }
        catch (OperationCanceledException) { if (!disposed) Status = Strings["Cancelled"]; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { if (!disposed) ReportError(ex); }
        finally { exporting = null; if (!disposed) ChangeBusy(-1); }
    }

    public Task WaitForRenderAsync() => renderTask;
    public void TogglePlayback()
    {
        if (clock is null || IsBusy || disposed) return;
        if (clock.IsPlaying) clock.Pause(); else clock.Play();
        IsPlaying = clock.IsPlaying;
    }
    public void Tick()
    {
        if (clock is null || disposed) return;
        var next = clock.FrameIndex;
        changingFromClock = true; SelectedFrameIndex = next; changingFromClock = false;
        IsPlaying = clock.IsPlaying;
    }
    public void MoveFrame(int delta)
    {
        if (!CanInteract || frames.Length == 0) return;
        Pause(); SelectedFrameIndex = (SelectedFrameIndex + delta + frames.Length) % frames.Length;
    }
    public void Cancel() { pendingRender = null; opening?.Cancel(); rendering?.Cancel(); exporting?.Cancel(); editing?.Cancel(); }
    public void ReportError(Exception error) { ErrorMessage = Strings["Error"] + "\n" + error.Message; Status = Strings["Ready"]; }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; Browser.Dispose(); lifetime.Cancel(); clock?.Pause(); lifetime.Dispose();
    }
    private void Pause() { clock?.Pause(); IsPlaying = false; }
    private void ChangeBusy(int delta)
    {
        if (delta > 0 && busyCount == 0) idleSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        busyCount += delta; IsBusy = busyCount > 0;
        if (busyCount == 0) idleSignal?.TrySetResult();
    }
    private void BuildClock()
    {
        clock = new AnimationClock(frames.Select(f => f.DurationSeconds).ToArray()) { Loop = Loop, Speed = (double)PlaybackSpeed };
    }
    private void RefreshSelection()
    {
        OnPropertyChanged(nameof(FrameCount)); OnPropertyChanged(nameof(SelectedFrame));
        OnPropertyChanged(nameof(FrameStatus)); OnPropertyChanged(nameof(Metadata));
        OnPropertyChanged(nameof(Properties)); OnPropertyChanged(nameof(LastFrameIndex));
        OnPropertyChanged(nameof(FramePosition)); OnPropertyChanged(nameof(FileSummary));
        RefreshEditor();
    }
    private void RebuildFrameLabels()
    {
        var selection = SelectedFrameIndex;
        suppressSelection = true;
        Frames.Clear();
        foreach (var f in frames)
            Frames.Add(f.GroupIndex is { } child ? Strings.Format("GroupFrameLabel", f.Index, f.EntryIndex, child) : Strings.Format("FrameLabel", f.Index, f.EntryIndex));
        SelectedFrameIndex = selection;
        suppressSelection = false;
    }
    private void QueueRender()
    {
        if (disposed || Current is null || SelectedFrame is null) return;
        try { pendingRender = new(Current.Document, SelectedFrame, PreviewSettings, renderVersion); }
        catch (ArgumentException ex) { ++renderVersion; pendingRender = null; ReportError(ex); return; }
        if (renderLoopRunning) return;
        renderLoopRunning = true;
        renderTask = RenderPumpAsync();
    }
    private async Task RenderPumpAsync()
    {
        try
        {
            while (!disposed && pendingRender is { } request)
            {
                pendingRender = null;
                using var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                rendering = source;
                try
                {
                    var image = await renderFrame(request.Document, request.Frame, request.Settings, source.Token);
                    if (disposed || source.IsCancellationRequested || request.Version != renderVersion || !ReferenceEquals(Current?.Document, request.Document)) continue;
                    PreviewFrame = request.Frame; RenderedSettings = request.Settings; PreviewImage = image;
                    ErrorMessage = "";
                }
                catch (OperationCanceledException) { }
                catch (ArgumentException ex) { if (!disposed && request.Version == renderVersion) ReportError(ex); }
                finally { if (ReferenceEquals(rendering, source)) rendering = null; }
            }
        }
        finally { renderLoopRunning = false; }
    }
    private Rgb24 ParseColor()
    {
        if (CustomColor.Length != 7 || CustomColor[0] != '#' || !uint.TryParse(CustomColor.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            throw new ArgumentException(Strings["InvalidColor"]);
        return new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }
    partial void OnSelectedFrameIndexChanged(int value)
    {
        if (suppressSelection || (uint)value >= (uint)frames.Length) return;
        if (!changingFromClock) clock?.Seek(value);
        RefreshSelection(); QueueRender();
    }
    partial void OnBackgroundIndexChanged(int value) { _ = value; QueueRender(); }
    partial void OnCustomColorChanged(string value) { _ = value; if (BackgroundIndex == 3) QueueRender(); }
    partial void OnLoopChanged(bool value) { if (clock is not null) clock.Loop = value; }
    partial void OnPlaybackSpeedChanged(decimal value) { if (clock is not null) clock.Speed = (double)value; }
    partial void OnSingleFpsChanged(decimal value)
    {
        if (Current is null || value is < .1m or > 1000m) return;
        var playing = IsPlaying;
        frames = Current.Document.Flatten((double)value); BuildClock();
        clock!.Seek(Math.Max(0, SelectedFrameIndex));
        if (playing) clock.Play();
        RefreshSelection();
    }
    partial void OnLanguageIndexChanged(int value)
    {
        Strings.SetLanguage(value); Browser.RefreshLanguage(); RebuildFrameLabels(); RefreshSelection();
        OnPropertyChanged(nameof(FileName));
        OnPropertyChanged(nameof(PlayLabel)); OnPropertyChanged(nameof(ExportHint));
        Status = Strings["Ready"];
    }
}
