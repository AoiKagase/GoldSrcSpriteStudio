using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using SpriteStudio.Tests;
using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using SpriteStudio.Imaging;
using Xunit;

namespace SpriteStudio.Desktop.Tests;

public sealed class LibraryGuiTests
{
    [AvaloniaFact]
    public async Task ScanSearchAndCanceledReplacementKeepTheLastCompletedLibrary()
    {
        var root = Scratch();
        try
        {
            for (var i = 0; i < 24; i++) File.WriteAllBytes(Path.Combine(root, $"sample{i:D3}.spr"), SpriteFixture.Create());
            using var browser = new AssetBrowserViewModel(new Localization());
            Assert.True(await browser.ScanAsync(root, TestContext.Current.CancellationToken));
            Assert.Equal(24, browser.VisibleAssets.Count);
            browser.Query = "SAMPLE007";
            using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
            Assert.False(await browser.ScanAsync(root, cancellation.Token));
            await UntilAsync(() => browser.VisibleAssets.Count == 1);
            Assert.Equal("sample007.spr", browser.VisibleAssets[0].RelativePath);
            Assert.Equal(new Localization()["Cancelled"], browser.Status);
            Assert.Single(browser.VisibleAssets);
            Assert.False(browser.IsScanning);
        }
        finally { RemoveScratch(root); }
    }

    [AvaloniaFact]
    public async Task MaterialListVirtualizesRowsAndLeavesCurrentDocumentUnchanged()
    {
        var root = Scratch();
        var window = new MainWindow(); window.Show();
        try
        {
            var bytes = VisualSprite();
            for (var i = 0; i < 5000; i++) File.WriteAllBytes(Path.Combine(root, $"sample{i:D3}.spr"), bytes);
            Assert.True(await window.ViewModel.Browser.ScanAsync(root, TestContext.Current.CancellationToken));
            window.FindControl<TabControl>("NavigationTabs")!.SelectedIndex = 1;
            window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            await UntilAsync(() => window.FindControl<ListBox>("AssetList")!.GetRealizedContainers().Any());
            var list = window.FindControl<ListBox>("AssetList")!;
            Assert.Equal(5000, list.ItemCount);
            Assert.InRange(list.GetRealizedContainers().Count(), 1, 80);
            Assert.Null(window.ViewModel.Current);
            Assert.False(window.ViewModel.IsDirty);
            Assert.True(await window.OpenAssetPathAsync(Path.Combine(root, "sample000.spr")));
            Capture(window, "library-wide.png");
            window.Width = 960; window.Height = 640; window.UpdateLayout();
            Assert.True(window.PreviewSurface.Bounds.Width > 400);
            Capture(window, "library-compact.png");
        }
        finally { window.Close(); RemoveScratch(root); }
    }

    [AvaloniaFact]
    public async Task BrowsingKeepsEditingSafeAndSpaceControlsPlaybackFromAssets()
    {
        var root = Scratch();
        var window = new MainWindow(); window.Show();
        try
        {
            File.WriteAllBytes(Path.Combine(root, "sample.spr"), SpriteFixture.Create(group: true));
            Assert.True(await window.OpenAssetPathAsync(Path.Combine(root, "sample.spr")));
            var document = window.ViewModel.Current;
            var scan = window.ViewModel.Browser.ScanAsync(root, TestContext.Current.CancellationToken);
            Assert.True(window.ViewModel.CanInteract);
            Assert.True(await scan);
            window.FindControl<TabControl>("NavigationTabs")!.SelectedIndex = 1;
            window.UpdateLayout();
            var list = window.FindControl<ListBox>("AssetList")!;
            await UntilAsync(() => list.GetRealizedContainers().Any());
            var row = Assert.Single(list.GetRealizedContainers());
            Assert.True(row.Focus());
            row.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete, Source = row });
            await window.ViewModel.WaitForIdleAsync();
            Assert.Same(document, window.ViewModel.Current);
            Assert.False(window.ViewModel.IsDirty);
            var play = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Space, Source = row };
            row.RaiseEvent(play);
            Assert.True(window.ViewModel.IsPlaying);
            Assert.True(play.Handled);
            row.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Space, Source = row });
            Assert.False(window.ViewModel.IsPlaying);
            var search = window.FindControl<TextBox>("AssetSearch")!;
            Assert.True(search.Focus());
            search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Space, Source = search });
            Assert.False(window.ViewModel.IsPlaying);
            Assert.Same(document, window.ViewModel.Current);
        }
        finally { window.Close(); RemoveScratch(root); }
    }

    [AvaloniaFact]
    public async Task RecursiveChangeDuringNewScanUsesTheRequestedFolder()
    {
        var root = Scratch();
        try
        {
            var first = Path.Combine(root, "first"); var second = Path.Combine(root, "second");
            Directory.CreateDirectory(first); Directory.CreateDirectory(second);
            File.WriteAllBytes(Path.Combine(first, "first.spr"), SpriteFixture.Create());
            File.WriteAllBytes(Path.Combine(second, "second.spr"), SpriteFixture.Create());
            using var browser = new AssetBrowserViewModel(new Localization());
            Assert.True(await browser.ScanAsync(first, TestContext.Current.CancellationToken));
            var pending = browser.ScanAsync(second, TestContext.Current.CancellationToken);
            browser.Recursive = false;
            await pending;
            await UntilAsync(() => !browser.IsScanning);
            Assert.Equal("second.spr", Assert.Single(browser.VisibleAssets).RelativePath);
        }
        finally { RemoveScratch(root); }
    }

    private static void Capture(Window window, string file)
    {
        window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
        using var screenshot = window.CaptureRenderedFrame(); Assert.NotNull(screenshot);
        var directory = Path.GetFullPath("../../../../../artifacts/details-ui", AppContext.BaseDirectory);
        Directory.CreateDirectory(directory);
        screenshot.Save(Path.Combine(directory, file), new PngBitmapEncoderOptions());
    }

    private static byte[] VisualSprite()
    {
        var pixels = new byte[64 * 64 * 4];
        for (var y = 0; y < 64; y++)
            for (var x = 0; x < 64; x++)
            {
                var offset = (y * 64 + x) * 4;
                var distance = Math.Sqrt((x - 31.5) * (x - 31.5) + (y - 31.5) * (y - 31.5));
                pixels[offset] = 255; pixels[offset + 1] = (byte)Math.Clamp(220 - distance * 4, 40, 220);
                pixels[offset + 2] = 24; pixels[offset + 3] = distance < 27 ? (byte)255 : (byte)0;
            }
        var document = SpriteImportService.Build(null, [new RgbaImage(64, 64, pixels)],
            new(SpriteTextureFormat.AlphaTest, false, 128, default), false, 0, TestContext.Current.CancellationToken);
        using var output = new MemoryStream(); SprEncoder.Write(output, document, cancellationToken: TestContext.Current.CancellationToken);
        return output.ToArray();
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(condition());
    }
    private static string Scratch()
    {
        var root = Path.Combine(Path.GetTempPath(), "sprite-library-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); return root;
    }
    private static void RemoveScratch(string root)
    {
        Assert.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar,
            Path.GetFullPath(root), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        Directory.Delete(root, recursive: true);
    }
}
