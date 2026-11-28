using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using SpriteStudio.Core;
using SpriteStudio.Imaging;

namespace SpriteStudio.Desktop;

public sealed record ImportSource(string Name, RgbaImage Image);

public static partial class EditorDialogs
{
    public static Task<ImportChoice?> ImportAsync(Window owner, Localization strings, ImportDialogContext context,
        Func<ImportChoice, CancellationToken, Task<RgbaImage>> preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        return ImportAsync(owner, strings, context, (choice, _, token) => preview(choice, token));
    }

    public static async Task<ImportChoice?> ImportAsync(Window owner, Localization strings, ImportDialogContext context,
        Func<ImportChoice, int, CancellationToken, Task<RgbaImage>> preview)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(preview);
        var sources = context.Sources?.ToArray() ?? [];
        var modal = new Modal(owner, strings, context.RegenerateOnly ? "RegeneratePalette" : "ImportImages", 840);
        modal.Window.Width = 1040; modal.Window.MinWidth = 480; modal.Window.MinHeight = 420;
        if (owner.Screens.ScreenFromWindow(owner) is { } screen)
        {
            modal.Window.MaxWidth = Math.Max(480, screen.WorkingArea.Width / screen.Scaling - 32);
            modal.Window.MaxHeight = Math.Max(420, screen.WorkingArea.Height / screen.Scaling - 32);
            modal.Window.Width = Math.Min(modal.Window.Width, modal.Window.MaxWidth);
            modal.Window.Height = Math.Min(modal.Window.Height, modal.Window.MaxHeight);
        }
        modal.Hint("ImportLossWarning");
        var format = modal.Enumeration<SpriteTextureFormat>("TextureFormat", "FormatInput", context.HasDocument ? (int)context.Format : 3);
        var keepPalette = new CheckBox { Name = "KeepPaletteInput", Content = Label(strings, "KeepExistingPalette"),
            IsChecked = context.HasDocument && !context.RegenerateOnly, IsVisible = context.HasDocument && !context.RegenerateOnly };
        modal.Body.Children.Add(keepPalette);
        var regenerateWarning = modal.Hint("RegeneratePaletteWarning");
        var colorKey = new CheckBox { Name = "ColorKeyInput", Content = Label(strings, "UseColorKey"), IsChecked = false };
        var keyRgb = new TextBox { Name = "ColorKeyRgbInput", Text = "#0000FF" };
        AutomationProperties.SetName(keyRgb, Label(strings, "ColorKeyRgb"));
        var luminance = new CheckBox { Name = "LuminanceInput", Content = Label(strings, "UseLuminanceAlpha"), IsChecked = false };
        var swatch = new Border { Name = "ColorKeySwatch", Width = 28, Height = 28, Background = Brushes.Blue, CornerRadius = new(4) };
        var pick = new Button { Name = "PickColorButton", Content = Label(strings, "PickFromImage") };
        var keyRow = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 8 };
        keyRow.Children.Add(swatch); Grid.SetColumn(keyRgb, 1); keyRow.Children.Add(keyRgb);
        Grid.SetColumn(pick, 2); keyRow.Children.Add(pick);
        modal.Body.Children.Add(colorKey); modal.Body.Children.Add(keyRow);
        modal.Hint("ColorKeyScope");
        var pickerHint = modal.Hint("PickerIdle", "PickerMessage");
        var sourceOptions = new StackPanel { Spacing = 8 };
        var threshold = modal.Input("AlphaThreshold", "ThresholdInput", "128", sourceOptions);
        var tint = modal.Input("IndexAlphaTint", "TintInput", Hex(context.ExistingTint ?? new(255, 255, 255)), sourceOptions);
        sourceOptions.Children.Add(luminance);
        sourceOptions.Children.Add(new TextBlock { Text = Label(strings, "TransparencySourceHint"), TextWrapping = TextWrapping.Wrap });
        var details = new Expander { Header = Label(strings, "TransparencySource"), Content = sourceOptions };
        modal.Body.Children.Add(details);
        var sourceSelector = new ComboBox { Name = "ImportSourceInput", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = sources.Select((source, i) => $"{i + 1} · {source.Name}").ToArray(), SelectedIndex = sources.Length > 0 ? 0 : -1,
            IsVisible = sources.Length > 1 };
        AutomationProperties.SetName(sourceSelector, Label(strings, "SourceImage"));
        modal.Body.Children.Add(sourceSelector);
        var sourceSurface = new PreviewControl { Name = "ImportSourcePreview", Height = 240, MinHeight = 120, ShowOrigin = false,
            Settings = new(BackgroundKind.Checker) };
        var surface = new PreviewControl { Name = "ImportPreview", Height = 200, MinHeight = 120, ShowOrigin = false,
            Settings = new(BackgroundKind.Checker) };
        surface.Height = 240;
        var sourcePanel = new StackPanel { Spacing = 6 };
        sourcePanel.Children.Add(new TextBlock { Text = Label(strings, "SourceImage"), FontWeight = FontWeight.SemiBold });
        sourcePanel.Children.Add(sourceSurface);
        var resultPanel = new StackPanel { Spacing = 6 };
        resultPanel.Children.Add(new TextBlock { Text = Label(strings, "ConvertedImage"), FontWeight = FontWeight.SemiBold });
        resultPanel.Children.Add(surface);
        var panes = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 12 };
        panes.Children.Add(sourcePanel); panes.Children.Add(resultPanel); Grid.SetColumn(resultPanel, 1);
        var viewSelector = new ComboBox { Name = "ImportViewInput", ItemsSource = new[] { Label(strings, "SourceImage"), Label(strings, "ConvertedImage") },
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(viewSelector, Label(strings, "PreviewView"));
        modal.Body.Children.Add(viewSelector); modal.Body.Children.Add(panes);
        var status = modal.Hint("ImportPreviewBusy", "ValidationMessage");
        var generation = 0;
        var closed = false;
        CancellationTokenSource? active = null;
        ImportChoice? approved = null;
        ImportChoice? result = null;
        Button apply = null!;
        Button previewButton = null!;
        previewButton = modal.Action("RetryPreview", "PreviewButton", Invalidate);
        previewButton.IsVisible = false;
        apply = modal.Action("Apply", "ApplyButton", () =>
        {
            if (approved is null || approved != ReadChoice()) return;
            result = approved; modal.Window.Close();
        }, isDefault: true);
        modal.Cancel();

        void StopPicking()
        {
            sourceSurface.IsPickingColor = false; sourceSurface.Cursor = Cursor.Default;
            pick.Content = Label(strings, "PickFromImage");
            pickerHint.Text = Label(strings, "PickerIdle"); UpdateSwatch(null);
        }
        void UpdateSwatch(ImagePixel? hovered)
        {
            if (hovered is { } pixel && pixel.Alpha != 0)
                swatch.Background = new SolidColorBrush(Avalonia.Media.Color.FromRgb(pixel.Color.R, pixel.Color.G, pixel.Color.B));
            else if (Color(keyRgb, out var rgb))
                swatch.Background = new SolidColorBrush(Avalonia.Media.Color.FromRgb(rgb.R, rgb.G, rgb.B));
        }
        void LayoutPanes()
        {
            var narrow = modal.Window.Width < 760;
            viewSelector.IsVisible = narrow && sources.Length > 0;
            sourcePanel.IsVisible = sources.Length > 0 && (!narrow || viewSelector.SelectedIndex == 0);
            resultPanel.IsVisible = !sourcePanel.IsVisible || !narrow;
            panes.ColumnDefinitions = new(sourcePanel.IsVisible && resultPanel.IsVisible ? "*,*" : "*");
            Grid.SetColumn(resultPanel, sourcePanel.IsVisible && resultPanel.IsVisible ? 1 : 0);
        }
        void ShowSource()
        {
            StopPicking();
            if (sourceSelector.SelectedIndex >= 0 && sourceSelector.SelectedIndex < sources.Length)
            {
                var image = sources[sourceSelector.SelectedIndex].Image;
                sourceSurface.Frame = new(-image.Width / 2, image.Height / 2, image.Width, image.Height, []);
                sourceSurface.Image = image; sourceSurface.Fit();
            }
            Invalidate();
        }
        pick.Click += (_, _) =>
        {
            if (!pick.IsEnabled) return;
            if (sourceSurface.IsPickingColor) { StopPicking(); return; }
            viewSelector.SelectedIndex = 0; LayoutPanes();
            sourceSurface.IsPickingColor = true; sourceSurface.Cursor = new(StandardCursorType.Cross);
            pick.Content = Label(strings, "CancelPicking"); pickerHint.Text = Label(strings, "PickerArmed");
        };
        sourceSurface.PixelHovered += pixel =>
        {
            if (!sourceSurface.IsPickingColor) return;
            UpdateSwatch(pixel);
            pickerHint.Text = pixel is { Alpha: 0 } ? Label(strings, "PickerTransparentPixel") :
                pixel is { } sample ? strings.Format("PickerSample", sample.X, sample.Y, Hex(sample.Color), sample.Alpha) : Label(strings, "PickerArmed");
        };
        sourceSurface.PixelPicked += pixel =>
        {
            if (!sourceSurface.IsPickingColor) return;
            if (pixel.Alpha == 0) { pickerHint.Text = Label(strings, "PickerTransparentPixel"); return; }
            keyRgb.Text = Hex(pixel.Color); colorKey.IsChecked = true; StopPicking();
        };
        modal.Window.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && sourceSurface.IsPickingColor) { StopPicking(); e.Handled = true; }
        }, RoutingStrategies.Tunnel);
        modal.Window.PropertyChanged += (_, e) => { if (e.Property == Window.WidthProperty) LayoutPanes(); };
        sourceSurface.SizeChanged += (_, _) => sourceSurface.Fit();
        surface.SizeChanged += (_, _) => surface.Fit();
        Watch(viewSelector, () => { if (viewSelector.SelectedIndex != 0) StopPicking(); LayoutPanes(); });
        Watch(sourceSelector, ShowSource);

        ImportChoice? ReadChoice()
        {
            if (format.SelectedIndex < 0 || format.SelectedIndex > 3) return null;
            var alpha = 128;
            var rgb = new Rgb24(255, 255, 255);
            var keep = context.HasDocument && keepPalette.IsChecked == true;
            if (format.SelectedIndex == (int)SpriteTextureFormat.AlphaTest && (!Integer(threshold, out alpha) || alpha is < 0 or > 255)) return null;
            if (format.SelectedIndex == (int)SpriteTextureFormat.IndexAlpha)
            {
                if (keep) rgb = context.ExistingTint ?? rgb;
                else if (!Color(tint, out rgb)) return null;
            }
            Rgb24? key = null;
            if (format.SelectedIndex == (int)SpriteTextureFormat.AlphaTest && colorKey.IsChecked == true)
            {
                if (alpha == 0 || !Color(keyRgb, out var value)) return null;
                key = value;
            }
            return new(keep ? context.Format : (SpriteTextureFormat)format.SelectedIndex, keep, (byte)alpha, rgb,
                key, format.SelectedIndex == (int)SpriteTextureFormat.IndexAlpha && luminance.IsChecked == true);
        }

        void Invalidate()
        {
            if (closed) return;
            var keep = context.HasDocument && keepPalette.IsChecked == true;
            if (keep && format.SelectedIndex != (int)context.Format)
            {
                format.SelectedIndex = (int)context.Format;
                return;
            }
            generation++;
            active?.Cancel(); active = null;
            approved = null;
            apply.IsEnabled = false;
            surface.Opacity = .55;
            format.IsEnabled = !keep;
            regenerateWarning.IsVisible = context.HasDocument && !keep;
            threshold.IsEnabled = format.SelectedIndex == (int)SpriteTextureFormat.AlphaTest;
            tint.IsEnabled = !keep && format.SelectedIndex == (int)SpriteTextureFormat.IndexAlpha;
            colorKey.IsEnabled = format.SelectedIndex == (int)SpriteTextureFormat.AlphaTest;
            keyRgb.IsEnabled = colorKey.IsEnabled && colorKey.IsChecked == true;
            pick.IsEnabled = colorKey.IsEnabled && sources.Length > 0;
            if (!pick.IsEnabled) StopPicking();
            UpdateSwatch(null);
            luminance.IsEnabled = format.SelectedIndex == (int)SpriteTextureFormat.IndexAlpha;
            var choice = ReadChoice();
            var zeroThreshold = colorKey.IsEnabled && colorKey.IsChecked == true && Integer(threshold, out var alphaValue) && alphaValue == 0;
            if (zeroThreshold) details.IsExpanded = true;
            previewButton.IsEnabled = choice is not null;
            previewButton.IsVisible = false;
            status.Text = Label(strings, choice is not null ? "ImportPreviewBusy" :
                zeroThreshold ? "ColorKeyThresholdZero" : "EditorInvalidNumbers");
            if (choice is not null) _ = RenderPreview(choice, generation);
        }

        async Task RenderPreview(ImportChoice choice, int revision)
        {
            using var cancellation = new CancellationTokenSource();
            active = cancellation;
            var token = cancellation.Token;
            try
            {
                // Coalesce typing and rapid mode changes before expensive quantization.
                await Task.Delay(250, token);
                var sourceIndex = Math.Max(0, sourceSelector.SelectedIndex);
                var image = await Task.Run(() => preview(choice, sourceIndex, token), token);
                token.ThrowIfCancellationRequested();
                if (closed || revision != generation || choice != ReadChoice()) return;
                if (image is null || image.Width is < 1 or > 4096 || image.Height is < 1 or > 4096 ||
                    image.Pixels is null || image.Pixels.LongLength != (long)image.Width * image.Height * 4)
                    throw new InvalidOperationException("Invalid preview image.");
                surface.Frame = new(-image.Width / 2, image.Height / 2, image.Width, image.Height, []);
                surface.Image = image;
                surface.Fit();
                surface.Opacity = 1;
                approved = choice;
                apply.IsEnabled = true;
                status.Text = Label(strings, "ImportPreviewReady");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception)
            {
                if (!closed && revision == generation)
                {
                    approved = null; apply.IsEnabled = false;
                    previewButton.IsVisible = true;
                    status.Text = Label(strings, "ImportPreviewFailed");
                }
            }
            finally { if (ReferenceEquals(active, cancellation)) active = null; }
        }

        foreach (var control in new Control[] { format, keepPalette, threshold, tint, colorKey, keyRgb, luminance }) Watch(control, Invalidate);
        modal.Window.Closed += (_, _) => { closed = true; generation++; active?.Cancel(); active = null; StopPicking(); };
        LayoutPanes(); ShowSource();
        await modal.Show();
        return result;
    }

}
