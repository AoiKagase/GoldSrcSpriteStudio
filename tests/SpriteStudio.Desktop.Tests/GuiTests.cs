using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using SpriteStudio.Desktop;
using SpriteStudio.Tests;
using SpriteStudio.Core;
using SpriteStudio.Imaging;
using SkiaSharp;
using Xunit;
using System.Buffers.Binary;
using System.Globalization;
using Avalonia.Data;

[assembly: AvaloniaTestApplication(typeof(SpriteStudio.Desktop.Tests.TestAppBuilder))]

namespace SpriteStudio.Desktop.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class GuiTests
{
    [Fact]
    public void UncheckingPreviousRadioMenuDoesNotOverwriteNewSelection()
    {
        var converter = new MenuIndexConverter();
        Assert.Equal(true, converter.Convert(1, typeof(bool), "1", CultureInfo.InvariantCulture));
        Assert.Equal(false, converter.Convert(1, typeof(bool), "0", CultureInfo.InvariantCulture));
        Assert.Equal(1, converter.ConvertBack(true, typeof(int), "1", CultureInfo.InvariantCulture));
        Assert.Same(BindingOperations.DoNothing, converter.ConvertBack(false, typeof(int), "0", CultureInfo.InvariantCulture));
    }
    [AvaloniaFact]
    public async Task StudioLayoutKeepsScrubbingAndExportUsableAtMinimumWindowSize()
    {
        var temporaryDirectory = Path.Combine(Path.GetTempPath(), "SpriteStudio-layout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDirectory);
        var path = Path.Combine(temporaryDirectory, "particle_glow.spr");
        await File.WriteAllBytesAsync(path, CreatePreviewFixture(), TestContext.Current.CancellationToken);
        var window = new MainWindow();
        try
        {
            window.Show(); window.UpdateLayout();
            await window.ViewModel.OpenPathAsync(path, TestContext.Current.CancellationToken);
            Assert.NotNull(window.FindControl<MenuItem>("FileMenu"));
            Assert.NotNull(window.FindControl<MenuItem>("ViewMenu"));
            var scrubber = window.FindControl<Slider>("FrameScrubber");
            Assert.NotNull(scrubber);
            scrubber.Value = 3;
            Assert.Equal(3, window.ViewModel.SelectedFrameIndex);
            await window.ViewModel.WaitForRenderAsync();
            window.ViewModel.BackgroundIndex = 2;
            await window.ViewModel.WaitForRenderAsync();
            Capture(window, "studio-dark-wide.png", 1240, 820);
            var compact = new MainWindow { Width = 960, Height = 640 };
            try
            {
                compact.Show();
                await compact.ViewModel.OpenPathAsync(path, TestContext.Current.CancellationToken);
                compact.ViewModel.SelectedFrameIndex = 3; compact.ViewModel.BackgroundIndex = 2;
                await compact.ViewModel.WaitForRenderAsync();
                compact.UpdateLayout();
                Capture(compact, "studio-dark-compact.png", 960, 640);
                Assert.True(compact.FindControl<Button>("ExportButton")!.IsEnabled);
                Assert.True(compact.PreviewSurface.Bounds.Width >= 300);
                Assert.True(compact.PreviewSurface.Bounds.Height >= 250);
            }
            finally { compact.Close(); }
            var fileMenu = window.FindControl<MenuItem>("FileMenu")!;
            fileMenu.IsSubMenuOpen = true;
            window.FindControl<MenuItem>("CompositeExportMenu")!.IsChecked = true;
            Assert.Equal(1, window.ViewModel.ExportModeIndex);
            fileMenu.IsSubMenuOpen = false;
            var preferences = window.FindControl<MenuItem>("SettingsMenu")!;
            preferences.IsSubMenuOpen = true;
            window.FindControl<MenuItem>("EnglishMenu")!.IsChecked = true;
            window.FindControl<MenuItem>("LightThemeMenu")!.IsChecked = true;
            Assert.Equal(1, window.ViewModel.LanguageIndex); Assert.Equal(1, window.ViewModel.ThemeIndex);
            preferences.IsSubMenuOpen = false;
            var details = window.FindControl<Border>("SpriteDetailsPanel");
            Assert.NotNull(details); Assert.True(details.IsVisible);
            window.UpdateLayout();
            var detailPosition = details.TranslatePoint(default, window)!.Value;
            var previewPosition = window.PreviewSurface.TranslatePoint(default, window)!.Value;
            Assert.True(detailPosition.X > previewPosition.X + window.PreviewSurface.Bounds.Width);
            Assert.Equal(window.ViewModel.Metadata, window.FindControl<SelectableTextBlock>("DetailsText")!.Text);
            Assert.Same(window.ViewModel.Current!.Document, window.FindControl<PaletteControl>("DetailsPalette")!.Document);
            Assert.Empty(window.OwnedWindows);
            var previewWidth = window.PreviewSurface.Bounds.Width;
            window.FindControl<MenuItem>("DetailsMenu")!.IsChecked = false; window.UpdateLayout();
            Assert.False(details.IsVisible); Assert.True(window.PreviewSurface.Bounds.Width > previewWidth);
            window.FindControl<MenuItem>("DetailsMenu")!.IsChecked = true; window.UpdateLayout();
            window.ViewModel.SelectedFrameIndex = 0;
            Assert.Equal(window.ViewModel.FrameStatus, window.FindControl<SelectableTextBlock>("DetailsFrameStatus")!.Text);
            Assert.Equal(window.ViewModel.Metadata, window.FindControl<SelectableTextBlock>("DetailsText")!.Text);
            await window.ViewModel.WaitForRenderAsync();
            Capture(window, "studio-light-english.png", 1240, 820);
        }
        finally { window.Close(); Directory.Delete(temporaryDirectory, true); }

        static void Capture(MainWindow target, string name, int width, int height)
        {
            target.UpdateLayout(); target.PreviewSurface.Fit();
            Assert.Equal(width, target.Bounds.Width); Assert.Equal(height, target.Bounds.Height);
            var directory = Path.GetFullPath("../../../../../artifacts/details-ui", AppContext.BaseDirectory);
            Directory.CreateDirectory(directory);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
            using var capture = target.CaptureRenderedFrame();
            Assert.NotNull(capture);
            Assert.Equal(width, capture.PixelSize.Width); Assert.Equal(height, capture.PixelSize.Height);
            var screenshot = Path.Combine(directory, name);
            capture.Save(screenshot, new PngBitmapEncoderOptions());
            using var rendered = SKBitmap.Decode(screenshot);
            var spritePoint = target.PreviewSurface.TranslatePoint(new Point(target.PreviewSurface.Bounds.Width / 2 + 10, target.PreviewSurface.Bounds.Height / 2 + 10), target);
            Assert.NotNull(spritePoint);
            Assert.True(rendered.GetPixel((int)spritePoint.Value.X, (int)spritePoint.Value.Y).Red > 200, "The screenshot must contain the sprite, not only the background.");
        }
    }

    private static byte[] CreatePreviewFixture()
    {
        var header = SpriteFixture.Create()[..810];
        BinaryPrimitives.WriteSingleLittleEndian(header.AsSpan(16), 45.254834f);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), 3);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(20), 64);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(24), 64);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(28), 8);
        for (var i = 0; i < 256; i++)
        {
            header[42 + i * 3] = 255;
            header[43 + i * 3] = (byte)(80 + i / 2);
            header[44 + i * 3] = (byte)(32 + i / 5);
        }
        using var data = new MemoryStream(); data.Write(header);
        using var writer = new BinaryWriter(data);
        for (var frame = 0; frame < 8; frame++)
        {
            writer.Write(0); writer.Write(-32); writer.Write(32); writer.Write(64); writer.Write(64);
            for (var y = 0; y < 64; y++)
                for (var x = 0; x < 64; x++)
                {
                    var radius = Math.Sqrt(Math.Pow(x - 31.5, 2) + Math.Pow(y - 31.5, 2));
                    writer.Write(radius > 24 + frame / 3d ? (byte)255 : (byte)Math.Clamp(230 - radius * 7 + (x / 4 % 2) * 12, 0, 254));
                }
        }
        return data.ToArray();
    }
    [AvaloniaFact]
    public async Task WindowLoadsFramesRecoversFromErrorsAndPlaysWithoutChangingInput()
    {
        var directory = Path.Combine(Path.GetTempPath(), "SpriteStudio-gui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "日本語.spr");
        var bytes = SpriteFixture.Create(group: true);
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
        var window = new MainWindow();
        try
        {
            window.Show(); var vm = window.ViewModel;
            await vm.OpenPathAsync(Path.Combine(directory, "missing.spr"), TestContext.Current.CancellationToken);
            Assert.NotEmpty(vm.ErrorMessage);
            await vm.OpenPathAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal("", vm.ErrorMessage); Assert.Equal(3, vm.FrameCount);
            Assert.NotNull(vm.PreviewImage); Assert.False(vm.IsBusy);
            Assert.True(window.FindControl<Button>("ExportButton")!.IsEnabled);
            var list = window.FindControl<ListBox>("FrameList")!;
            Assert.Equal(3, list.ItemCount);
            list.SelectedIndex = 1; Assert.Equal(1, vm.SelectedFrameIndex);
            vm.SelectedFrameIndex = 2; await vm.WaitForRenderAsync();
            Assert.Equal(2, vm.SelectedFrameIndex);
            vm.TogglePlayback(); Assert.True(vm.IsPlaying);
            vm.TogglePlayback(); Assert.False(vm.IsPlaying);
            vm.Zoom = 4; Assert.Equal(4, vm.Zoom);
            window.UpdateLayout();
            window.PreviewSurface.ZoomAt(new Point(100, 100), 2);
            Assert.Equal(8, vm.Zoom);
            window.PreviewSurface.Fit(); Assert.InRange(vm.Zoom, .03125, 64);
            vm.LanguageIndex = 1;
            Assert.Equal("Open SPR…", window.FindControl<Button>("OpenButton")!.Content);
            vm.ThemeIndex = 2; Assert.Equal(ThemeVariant.Dark, Avalonia.Application.Current!.RequestedThemeVariant);
            vm.LanguageIndex = 0;
            Assert.Equal("SPRを開く…", window.FindControl<Button>("OpenButton")!.Content);
            var artifactDirectory = Path.GetFullPath("../../../../../artifacts", AppContext.BaseDirectory);
            Directory.CreateDirectory(artifactDirectory);
            window.UpdateLayout();
            using (var capture = new RenderTargetBitmap(new PixelSize(1240, 820)))
            {
                capture.Render(window); capture.Save(Path.Combine(artifactDirectory, "gui-smoke-ja-dark.png"), new PngBitmapEncoderOptions());
            }
            Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        }
        finally { window.Close(); Directory.Delete(directory, true); }
    }

    [AvaloniaFact]
    public async Task RapidOpenAndCloseCannotPublishStaleDocument()
    {
        var path = Path.GetTempFileName();
        await File.WriteAllBytesAsync(path, SpriteFixture.Create(), TestContext.Current.CancellationToken);
        try
        {
            using var vm = new DesktopViewModel();
            var first = vm.OpenPathAsync(path + ".missing", TestContext.Current.CancellationToken);
            var second = vm.OpenPathAsync(path, TestContext.Current.CancellationToken);
            await Task.WhenAll(first, second);
            Assert.Equal(Path.GetFullPath(path), vm.Current?.SourcePath);
            Assert.Equal("", vm.ErrorMessage);
            using var closed = new DesktopViewModel();
            var pending = closed.OpenPathAsync(path, TestContext.Current.CancellationToken);
            closed.Dispose(); await pending;
            Assert.Null(closed.Current);
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task InvalidCustomColorCanRecoverAndExportThroughViewModel()
    {
        var path = Path.GetTempFileName(); var output = path + ".png";
        await File.WriteAllBytesAsync(path, SpriteFixture.Create(), TestContext.Current.CancellationToken);
        try
        {
            using var vm = new DesktopViewModel();
            await vm.OpenPathAsync(path, TestContext.Current.CancellationToken);
            vm.BackgroundIndex = 3; vm.CustomColor = "bad";
            await vm.WaitForRenderAsync(); Assert.NotEmpty(vm.ErrorMessage);
            vm.CustomColor = "#123456";
            await vm.WaitForRenderAsync(); Assert.Equal("", vm.ErrorMessage);
            vm.ExportModeIndex = 1;
            await vm.ExportAsync(output, false, TestContext.Current.CancellationToken);
            Assert.True(File.Exists(output)); Assert.False(vm.IsBusy);
        }
        finally { File.Delete(path); File.Delete(output); }
    }

    [AvaloniaFact]
    public async Task CancelDuringInitialRenderKeepsDocumentUnpublished()
    {
        var path = Path.GetTempFileName();
        await File.WriteAllBytesAsync(path, SpriteFixture.Create(), TestContext.Current.CancellationToken);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<RgbaImage> Render(SpriteDocument document, SpriteFrame frame, RenderSettings settings, CancellationToken token)
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
            return SpriteRenderer.Render(document, frame, settings, token);
        }
        try
        {
            using var vm = new DesktopViewModel(Render);
            var pending = vm.OpenPathAsync(path, TestContext.Current.CancellationToken);
            await started.Task.WaitAsync(TestContext.Current.CancellationToken);
            vm.Cancel(); await pending;
            Assert.Null(vm.Current); Assert.Null(vm.PreviewImage); Assert.False(vm.IsBusy);
            Assert.Equal(vm.Strings["Cancelled"], vm.Status);
        }
        finally { File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task SlowRenderFinishesAndPublishesMatchingFrameBeforeLatestRequest()
    {
        var path = Path.GetTempFileName();
        await File.WriteAllBytesAsync(path, SpriteFixture.Create(group: true), TestContext.Current.CancellationToken);
        var gate = false;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken runningToken = default;
        async Task<RgbaImage> Render(SpriteDocument document, SpriteFrame frame, RenderSettings settings, CancellationToken token)
        {
            if (gate) { if (!started.Task.IsCompleted) runningToken = token; started.TrySetResult(); await release.Task.WaitAsync(token); }
            return SpriteRenderer.Render(document, frame, settings, token);
        }
        try
        {
            using var vm = new DesktopViewModel(Render);
            await vm.OpenPathAsync(path, TestContext.Current.CancellationToken);
            var originalFrame = vm.PreviewFrame;
            gate = true; vm.SelectedFrameIndex = 1;
            await started.Task.WaitAsync(TestContext.Current.CancellationToken);
            vm.SelectedFrameIndex = 2;
            Assert.False(runningToken.IsCancellationRequested);
            Assert.Same(originalFrame, vm.PreviewFrame);
            release.TrySetResult(); await vm.WaitForRenderAsync();
            Assert.Same(vm.SelectedFrame, vm.PreviewFrame);
            Assert.Equal((byte)3, vm.PreviewImage!.Pixels[0]);
        }
        finally { release.TrySetResult(); File.Delete(path); }
    }

    [AvaloniaFact]
    public async Task ExportSelectionPausesAndKeepsFrameChosenBeforeDialog()
    {
        var path = Path.GetTempFileName(); var output = path + ".png";
        await File.WriteAllBytesAsync(path, SpriteFixture.Create(group: true), TestContext.Current.CancellationToken);
        try
        {
            using var vm = new DesktopViewModel();
            await vm.OpenPathAsync(path, TestContext.Current.CancellationToken);
            vm.TogglePlayback();
            var selection = vm.CaptureExportSelection();
            Assert.NotNull(selection); Assert.False(vm.IsPlaying);
            vm.SelectedFrameIndex = 2; await vm.WaitForRenderAsync();
            await vm.ExportAsync(output, false, TestContext.Current.CancellationToken, selection);
            using var png = SKBitmap.Decode(output);
            Assert.Equal(new SKColor(0, 255, 0, 255), png.GetPixel(0, 0));
        }
        finally { File.Delete(path); File.Delete(output); }
    }
}
