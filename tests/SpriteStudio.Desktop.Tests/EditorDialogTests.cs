using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using SpriteStudio.Imaging;
using SpriteStudio.Tests;
using Xunit;

namespace SpriteStudio.Desktop.Tests;

public sealed class EditorDialogTests
{
    [AvaloniaFact]
    public async Task ImportOffersDiscoverablePickerButDisablesItWithoutSourcePixels()
    {
        var owner = new Window(); owner.Show();
        try
        {
            var pending = EditorDialogs.ImportAsync(owner, new(), new(false, SpriteTextureFormat.AlphaTest, 1),
                (_, _) => Task.FromResult(new RgbaImage(1, 1, [1, 2, 3, 255])));
            var dialog = Assert.Single(owner.OwnedWindows);
            Assert.False(Find<Button>(dialog, "PickColorButton").IsEnabled);
            dialog.Close(); Assert.Null(await pending);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public async Task CancelingAConfirmationClosesTheDialogAndKeepsTheOwnerOpen()
    {
        var owner = new Window(); owner.Show();
        try
        {
            using var cancellation = new CancellationTokenSource();
            var pending = EditorDialogs.ConfirmAsync(owner, new(), "Synthetic confirmation", cancellation.Token);
            Assert.Single(owner.OwnedWindows);
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await pending);
            Assert.Empty(owner.OwnedWindows); Assert.True(owner.IsVisible);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public async Task ImportPreviewsAutomaticallyAndCoalescesRapidSettingsChanges()
    {
        var owner = new Window(); owner.Show();
        var choices = new System.Collections.Concurrent.ConcurrentQueue<ImportChoice>();
        try
        {
            var pending = EditorDialogs.ImportAsync(owner, new(), new(false, SpriteTextureFormat.AlphaTest, 1),
                (choice, _) =>
                {
                    choices.Enqueue(choice);
                    return Task.FromResult(new RgbaImage(1, 1, [choice.AlphaThreshold, 0, 0, 255]));
                });
            var dialog = Assert.Single(owner.OwnedWindows);
            var threshold = Find<TextBox>(dialog, "ThresholdInput");
            threshold.Text = "129"; threshold.Text = "130"; threshold.Text = "131";
            await UntilAsync(() => Find<Button>(dialog, "ApplyButton").IsEnabled);
            Assert.Equal(131, Assert.Single(choices).AlphaThreshold);
            Assert.False(Find<Button>(dialog, "PreviewButton").IsVisible);
            Assert.Equal(131, Find<PreviewControl>(dialog, "ImportPreview").Image!.Pixels[0]);
            threshold.Text = "132";
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            Assert.Equal(131, Find<PreviewControl>(dialog, "ImportPreview").Image!.Pixels[0]);
            await UntilAsync(() => Find<Button>(dialog, "ApplyButton").IsEnabled);
            Assert.Equal(2, choices.Count);
            Assert.Equal(132, Find<PreviewControl>(dialog, "ImportPreview").Image!.Pixels[0]);
            Click(dialog, "ApplyButton");
            Assert.Equal(132, (await pending)!.AlphaThreshold);
        }
        finally { owner.Close(); }
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(condition(), "Expected the automatic preview to finish.");
    }

    [AvaloniaFact]
    public async Task InvalidHeaderCannotApplyAndWindowCloseCancels()
    {
        var owner = new Window(); owner.Show();
        try
        {
            var pending = EditorDialogs.HeaderAsync(owner, new(), Document());
            if (pending.IsCompleted) await pending;
            var dialog = Assert.Single(owner.OwnedWindows);
            Find<TextBox>(dialog, "RadiusInput").Text = "NaN";
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            Assert.NotEmpty(Find<TextBlock>(dialog, "ValidationMessage").Text!);
            Find<TextBox>(dialog, "RadiusInput").Text = "12.5";
            Assert.True(Find<Button>(dialog, "ApplyButton").IsEnabled);
            dialog.Close();
            Assert.Null(await pending);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public async Task FrameGroupPaletteAndHeaderReturnValidatedEdits()
    {
        var owner = new Window(); owner.Show();
        try
        {
            var frame = EditorDialogs.FrameAsync(owner, new(), Document(), 1);
            if (frame.IsCompleted) await frame;
            var dialog = Assert.Single(owner.OwnedWindows);
            Find<TextBox>(dialog, "DurationInput").Text = "0";
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            Find<TextBox>(dialog, "DurationInput").Text = "0.25";
            Find<TextBox>(dialog, "OriginXInput").Text = "-16";
            Click(dialog, "ApplyButton");
            Assert.Equal(new FrameEdit(-16, -4, .25f), await frame);

            var single = EditorDialogs.FrameAsync(owner, new(), Document(), 0);
            dialog = Assert.Single(owner.OwnedWindows);
            Assert.DoesNotContain(dialog.GetLogicalDescendants().OfType<TextBox>(), input => input.Name == "DurationInput");
            Click(dialog, "ApplyButton"); Assert.Null((await single)!.DurationSeconds);

            var palette = EditorDialogs.PaletteAsync(owner, new(), Document());
            dialog = Assert.Single(owner.OwnedWindows);
            Find<TextBox>(dialog, "PaletteIndexInput").Text = "256";
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            Find<TextBox>(dialog, "PaletteIndexInput").Text = "4";
            Assert.Equal("#04FB02", Find<TextBox>(dialog, "ColorInput").Text!.ToUpperInvariant());
            Find<TextBox>(dialog, "ColorInput").Text = "#123456";
            Click(dialog, "ApplyButton");
            Assert.Equal(new PaletteEdit(4, new(18, 52, 86)), await palette);

            var group = EditorDialogs.GroupAsync(owner, new(), 3);
            dialog = Assert.Single(owner.OwnedWindows);
            Find<TextBox>(dialog, "CountInput").Text = "4";
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            Find<TextBox>(dialog, "CountInput").Text = "1";
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            Find<TextBox>(dialog, "CountInput").Text = "2";
            Click(dialog, "ApplyButton"); Assert.Equal(2, (await group)!.Count);

            var header = EditorDialogs.HeaderAsync(owner, new(), Document());
            dialog = Assert.Single(owner.OwnedWindows);
            Find<ComboBox>(dialog, "OrientationInput").SelectedIndex = 3;
            Find<TextBox>(dialog, "BeamInput").Text = "2";
            Click(dialog, "ApplyButton");
            Assert.Equal(SpriteOrientation.Oriented, (await header)!.Orientation);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public async Task UnsavedChoicesAndConfirmationRequireExplicitAction()
    {
        var owner = new Window(); owner.Show();
        try
        {
            foreach (var choice in new[] { UnsavedChoice.Save, UnsavedChoice.Discard, UnsavedChoice.Cancel })
            {
                var pending = EditorDialogs.UnsavedAsync(owner, new(), "example.spr");
                var dialog = Assert.Single(owner.OwnedWindows);
                Assert.True(Find<Button>(dialog, "SaveButton").IsDefault);
                Click(dialog, choice + "Button"); Assert.Equal(choice, await pending);
            }
            var closed = EditorDialogs.UnsavedAsync(owner, new(), "example.spr");
            Assert.Single(owner.OwnedWindows).Close(); Assert.Equal(UnsavedChoice.Cancel, await closed);
            var confirm = EditorDialogs.ConfirmAsync(owner, new(), "Example confirmation");
            Assert.Single(owner.OwnedWindows).Close(); Assert.False(await confirm);
            confirm = EditorDialogs.ConfirmAsync(owner, new(), "Example confirmation");
            Click(Assert.Single(owner.OwnedWindows), "ApplyButton"); Assert.True(await confirm);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public async Task ImportRejectsStalePreviewAndCancelsOnSettingsChangeAndClose()
    {
        var owner = new Window(); owner.Show();
        var firstStarted = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStarted = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new TaskCompletionSource<RgbaImage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<RgbaImage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        Task<RgbaImage> Preview(ImportChoice choice, CancellationToken token)
        {
            if (Interlocked.Increment(ref calls) == 1) { firstStarted.TrySetResult(token); return first.Task; }
            secondStarted.TrySetResult(token); return second.Task;
        }
        try
        {
            var pending = EditorDialogs.ImportAsync(owner, new(), new(true, SpriteTextureFormat.AlphaTest, 1), Preview);
            if (pending.IsCompleted) await pending;
            var dialog = Assert.Single(owner.OwnedWindows);
            Assert.True(Find<CheckBox>(dialog, "KeepPaletteInput").IsChecked);
            Assert.False(Find<ComboBox>(dialog, "FormatInput").IsEnabled);
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            var token = await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Find<TextBox>(dialog, "ThresholdInput").Text = "129";
            Assert.True(token.IsCancellationRequested);
            first.TrySetResult(new(1, 1, [255, 0, 0, 255]));
            await Task.Yield(); await Task.Yield();
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            var currentToken = await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            dialog.Close(); Assert.Null(await pending);
            Assert.True(currentToken.IsCancellationRequested);
            second.TrySetResult(new(1, 1, [0, 255, 0, 255]));
            await Task.Yield();
        }
        finally { first.TrySetCanceled(); second.TrySetCanceled(); owner.Close(); }
    }

    [AvaloniaFact]
    public async Task ImportAutomaticallyPreviewsOnOpenAndOffersRetryOnlyAfterFailure()
    {
        var owner = new Window(); owner.Show();
        var success = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var fail = true;
            var pending = EditorDialogs.ImportAsync(owner, new(), new(false, SpriteTextureFormat.Normal, 0), (_, _) =>
            {
                if (fail) throw new InvalidOperationException("Synthetic preview failure.");
                success.TrySetResult(); return Task.FromResult(new RgbaImage(1, 1, [255, 0, 0, 255]));
            });
            if (pending.IsCompleted) await pending;
            var dialog = Assert.Single(owner.OwnedWindows);
            Assert.False(Find<CheckBox>(dialog, "KeepPaletteInput").IsVisible);
            Assert.Equal(3, Find<ComboBox>(dialog, "FormatInput").SelectedIndex);
            Assert.False(Find<Button>(dialog, "PreviewButton").IsVisible);
            await UntilAsync(() => Find<Button>(dialog, "PreviewButton").IsVisible);
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            Assert.NotEmpty(Find<TextBlock>(dialog, "ValidationMessage").Text!);
            fail = false; Click(dialog, "PreviewButton");
            await success.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            await UntilAsync(() => Find<Button>(dialog, "ApplyButton").IsEnabled);
            Assert.False(Find<Button>(dialog, "PreviewButton").IsVisible);
            Assert.True(Find<Button>(dialog, "ApplyButton").IsEnabled);
            Capture(dialog, "import-preview.png");
            Click(dialog, "ApplyButton");
            Assert.Equal(new ImportChoice(SpriteTextureFormat.AlphaTest, false, 128, new(255, 255, 255)), await pending);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public async Task ImportDisabledModeFieldsDoNotTrapValidation()
    {
        var owner = new Window(); owner.Show();
        try
        {
            var pending = EditorDialogs.ImportAsync(owner, new(), new(false, SpriteTextureFormat.Normal, 0),
                (_, _) => Task.FromResult(new RgbaImage(1, 1, [0, 0, 0, 255])));
            var dialog = Assert.Single(owner.OwnedWindows);
            Find<TextBox>(dialog, "ThresholdInput").Text = "invalid";
            Assert.False(Find<Button>(dialog, "PreviewButton").IsEnabled);
            Find<ComboBox>(dialog, "FormatInput").SelectedIndex = 0;
            Assert.False(Find<TextBox>(dialog, "ThresholdInput").IsEnabled);
            Assert.True(Find<Button>(dialog, "PreviewButton").IsEnabled);
            dialog.Close(); Assert.Null(await pending);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public async Task BmpTransparencyIsExplicitAndInactiveFieldsDoNotBlockPreview()
    {
        var owner = new Window(); owner.Show();
        try
        {
            var pending = EditorDialogs.ImportAsync(owner, new(), new(false, SpriteTextureFormat.AlphaTest, 1),
                (_, _) => Task.FromResult(new RgbaImage(1, 1, [0, 0, 255, 0])));
            var dialog = Assert.Single(owner.OwnedWindows);
            Assert.False(Find<CheckBox>(dialog, "ColorKeyInput").IsChecked);
            Assert.False(Find<CheckBox>(dialog, "LuminanceInput").IsChecked);
            Find<TextBox>(dialog, "ColorKeyRgbInput").Text = "invalid";
            Assert.True(Find<Button>(dialog, "PreviewButton").IsEnabled);
            Find<CheckBox>(dialog, "ColorKeyInput").IsChecked = true;
            Assert.False(Find<Button>(dialog, "PreviewButton").IsEnabled);
            Find<TextBox>(dialog, "ColorKeyRgbInput").Text = "#0000FF";
            Find<TextBox>(dialog, "ThresholdInput").Text = "0";
            Assert.False(Find<Button>(dialog, "PreviewButton").IsEnabled);
            Find<TextBox>(dialog, "ThresholdInput").Text = "128";
            await UntilAsync(() => Find<Button>(dialog, "ApplyButton").IsEnabled);
            Assert.True(Find<Button>(dialog, "ApplyButton").IsEnabled);
            Find<TextBox>(dialog, "ColorKeyRgbInput").Text = "#FF00FF";
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            Find<ComboBox>(dialog, "FormatInput").SelectedIndex = (int)SpriteTextureFormat.IndexAlpha;
            Assert.False(Find<CheckBox>(dialog, "ColorKeyInput").IsEnabled);
            Assert.True(Find<CheckBox>(dialog, "LuminanceInput").IsEnabled);
            dialog.Close(); Assert.Null(await pending);

            pending = EditorDialogs.ImportAsync(owner, new(), new(true, SpriteTextureFormat.IndexAlpha, 1, ExistingTint: new(12, 34, 56)),
                (_, _) => Task.FromResult(new RgbaImage(1, 1, [0, 0, 0, 255])));
            dialog = Assert.Single(owner.OwnedWindows);
            Assert.False(Find<TextBox>(dialog, "TintInput").IsEnabled);
            Assert.Equal("#0C2238", Find<TextBox>(dialog, "TintInput").Text);
            Find<TextBox>(dialog, "TintInput").Text = "invalid";
            Assert.True(Find<Button>(dialog, "PreviewButton").IsEnabled);
            dialog.Close(); Assert.Null(await pending);
        }
        finally { owner.Close(); }
    }

    [AvaloniaFact]
    public async Task InvalidSettingsAndClosingCancelQueuedAutomaticPreview()
    {
        var owner = new Window(); owner.Show();
        var calls = 0;
        try
        {
            var pending = EditorDialogs.ImportAsync(owner, new(), new(false, SpriteTextureFormat.AlphaTest, 1),
                (_, _) =>
                {
                    Interlocked.Increment(ref calls);
                    return Task.FromResult(new RgbaImage(1, 1, [0, 0, 0, 255]));
                });
            var dialog = Assert.Single(owner.OwnedWindows);
            Find<TextBox>(dialog, "ThresholdInput").Text = "invalid";
            await Task.Delay(500, TestContext.Current.CancellationToken);
            Assert.Equal(0, Volatile.Read(ref calls));
            Assert.False(Find<Button>(dialog, "ApplyButton").IsEnabled);
            Find<TextBox>(dialog, "ThresholdInput").Text = "129";
            dialog.Close(); Assert.Null(await pending);
            await Task.Delay(500, TestContext.Current.CancellationToken);
            Assert.Equal(0, Volatile.Read(ref calls));
        }
        finally { owner.Close(); }
    }

    private static void Capture(Window window, string fileName)
    {
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
        using var screenshot = window.CaptureRenderedFrame();
        Assert.NotNull(screenshot);
        var directory = Path.GetFullPath("../../../../../artifacts/dialogs", AppContext.BaseDirectory);
        Directory.CreateDirectory(directory);
        screenshot.Save(Path.Combine(directory, fileName), new PngBitmapEncoderOptions());
    }

    private static SpriteDocument Document() => SprDecoder.Read(new MemoryStream(SpriteFixture.Create(group: true)), cancellationToken: TestContext.Current.CancellationToken);
    private static T Find<T>(Window window, string name) where T : Control => Assert.Single(window.GetLogicalDescendants().OfType<T>(), c => c.Name == name);
    private static void Click(Window window, string name) => Find<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
