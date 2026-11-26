using CommunityToolkit.Mvvm.ComponentModel;
using Avalonia.Threading;
using SpriteStudio.Application;
using SpriteStudio.Imaging;

namespace SpriteStudio.Desktop;

public sealed partial class AssetBrowserViewModel(Localization strings) : ObservableObject, IDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly ThumbnailCache thumbnails = new();
    private readonly SpriteLibraryService library = new();
    private CancellationTokenSource? scanning;
    private CancellationTokenSource? searching;
    private IReadOnlyList<SpriteAsset> assets = Array.Empty<SpriteAsset>();
    private string? folder;
    private string? requestedFolder;
    private int scanVersion;
    private int scanStatusVersion;
    private int searchVersion;
    private int skippedDirectories;
    private bool limitReached;
    private bool disposed;
    private string statusKey = "LibraryEmpty";
    private object[] statusArgs = [];
    [ObservableProperty] private string query = "";
    [ObservableProperty] private bool recursive = true;
    [ObservableProperty] private bool isScanning;
    [ObservableProperty] private IReadOnlyList<SpriteAsset> visibleAssets = Array.Empty<SpriteAsset>();
    [ObservableProperty] private SpriteAsset? selectedAsset;
    public string Status => strings.Format(statusKey, statusArgs);
    public string FolderName => folder is null ? strings["ChooseFolder"] : Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
    public bool HasFolder => folder is not null;
    public Task<bool> RefreshAsync(CancellationToken cancellationToken = default)
        => folder is null ? Task.FromResult(false) : ScanAsync(folder, cancellationToken);

    public async Task<bool> ScanAsync(string path, CancellationToken cancellationToken = default)
    {
        if (disposed) return false;
        scanning?.Cancel();
        var version = ++scanVersion;
        ++scanStatusVersion; requestedFolder = path;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        scanning = source; IsScanning = true;
        SetStatus("LibraryScanning", 0);
        var progress = new ScanProgress();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        EventHandler tick = (_, _) =>
        {
            if (!disposed && IsScanning && ReferenceEquals(scanning, source) && version == scanVersion && !source.IsCancellationRequested)
                SetStatus("LibraryScanning", progress.Count);
        };
        timer.Tick += tick; timer.Start();
        try
        {
            var result = await library.ScanAsync(path, Recursive, progress, source.Token);
            source.Token.ThrowIfCancellationRequested();
            if (disposed || version != scanVersion) return false;
            assets = result.Assets; folder = path;
            skippedDirectories = result.SkippedDirectories; limitReached = result.LimitReached;
            SelectedAsset = null;
            OnPropertyChanged(nameof(FolderName));
            OnPropertyChanged(nameof(HasFolder));
            await FilterAsync(immediate: true);
            return true;
        }
        catch (OperationCanceledException)
        {
            if (!disposed && version == scanVersion) { ++scanStatusVersion; SetStatus("Cancelled"); }
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if (!disposed && version == scanVersion) { ++scanStatusVersion; SetStatus("LibraryFailed"); }
            return false;
        }
        finally
        {
            timer.Stop(); timer.Tick -= tick;
            if (ReferenceEquals(scanning, source)) scanning = null;
            if (!disposed && version == scanVersion) IsScanning = false;
        }
    }

    private sealed class ScanProgress : IProgress<int>
    {
        private int count;
        public int Count => Volatile.Read(ref count);
        public void Report(int value) => Volatile.Write(ref count, value);
    }

    public Task<RgbaImage> GetThumbnailAsync(SpriteAsset asset, CancellationToken cancellationToken = default)
        => thumbnails.GetAsync(asset, cancellationToken);
    public void Cancel() => scanning?.Cancel();
    public void RefreshLanguage() { OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(FolderName)); }
    partial void OnQueryChanged(string value) { _ = value; _ = FilterAsync(); }
    partial void OnRecursiveChanged(bool value) { _ = value; if (requestedFolder is not null) _ = ScanAsync(requestedFolder); }

    private async Task FilterAsync(bool immediate = false)
    {
        if (disposed) return;
        searching?.Cancel();
        var version = ++searchVersion;
        var statusRevision = scanStatusVersion;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        searching = source;
        var snapshot = assets;
        var text = Query.Trim();
        try
        {
            if (!immediate) await Task.Delay(150, source.Token);
            var visible = await Task.Run<IReadOnlyList<SpriteAsset>>(() =>
            {
                var matches = new List<SpriteAsset>();
                foreach (var asset in snapshot)
                {
                    source.Token.ThrowIfCancellationRequested();
                    if (asset.RelativePath.Contains(text, StringComparison.OrdinalIgnoreCase)) matches.Add(asset);
                }
                return matches;
            }, source.Token);
            if (disposed || version != searchVersion || source.IsCancellationRequested) return;
            VisibleAssets = visible;
            if (statusRevision == scanStatusVersion && (!IsScanning || immediate))
                SetStatus(limitReached ? "LibraryLimit" : "LibraryCount", visible.Count, assets.Count, skippedDirectories);
        }
        catch (OperationCanceledException) { }
        finally { if (ReferenceEquals(searching, source)) searching = null; }
    }

    private void SetStatus(string key, params object[] args)
    {
        statusKey = key; statusArgs = args; OnPropertyChanged(nameof(Status));
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; ++scanVersion; ++searchVersion;
        lifetime.Cancel(); thumbnails.Clear(); lifetime.Dispose();
    }
}
