using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Imaging;
using SpriteStudio.Tests;
using Xunit;

namespace SpriteStudio.Desktop.Tests;

public sealed class EditorWindowTests
{
    [AvaloniaFact]
    public async Task RightDetailsFollowEditsUndoAndDocumentReplacement()
    {
        var window = new MainWindow(); window.Show();
        try
        {
            Assert.True(Find<TextBlock>(window, "DetailsEmpty").IsVisible);
            Assert.Null(Find<PaletteControl>(window, "DetailsPalette").Document);
            await window.ViewModel.NewDocumentAsync(TestContext.Current.CancellationToken);
            Assert.False(Find<TextBlock>(window, "DetailsEmpty").IsVisible);
            var original = window.ViewModel.Current!.Document;
            await window.ViewModel.EditAsync(doc => SpriteEdits.SetPaletteColor(SpriteEdits.SetOrigin(doc, 0, -17, 23), 0, new(12, 34, 56)),
                TestContext.Current.CancellationToken);
            Assert.Contains("(-17, 23)", Find<SelectableTextBlock>(window, "DetailsText").Text!);
            Assert.Equal(new Rgb24(12, 34, 56), Find<PaletteControl>(window, "DetailsPalette").Document!.Palette[0]);
            window.ViewModel.UndoEdit();
            Assert.Same(original, Find<PaletteControl>(window, "DetailsPalette").Document);
            Assert.DoesNotContain("(-17, 23)", Find<SelectableTextBlock>(window, "DetailsText").Text!);
            await window.ViewModel.NewDocumentAsync(TestContext.Current.CancellationToken);
            Assert.Same(window.ViewModel.Current!.Document, Find<PaletteControl>(window, "DetailsPalette").Document);
            Assert.Equal(window.ViewModel.Metadata, Find<SelectableTextBlock>(window, "DetailsText").Text);
            Assert.Empty(window.OwnedWindows);
        }
        finally { await CloseDiscardAsync(window); }
    }

    [AvaloniaFact]
    public async Task MovingAFrameKeepsThatFrameSelectedAndDeleteUsesThatSelection()
    {
        var window = new MainWindow(); window.Show();
        try
        {
            await window.ViewModel.NewDocumentAsync(TestContext.Current.CancellationToken);
            var original = window.ViewModel.SelectedFrame!;
            await window.ViewModel.EditAsync(doc => SpriteEdits.AppendFrames(doc, [original with { OriginX = 11 }, original with { OriginX = 22 }]), TestContext.Current.CancellationToken);
            window.ViewModel.SelectedFrameIndex = 2;
            Click(window, "MoveFrameUpButton"); await window.ViewModel.WaitForIdleAsync().WaitAsync(TestContext.Current.CancellationToken);
            Assert.Equal(1, window.ViewModel.SelectedFrameIndex);
            Assert.Equal(22, window.ViewModel.SelectedFrame!.OriginX);
            Click(window, "DeleteFrameButton"); await window.ViewModel.WaitForIdleAsync().WaitAsync(TestContext.Current.CancellationToken);
            Assert.Equal(2, window.ViewModel.FrameCount);
            Assert.DoesNotContain(window.ViewModel.Current!.Document.Flatten(), frame => frame.Frame.OriginX == 22);
        }
        finally { await CloseDiscardAsync(window); }
    }

    [AvaloniaFact]
    public async Task NewRequestRequiresSaveDiscardOrCancel()
    {
        var window = new MainWindow(); window.Show();
        try
        {
            await window.ViewModel.NewDocumentAsync(TestContext.Current.CancellationToken);
            var document = window.ViewModel.Current!.Document;
            var pending = window.NewDocumentAsync();
            Click(Assert.Single(window.OwnedWindows), "CancelButton");
            Assert.False(await pending);
            Assert.Same(document, window.ViewModel.Current.Document);
            pending = window.NewDocumentAsync();
            Click(Assert.Single(window.OwnedWindows), "DiscardButton");
            Assert.True(await pending);
            Assert.NotSame(document, window.ViewModel.Current.Document);
            Assert.True(window.ViewModel.IsDirty);
        }
        finally { await CloseDiscardAsync(window); }
    }

    [AvaloniaFact]
    public async Task FailedSaveDuringCloseLeavesTheDocumentAndWindowOpen()
    {
        var directory = Path.Combine(Path.GetTempPath(), "sprite-close-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.spr");
        File.WriteAllBytes(source, SpriteFixture.Create());
        var window = new MainWindow(); window.Show();
        try
        {
            await window.ViewModel.OpenPathAsync(source, TestContext.Current.CancellationToken);
            await window.ViewModel.EditAsync(doc => SpriteEdits.SetOrigin(doc, 0, 10, 20), TestContext.Current.CancellationToken);
            var external = SpriteFixture.WithInt(SpriteFixture.Create(), 814, -99);
            File.WriteAllBytes(source, external);
            window.Close();
            Click(Assert.Single(window.OwnedWindows), "SaveButton");
            await UntilAsync(() => window.ViewModel.HasError);
            await window.ViewModel.WaitForIdleAsync().WaitAsync(TestContext.Current.CancellationToken);
            Assert.True(window.IsVisible); Assert.True(window.ViewModel.IsDirty);
            Assert.Equal(external, File.ReadAllBytes(source));
            window.Close(); Click(Assert.Single(window.OwnedWindows), "CancelButton");
            await Task.Yield(); await Task.Yield();
            Assert.True(window.IsVisible);
        }
        finally { await CloseDiscardAsync(window); Directory.Delete(directory, true); }
    }

    [AvaloniaFact]
    public async Task EditorControlsFitAtBothSizesAndProduceActualUiImages()
    {
        foreach (var size in new[] { (Width: 1240, Height: 820, Name: "editor-wide.png"), (Width: 960, Height: 640, Name: "editor-compact.png") })
        {
            var window = new MainWindow { Width = size.Width, Height = size.Height }; window.Show();
            try
            {
                var pixels = new byte[64 * 64 * 4];
                for (var y = 0; y < 64; y++) for (var x = 0; x < 64; x++)
                {
                    var offset = (y * 64 + x) * 4;
                    var distance = Math.Sqrt((x - 32) * (x - 32) + (y - 32) * (y - 32));
                    pixels[offset] = 255; pixels[offset + 1] = (byte)Math.Clamp(220 - distance * 4, 40, 220); pixels[offset + 2] = 36;
                    pixels[offset + 3] = distance < 27 ? (byte)255 : (byte)0;
                }
                await window.ViewModel.ImportImagesAsync([new RgbaImage(64, 64, pixels), new RgbaImage(64, 64, pixels)],
                    new(SpriteTextureFormat.AlphaTest, false, 128, new(255, 255, 255)), cancellationToken: TestContext.Current.CancellationToken);
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(2); window.PreviewSurface.Fit();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                foreach (var name in new[] { "SaveButton", "ExportButton", "MoveFrameUpButton", "MoveFrameDownButton" })
                {
                    var control = Find<Button>(window, name);
                    Assert.True(control.Bounds.Width > 0);
                    Assert.True(control.TranslatePoint(new Point(control.Bounds.Width, 0), window)!.Value.X <= window.Bounds.Width);
                }
                var artifactDirectory = Path.Combine(RepositoryRoot(), "artifacts", "details-ui");
                Directory.CreateDirectory(artifactDirectory);
                using var image = window.CaptureRenderedFrame();
                Assert.NotNull(image); Assert.Equal(size.Width, image.PixelSize.Width);
                image.Save(Path.Combine(artifactDirectory, size.Name), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }
            finally { await CloseDiscardAsync(window); }
        }
    }

    [AvaloniaFact]
    public async Task LanguageChangeUpdatesTheUntitledDocumentNameInTheWindow()
    {
        var window = new MainWindow(); window.Show();
        try
        {
            await window.ViewModel.NewDocumentAsync(TestContext.Current.CancellationToken);
            window.ViewModel.LanguageIndex = 1;
            Assert.Equal("Untitled.spr", Find<TextBlock>(window, "DocumentName").Text);
        }
        finally { await CloseDiscardAsync(window); }
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Build.props"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [AvaloniaFact]
    public async Task ExplicitPaletteRegenerationDoesNotDefaultToTheInapplicableKeepMode()
    {
        var window = new MainWindow(); window.Show();
        try
        {
            await window.ViewModel.NewDocumentAsync(TestContext.Current.CancellationToken);
            window.FindControl<MenuItem>("RegeneratePaletteMenu")!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var dialog = Assert.Single(window.OwnedWindows);
            try
            {
                Assert.False(Find<CheckBox>(dialog, "KeepPaletteInput").IsVisible);
                Assert.False(Find<CheckBox>(dialog, "KeepPaletteInput").IsChecked);
            }
            finally { dialog.Close(); await Task.Yield(); }
        }
        finally { await CloseDiscardAsync(window); }
    }

    private static T Find<T>(Window window, string name) where T : Control
        => Assert.Single(window.GetLogicalDescendants().OfType<T>().Distinct(), control => control.Name == name);
    private static void Click(Window window, string name) => Find<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(condition());
    }
    private static async Task CloseDiscardAsync(MainWindow window)
    {
        if (!window.IsVisible) return;
        await window.ViewModel.WaitForIdleAsync().WaitAsync(TestContext.Current.CancellationToken);
        await Task.Yield(); await Task.Yield();
        window.Close();
        if (window.OwnedWindows.FirstOrDefault() is { } dialog) Click(dialog, "DiscardButton");
        await UntilAsync(() => !window.IsVisible);
    }
}
