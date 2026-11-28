using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Imaging;
using Xunit;

namespace SpriteStudio.Desktop.Tests;

public sealed class ImportPickerTests
{
    [AvaloniaFact]
    public async Task ImportComparisonKeepsActionsVisibleAtWideAndNarrowWidthsInBothLanguages()
    {
        var pixels = new byte[64 * 64 * 4];
        for (var y = 0; y < 64; y++)
            for (var x = 0; x < 64; x++)
            {
                var offset = (y * 64 + x) * 4;
                var inside = (x - 32) * (x - 32) + (y - 32) * (y - 32) < 22 * 22;
                pixels[offset] = inside ? (byte)245 : (byte)18;
                pixels[offset + 1] = inside ? (byte)(180 - y) : (byte)72;
                pixels[offset + 2] = inside ? (byte)48 : (byte)200;
                pixels[offset + 3] = 255;
            }
        var image = new RgbaImage(64, 64, pixels);
        var directory = Path.GetFullPath("../../../../../artifacts/picker-ui", AppContext.BaseDirectory);
        Directory.CreateDirectory(directory);
        for (var language = 0; language < 2; language++)
        {
            var owner = new Window(); owner.Show();
            try
            {
                var strings = new Localization(); strings.SetLanguage(language);
                var pending = EditorDialogs.ImportAsync(owner, strings, new(false, SpriteTextureFormat.AlphaTest, 2,
                    Sources: [new("sample-01.png", image), new("sample-02.png", image)]),
                    (choice, index, token) => SpriteImportService.PreviewAsync(null, [image, image],
                        new(choice.Format, choice.KeepPalette, choice.AlphaThreshold, choice.Tint, choice.ColorKey, choice.LuminanceAlpha),
                        false, 0, token, index));
                var dialog = Assert.Single(owner.OwnedWindows); dialog.UpdateLayout();
                Click(dialog, "PickColorButton");
                var source = Find<PreviewControl>(dialog, "ImportSourcePreview");
                PointerClick(dialog, source, new(source.Bounds.Width / 2 - 28 * source.Zoom, source.Bounds.Height / 2));
                await Ready(dialog);
                Assert.Equal("#1248C8", Find<TextBox>(dialog, "ColorKeyRgbInput").Text);
                foreach (var width in new[] { 1040, 480 })
                {
                    dialog.Width = width; dialog.UpdateLayout();
                    var apply = Find<Button>(dialog, "ApplyButton");
                    var position = apply.TranslatePoint(default, dialog)!.Value;
                    Assert.InRange(position.Y, 0, dialog.Bounds.Height - apply.Bounds.Height);
                    Assert.InRange(position.X, 0, dialog.Bounds.Width - apply.Bounds.Width);
                    Assert.Equal(width < 760, Find<ComboBox>(dialog, "ImportViewInput").IsVisible);
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
                    using var screenshot = dialog.CaptureRenderedFrame(); Assert.NotNull(screenshot);
                    screenshot.Save(Path.Combine(directory, $"import-{(language == 0 ? "ja" : "en")}-{width}.png"), new PngBitmapEncoderOptions());
                }
                dialog.Close(); Assert.Null(await pending);
            }
            finally { owner.Close(); }
        }
    }

    [AvaloniaFact]
    public void SamplingIncludesFrameOriginZoomAndPanAndExcludesImageEdges()
    {
        var surface = new PreviewControl { Frame = new(-1, 1, 2, 1, []),
            Image = new(2, 1, [12, 34, 56, 200, 90, 80, 70, 0]), Zoom = 10 };
        var owner = new Window { Width = 600, Height = 400, Content = surface }; owner.Show();
        try
        {
            owner.UpdateLayout();
            var center = new Point(surface.Bounds.Width / 2, surface.Bounds.Height / 2);
            Assert.True(surface.TryGetPixel(center + new Vector(-5, -5), out var first));
            Assert.Equal(new ImagePixel(0, 0, new(12, 34, 56), 200), first);
            Assert.True(surface.TryGetPixel(center + new Vector(5, -5), out var second));
            Assert.Equal(new ImagePixel(1, 0, new(90, 80, 70), 0), second);
            Assert.False(surface.TryGetPixel(center + new Vector(10, -5), out _));
            Assert.False(surface.TryGetPixel(center + new Vector(-10.01, -5), out _));
            Assert.False(surface.TryGetPixel(center + new Vector(-5, 0), out _));
            var anchor = center + new Vector(-5, -5);
            surface.ZoomAt(anchor, 2);
            Assert.True(surface.TryGetPixel(anchor, out first));
            Assert.Equal(new Rgb24(12, 34, 56), first.Color);
            var top = surface.TranslatePoint(anchor, owner)!.Value;
            owner.MouseDown(top, MouseButton.Middle); owner.MouseMove(top + new Vector(30, 20));
            owner.MouseUp(top + new Vector(30, 20), MouseButton.Middle);
            Assert.True(surface.TryGetPixel(anchor + new Vector(30, 20), out first));
            Assert.Equal(new ImagePixel(0, 0, new(12, 34, 56), 200), first);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public async Task PickingReadsOriginalPixelsAndRefreshesOnlyAfterExplicitSelection()
    {
        var owner = new Window(); owner.Show();
        var pixels = new byte[] { 12, 34, 56, 255, 90, 80, 70, 0 };
        try
        {
            var pending = EditorDialogs.ImportAsync(owner, new(), new(true, SpriteTextureFormat.AlphaTest, 1,
                Sources: [new("sample.png", new(2, 1, pixels))]),
                (_, _) => Task.FromResult(new RgbaImage(2, 1, [255, 0, 0, 255, 0, 255, 0, 255])));
            var dialog = Assert.Single(owner.OwnedWindows); dialog.UpdateLayout();
            var source = Find<PreviewControl>(dialog, "ImportSourcePreview");
            await Ready(dialog);
            Click(dialog, "PickColorButton"); Assert.True(source.IsPickingColor);
            var left = new Point(source.Bounds.Width / 2 - source.Zoom / 2, source.Bounds.Height / 2);
            var right = left + new Vector(source.Zoom, 0);
            // Transparent pixels and checkerboard do not commit a hidden RGB value.
            PointerClick(dialog, source, right);
            Assert.True(source.IsPickingColor); Assert.False(Find<CheckBox>(dialog, "ColorKeyInput").IsChecked);
            PointerClick(dialog, source, new(1, 1)); Assert.True(source.IsPickingColor);
            dialog.MouseMove(source.TranslatePoint(left, dialog)!.Value);
            Assert.Equal("#0000FF", Find<TextBox>(dialog, "ColorKeyRgbInput").Text);
            PointerClick(dialog, source, left);
            Assert.False(source.IsPickingColor);
            Assert.Equal("#0C2238", Find<TextBox>(dialog, "ColorKeyRgbInput").Text);
            Assert.True(Find<CheckBox>(dialog, "ColorKeyInput").IsChecked);
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            await Ready(dialog);
            Assert.Equal(new byte[] { 12, 34, 56, 255, 90, 80, 70, 0 }, pixels);
            Click(dialog, "ApplyButton");
            var result = await pending;
            Assert.Equal(new Rgb24(12, 34, 56), result!.ColorKey);
            Assert.True(result.KeepPalette); Assert.Equal(SpriteTextureFormat.AlphaTest, result.Format);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public async Task ASlowPreviousImageCannotReplaceTheLatestImagePreview()
    {
        var owner = new Window(); owner.Show();
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new TaskCompletionSource<RgbaImage>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var pending = EditorDialogs.ImportAsync(owner, new(), new(false, SpriteTextureFormat.AlphaTest, 2,
                Sources: [new("first.png", new(1, 1, [10, 20, 30, 255])), new("second.png", new(1, 1, [40, 50, 60, 255]))]),
                (_, index, token) =>
                {
                    if (index == 0) { started.TrySetResult(token); return first.Task; }
                    return Task.FromResult(new RgbaImage(1, 1, [2, 0, 0, 255]));
                });
            var token = await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            var dialog = Assert.Single(owner.OwnedWindows);
            Find<ComboBox>(dialog, "ImportSourceInput").SelectedIndex = 1;
            Assert.True(token.IsCancellationRequested);
            await Ready(dialog);
            first.TrySetResult(new(1, 1, [1, 0, 0, 255]));
            await Task.Delay(30, TestContext.Current.CancellationToken);
            Assert.Equal(2, Find<PreviewControl>(dialog, "ImportPreview").Image!.Pixels[0]);
            dialog.Close(); Assert.Null(await pending);
        }
        finally { first.TrySetCanceled(); owner.Close(); }
    }

    [AvaloniaFact]
    public async Task SwitchingImagesUpdatesBothViewsAndEscapeCancelsOnlyThePickerFirst()
    {
        var owner = new Window(); owner.Show();
        try
        {
            var pending = EditorDialogs.ImportAsync(owner, new(), new(false, SpriteTextureFormat.AlphaTest, 2,
                Sources: [new("first.png", new(1, 1, [10, 20, 30, 255])), new("second.png", new(1, 1, [40, 50, 60, 255]))]),
                (_, index, _) => Task.FromResult(new RgbaImage(1, 1, [(byte)(index + 1), 0, 0, 255])));
            var dialog = Assert.Single(owner.OwnedWindows);
            var source = Find<PreviewControl>(dialog, "ImportSourcePreview");
            await Ready(dialog); Click(dialog, "PickColorButton");
            Find<ComboBox>(dialog, "ImportSourceInput").SelectedIndex = 1;
            Assert.False(source.IsPickingColor); Assert.Equal(40, source.Image!.Pixels[0]);
            await Ready(dialog); Assert.Equal(2, Find<PreviewControl>(dialog, "ImportPreview").Image!.Pixels[0]);
            dialog.Width = 560; dialog.UpdateLayout();
            Assert.True(Find<ComboBox>(dialog, "ImportViewInput").IsVisible);
            Find<ComboBox>(dialog, "ImportViewInput").SelectedIndex = 1;
            Click(dialog, "PickColorButton");
            Assert.Equal(0, Find<ComboBox>(dialog, "ImportViewInput").SelectedIndex);
            Find<Button>(dialog, "PickColorButton").Focus();
            dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); dialog.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.False(source.IsPickingColor); Assert.True(dialog.IsVisible); Assert.False(pending.IsCompleted);
            Click(dialog, "PickColorButton");
            Find<ComboBox>(dialog, "FormatInput").SelectedIndex = (int)SpriteTextureFormat.Normal;
            Assert.False(source.IsPickingColor); Assert.False(Find<Button>(dialog, "PickColorButton").IsEnabled);
            Find<Button>(dialog, "CancelButton").Focus(); dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Null(await pending);
        }
        finally { owner.Close(); }
    }

    private static void PointerClick(Window window, Control control, Point point)
    {
        window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
        var translated = control.TranslatePoint(point, window)!.Value;
        window.MouseDown(translated, MouseButton.Left); window.MouseUp(translated, MouseButton.Left);
    }
    private static async Task Ready(Window window)
    {
        for (var i = 0; i < 300 && !Find<Button>(window, "ApplyButton").IsEnabled; i++)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(Find<Button>(window, "ApplyButton").IsEnabled);
    }
    private static T Find<T>(Window window, string name) where T : Control => Assert.Single(window.GetLogicalDescendants().OfType<T>(), c => c.Name == name);
    private static void Click(Window window, string name) => Find<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
