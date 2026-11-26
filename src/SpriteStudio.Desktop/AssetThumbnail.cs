using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SpriteStudio.Application;

namespace SpriteStudio.Desktop;

public sealed class AssetThumbnail : Image
{
    public static readonly StyledProperty<SpriteAsset?> AssetProperty = AvaloniaProperty.Register<AssetThumbnail, SpriteAsset?>(nameof(Asset));
    private CancellationTokenSource? loading;
    private WriteableBitmap? bitmap;
    private int revision;
    private bool attached;
    public SpriteAsset? Asset { get => GetValue(AssetProperty); set => SetValue(AssetProperty, value); }
    public AssetThumbnail() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AssetProperty && attached) _ = LoadAsync();
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e); attached = true; _ = LoadAsync();
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        attached = false; ++revision; loading?.Cancel();
        Source = null; bitmap?.Dispose(); bitmap = null;
        base.OnDetachedFromVisualTree(e);
    }
    private async Task LoadAsync()
    {
        loading?.Cancel();
        var version = ++revision;
        Source = null; bitmap?.Dispose(); bitmap = null;
        if (Asset is not { } asset || TopLevel.GetTopLevel(this) is not MainWindow owner) return;
        using var cancellation = new CancellationTokenSource();
        loading = cancellation;
        try
        {
            var image = await owner.ViewModel.Browser.GetThumbnailAsync(asset, cancellation.Token);
            if (!attached || version != revision || cancellation.IsCancellationRequested || asset != Asset) return;
            bitmap = new(new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
            using (var pixels = bitmap.Lock())
                for (var y = 0; y < image.Height; y++)
                    Marshal.Copy(image.Pixels, y * image.Width * 4, IntPtr.Add(pixels.Address, y * pixels.RowBytes), image.Width * 4);
            Source = bitmap; ToolTip.SetTip(this, null);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if (attached && version == revision) ToolTip.SetTip(this, owner.ViewModel.Strings["ThumbnailUnavailable"]);
        }
        finally { if (ReferenceEquals(loading, cancellation)) loading = null; }
    }
}
