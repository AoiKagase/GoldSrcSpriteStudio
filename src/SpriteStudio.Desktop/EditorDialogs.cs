using System.Globalization;
using System.Resources;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SpriteStudio.Core;
using SpriteStudio.Imaging;

namespace SpriteStudio.Desktop;

public sealed record HeaderEdit(SpriteOrientation Orientation, SpriteTextureFormat Format, float Radius, float Beam, SpriteSyncType Sync);
public sealed record FrameEdit(int OriginX, int OriginY, float? DurationSeconds);
public sealed record PaletteEdit(int Index, Rgb24 Color);
public sealed record GroupEdit(int Count, float DurationSeconds);
public enum UnsavedChoice { Save, Discard, Cancel }
public sealed record ImportDialogContext(bool HasDocument, SpriteTextureFormat Format, int FrameCount, bool RegenerateOnly = false,
    Rgb24? ExistingTint = null);
public sealed record ImportChoice(SpriteTextureFormat Format, bool KeepPalette, byte AlphaThreshold, Rgb24 Tint,
    Rgb24? ColorKey = null, bool LuminanceAlpha = false);

public static partial class EditorDialogs
{
    public static Task<HeaderEdit?> HeaderAsync(Window owner, Localization strings, SpriteDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var modal = new Modal(owner, strings, "EditHeader", 650);
        var orientation = modal.Enumeration<SpriteOrientation>("Orientation", "OrientationInput", (int)doc.Orientation);
        var format = modal.Enumeration<SpriteTextureFormat>("TextureFormat", "FormatInput", (int)doc.TextureFormat);
        modal.Hint("FormatChangeWarning");
        var radius = modal.Input("BoundingRadius", "RadiusInput", Number(doc.BoundingRadius));
        var beam = modal.Input("BeamLength", "BeamInput", Number(doc.BeamLength));
        var sync = modal.Enumeration<SpriteSyncType>("SyncType", "SyncInput", (int)doc.SyncType);
        return modal.Form(() =>
        {
            if (orientation.SelectedIndex < 0 || format.SelectedIndex < 0 || sync.SelectedIndex < 0 ||
                !Float(radius, out var r) || r < 0 || !Float(beam, out var b) || b < 0 ||
                (format.SelectedIndex is 2 or 3 && doc.Palette.Length != 256)) return null;
            return new HeaderEdit((SpriteOrientation)orientation.SelectedIndex, (SpriteTextureFormat)format.SelectedIndex,
                r, b, (SpriteSyncType)sync.SelectedIndex);
        }, orientation, format, radius, beam, sync);
    }

    public static Task<FrameEdit?> FrameAsync(Window owner, Localization strings, SpriteDocument doc, int flatIndex)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var frames = doc.Flatten();
        if (flatIndex < 0 || flatIndex >= frames.Length) throw new ArgumentOutOfRangeException(nameof(flatIndex));
        var selected = frames[flatIndex];
        var modal = new Modal(owner, strings, "EditFrame", selected.GroupIndex.HasValue ? 450 : 350);
        var x = modal.Input("OriginX", "OriginXInput", selected.Frame.OriginX.ToString(CultureInfo.InvariantCulture));
        var y = modal.Input("OriginY", "OriginYInput", selected.Frame.OriginY.ToString(CultureInfo.InvariantCulture));
        var duration = selected.GroupIndex.HasValue ? modal.Input("FrameDuration", "DurationInput", Number((float)selected.DurationSeconds)) : null;
        if (duration is not null) modal.Hint("GroupDurationHint");
        return modal.Form(() =>
        {
            if (!Integer(x, out var originX) || !Integer(y, out var originY)) return null;
            if (duration is null) return new FrameEdit(originX, originY, null);
            if (!Float(duration, out var seconds) || seconds <= 0 ||
                !ValidGroupDuration((FrameGroup)doc.FrameEntries[selected.EntryIndex], selected.GroupIndex!.Value, seconds)) return null;
            return new FrameEdit(originX, originY, seconds);
        }, duration is null ? [x, y] : [x, y, duration]);
    }

    public static Task<PaletteEdit?> PaletteAsync(Window owner, Localization strings, SpriteDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (doc.Palette.IsDefaultOrEmpty) throw new ArgumentException("A palette is required.", nameof(doc));
        var modal = new Modal(owner, strings, "EditPalette", 410);
        modal.Hint("PaletteAllFramesWarning");
        var index = modal.Input("PaletteIndex", "PaletteIndexInput", "0");
        var color = modal.Input("RgbColor", "ColorInput", Hex(doc.Palette[0]));
        Watch(index, () =>
        {
            if (Integer(index, out var value) && value >= 0 && value < doc.Palette.Length) color.Text = Hex(doc.Palette[value]);
        });
        return modal.Form(() => Integer(index, out var i) && i >= 0 && i < doc.Palette.Length && Color(color, out var rgb)
            ? new PaletteEdit(i, rgb) : null, index, color);
    }

    public static Task<GroupEdit?> GroupAsync(Window owner, Localization strings, int maximumCount)
    {
        if (maximumCount < 1) throw new ArgumentOutOfRangeException(nameof(maximumCount));
        var modal = new Modal(owner, strings, "EditGroup", 410);
        var count = modal.Input("GroupFrameCount", "CountInput", Math.Min(2, maximumCount).ToString(CultureInfo.InvariantCulture));
        var duration = modal.Input("FrameDuration", "DurationInput", "0.1");
        modal.Hint("GroupDurationHint");
        return modal.Form(() =>
        {
            if (!Integer(count, out var n) || n < 2 || n > maximumCount || !Float(duration, out var seconds) || seconds <= 0) return null;
            float previous = 0;
            for (var i = 0; i < n; i++)
            {
                var next = previous + seconds;
                if (!float.IsFinite(next) || next <= previous) return null;
                previous = next;
            }
            return new GroupEdit(n, seconds);
        }, count, duration);
    }

    public static async Task<UnsavedChoice> UnsavedAsync(Window owner, Localization strings, string fileName)
    {
        var modal = new Modal(owner, strings, "UnsavedChanges", 310);
        modal.Body.Children.Add(new TextBlock { Text = fileName, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
        modal.Hint("UnsavedChangesMessage");
        var choice = UnsavedChoice.Cancel;
        modal.Action("Save", "SaveButton", () => { choice = UnsavedChoice.Save; modal.Window.Close(); }, isDefault: true);
        modal.Action("Discard", "DiscardButton", () => { choice = UnsavedChoice.Discard; modal.Window.Close(); });
        modal.Cancel();
        await modal.Show();
        return choice;
    }

    public static async Task<bool> ConfirmAsync(Window owner, Localization strings, string message, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var modal = new Modal(owner, strings, "ConfirmEdit", 280);
        modal.Body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        var confirmed = false;
        modal.Action("Apply", "ApplyButton", () => { confirmed = true; modal.Window.Close(); });
        modal.Cancel(isDefault: true);
        using var registration = cancellationToken.Register(() => Dispatcher.UIThread.Post(() => { if (modal.Window.IsVisible) modal.Window.Close(); }));
        await modal.Show();
        cancellationToken.ThrowIfCancellationRequested();
        return confirmed;
    }

    public static async Task<ImportChoice?> ImportAsync(Window owner, Localization strings, ImportDialogContext context,
        Func<ImportChoice, CancellationToken, Task<RgbaImage>> preview)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(preview);
        var modal = new Modal(owner, strings, context.RegenerateOnly ? "RegeneratePalette" : "ImportImages", 760);
        modal.Window.Width = 700; modal.Window.MinWidth = 480; modal.Window.MinHeight = 420;
        modal.Hint("ImportLossWarning");
        var format = modal.Enumeration<SpriteTextureFormat>("TextureFormat", "FormatInput", context.HasDocument ? (int)context.Format : 3);
        var keepPalette = new CheckBox { Name = "KeepPaletteInput", Content = Label(strings, "KeepExistingPalette"),
            IsChecked = context.HasDocument && !context.RegenerateOnly, IsVisible = context.HasDocument && !context.RegenerateOnly };
        modal.Body.Children.Add(keepPalette);
        var regenerateWarning = modal.Hint("RegeneratePaletteWarning");
        var threshold = modal.Input("AlphaThreshold", "ThresholdInput", "128");
        var tint = modal.Input("IndexAlphaTint", "TintInput", Hex(context.ExistingTint ?? new(255, 255, 255)));
        var colorKey = new CheckBox { Name = "ColorKeyInput", Content = Label(strings, "UseColorKey"), IsChecked = false };
        var keyRgb = new TextBox { Name = "ColorKeyRgbInput", Text = "#0000FF" };
        AutomationProperties.SetName(keyRgb, Label(strings, "ColorKeyRgb"));
        var luminance = new CheckBox { Name = "LuminanceInput", Content = Label(strings, "UseLuminanceAlpha"), IsChecked = false };
        var sourceOptions = new StackPanel { Spacing = 8 };
        sourceOptions.Children.Add(colorKey);
        sourceOptions.Children.Add(keyRgb);
        sourceOptions.Children.Add(luminance);
        sourceOptions.Children.Add(new TextBlock { Text = Label(strings, "TransparencySourceHint"), TextWrapping = TextWrapping.Wrap });
        modal.Body.Children.Add(new Expander { Header = Label(strings, "TransparencySource"), Content = sourceOptions });
        var surface = new PreviewControl { Name = "ImportPreview", Height = 200, MinHeight = 120, ShowOrigin = false,
            Settings = new(BackgroundKind.Checker) };
        modal.Body.Children.Add(surface);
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
            luminance.IsEnabled = format.SelectedIndex == (int)SpriteTextureFormat.IndexAlpha;
            var choice = ReadChoice();
            previewButton.IsEnabled = choice is not null;
            previewButton.IsVisible = false;
            status.Text = Label(strings, choice is not null ? "ImportPreviewBusy" : "EditorInvalidNumbers");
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
                var image = await Task.Run(() => preview(choice, token), token);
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
        modal.Window.Closed += (_, _) => { closed = true; generation++; active?.Cancel(); active = null; };
        Invalidate();
        await modal.Show();
        return result;
    }

    private static bool ValidGroupDuration(FrameGroup group, int selected, float seconds)
    {
        float end = 0;
        for (var i = 0; i < group.Frames.Length; i++)
        {
            var duration = i == selected ? seconds : (double)group.Intervals[i] - (i == 0 ? 0 : group.Intervals[i - 1]);
            var next = (float)(end + duration);
            if (!float.IsFinite(next) || next <= end) return false;
            end = next;
        }
        return true;
    }

    private static bool Integer(TextBox input, out int value) => int.TryParse(input.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    private static bool Float(TextBox input, out float value) => float.TryParse(input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
    private static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string Hex(Rgb24 color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    private static bool Color(TextBox input, out Rgb24 color)
    {
        color = default;
        var text = input.Text?.Trim();
        if (text is null || text.Length != 7 || text[0] != '#' || !uint.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) return false;
        color = new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    private static string Label(Localization strings, string key)
    {
        try { return strings[key]; }
        catch (MissingManifestResourceException) { return key; }
    }

    private static void Watch(Control control, Action changed)
    {
        control.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty || args.Property == SelectingItemsControl.SelectedIndexProperty ||
                args.Property == ToggleButton.IsCheckedProperty) changed();
        };
    }

    private sealed class Modal
    {
        private readonly Window owner;
        private readonly Localization strings;
        private readonly StackPanel actions = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        private Control? firstInput;
        public Window Window { get; }
        public StackPanel Body { get; } = new() { Spacing = 16 };

        public Modal(Window owner, Localization strings, string title, int height)
        {
            ArgumentNullException.ThrowIfNull(owner);
            ArgumentNullException.ThrowIfNull(strings);
            this.owner = owner; this.strings = strings;
            var layout = new Grid { RowDefinitions = new("*,Auto"), Margin = new Thickness(24), RowSpacing = 20 };
            layout.Children.Add(new ScrollViewer { Content = Body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            Grid.SetRow(actions, 1); layout.Children.Add(actions);
            Window = new Window { Title = Label(strings, title), Width = 520, Height = height, MinWidth = 380, MinHeight = 240,
                ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = layout };
            Window.KeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Window.Close(); } };
            Window.Opened += (_, _) => firstInput?.Focus();
        }

        public TextBlock Hint(string key, string? name = null)
        {
            var text = new TextBlock { Name = name, Text = Label(strings, key), TextWrapping = TextWrapping.Wrap };
            text.Classes.Add("hint"); Body.Children.Add(text); return text;
        }

        public TextBox Input(string key, string name, string value)
        {
            var input = new TextBox { Name = name, Text = value, HorizontalAlignment = HorizontalAlignment.Stretch };
            Field(key, input); return input;
        }

        public ComboBox Enumeration<T>(string key, string name, int index) where T : struct, Enum
        {
            var input = new ComboBox { Name = name, ItemsSource = Enum.GetValues<T>().Select(value => Label(strings, typeof(T).Name + value)).ToArray(),
                SelectedIndex = index, HorizontalAlignment = HorizontalAlignment.Stretch };
            Field(key, input); return input;
        }

        private void Field(string key, Control input)
        {
            var field = new StackPanel { Spacing = 6 };
            field.Children.Add(new TextBlock { Text = Label(strings, key), FontWeight = FontWeight.SemiBold });
            AutomationProperties.SetName(input, Label(strings, key));
            field.Children.Add(input); Body.Children.Add(field); firstInput ??= input;
        }

        public Button Action(string key, string name, Action action, bool isDefault = false)
        {
            var button = new Button { Name = name, Content = Label(strings, key), IsDefault = isDefault };
            if (isDefault) button.Classes.Add("primary");
            button.Click += (_, _) => { if (button.IsEnabled) action(); };
            actions.Children.Add(button); return button;
        }

        public void Cancel(bool isDefault = false)
        {
            var cancel = Action("Cancel", "CancelButton", Window.Close, isDefault);
            cancel.IsCancel = true;
        }

        public async Task<T?> Form<T>(Func<T?> parse, params Control[] controls) where T : class
        {
            T? result = null;
            var error = Hint("EditorInvalidNumbers", "ValidationMessage");
            var apply = Action("Apply", "ApplyButton", () =>
            {
                var value = parse();
                if (value is null) return;
                result = value; Window.Close();
            }, isDefault: true);
            Cancel();
            void Refresh() { apply.IsEnabled = parse() is not null; error.IsVisible = !apply.IsEnabled; }
            foreach (var control in controls) Watch(control, Refresh);
            Refresh();
            await Show();
            return result;
        }

        public Task Show() => Window.ShowDialog(owner);
    }
}
