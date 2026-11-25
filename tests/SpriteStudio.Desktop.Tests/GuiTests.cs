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

[assembly: AvaloniaTestApplication(typeof(SpriteStudio.Desktop.Tests.TestAppBuilder))]

namespace SpriteStudio.Desktop.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class GuiTests
{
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
