using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using SpriteStudio.Core;
using SpriteStudio.Imaging;

namespace SpriteStudio.Desktop;

public readonly record struct ImagePixel(int X, int Y, Rgb24 Color, byte Alpha);

public sealed class PreviewControl : Control
{
    public static readonly StyledProperty<RgbaImage?> ImageProperty = AvaloniaProperty.Register<PreviewControl, RgbaImage?>(nameof(Image));
    public static readonly StyledProperty<SpriteFrame?> FrameProperty = AvaloniaProperty.Register<PreviewControl, SpriteFrame?>(nameof(Frame));
    public static readonly StyledProperty<RenderSettings> SettingsProperty = AvaloniaProperty.Register<PreviewControl, RenderSettings>(nameof(Settings), new(BackgroundKind.Solid));
    public static readonly StyledProperty<double> ZoomProperty = AvaloniaProperty.Register<PreviewControl, double>(nameof(Zoom), 1, defaultBindingMode: BindingMode.TwoWay, validate: x => double.IsFinite(x) && x is >= .03125 and <= 64);
    public static readonly StyledProperty<bool> ShowOriginProperty = AvaloniaProperty.Register<PreviewControl, bool>(nameof(ShowOrigin), true);
    public static readonly StyledProperty<bool> NearestProperty = AvaloniaProperty.Register<PreviewControl, bool>(nameof(Nearest), true);
    private WriteableBitmap? bitmap;
    private Vector pan;
    private Point? dragging;
    public RgbaImage? Image { get => GetValue(ImageProperty); set => SetValue(ImageProperty, value); }
    public SpriteFrame? Frame { get => GetValue(FrameProperty); set => SetValue(FrameProperty, value); }
    public RenderSettings Settings { get => GetValue(SettingsProperty); set => SetValue(SettingsProperty, value); }
    public double Zoom { get => GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public bool ShowOrigin { get => GetValue(ShowOriginProperty); set => SetValue(ShowOriginProperty, value); }
    public bool Nearest { get => GetValue(NearestProperty); set => SetValue(NearestProperty, value); }
    public bool IsPickingColor { get; set; }
    public event Action<ImagePixel>? PixelPicked;
    public event Action<ImagePixel?>? PixelHovered;

    /// <summary>Samples original RGBA, independently of background, interpolation and display scaling.</summary>
    public bool TryGetPixel(Point position, out ImagePixel pixel)
    {
        pixel = default;
        if (!new Rect(Bounds.Size).Contains(position) || Image is not { } image || Frame is not { } frame ||
            image.Width != frame.Width || image.Height != frame.Height) return false;
        var x = Math.Floor((position.X - Bounds.Width / 2 - pan.X) / Zoom - frame.OriginX);
        var y = Math.Floor((position.Y - Bounds.Height / 2 - pan.Y) / Zoom + frame.OriginY);
        if (x < 0 || y < 0 || x >= image.Width || y >= image.Height) return false;
        var offset = ((int)y * image.Width + (int)x) * 4;
        pixel = new((int)x, (int)y, new(image.Pixels[offset], image.Pixels[offset + 1], image.Pixels[offset + 2]), image.Pixels[offset + 3]);
        return true;
    }

    public PreviewControl() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
    static PreviewControl() => AffectsRender<PreviewControl>(ImageProperty, FrameProperty, SettingsProperty, ZoomProperty, ShowOriginProperty, NearestProperty);
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ImageProperty) UpdateBitmap();
        if (change.Property == NearestProperty)
            RenderOptions.SetBitmapInterpolationMode(this, Nearest ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality);
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); UpdateBitmap(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        bitmap?.Dispose(); bitmap = null; base.OnDetachedFromVisualTree(e);
    }
    private void UpdateBitmap()
    {
        bitmap?.Dispose(); bitmap = null;
        if (Image is not { } image) return;
        bitmap = new(new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        using var pixels = bitmap.Lock();
        for (var y = 0; y < image.Height; y++)
            Marshal.Copy(image.Pixels, y * image.Width * 4, IntPtr.Add(pixels.Address, y * pixels.RowBytes), image.Width * 4);
    }
    public void Fit()
    {
        if (Frame is not { } frame || Bounds.Width < 1 || Bounds.Height < 1) return;
        SetCurrentValue(ZoomProperty, Math.Clamp(Math.Min(Math.Max(1, Bounds.Width - 48) / frame.Width, Math.Max(1, Bounds.Height - 48) / frame.Height), .03125, 64));
        pan = new(-((double)frame.OriginX + frame.Width / 2d) * Zoom, ((double)frame.OriginY - frame.Height / 2d) * Zoom);
        InvalidateVisual();
    }
    public void ZoomAt(Point cursor, double factor)
    {
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var world = (cursor - center - pan) / Zoom;
        var next = Math.Clamp(Zoom * factor, .03125, 64);
        pan = cursor - center - world * next;
        SetCurrentValue(ZoomProperty, next); InvalidateVisual();
    }
    public override void Render(DrawingContext context)
    {
        using var clip = context.PushClip(new Rect(Bounds.Size));
        var background = Settings.Color;
        context.FillRectangle(new SolidColorBrush(Color.FromRgb(background.R, background.G, background.B)), new Rect(Bounds.Size));
        var origin = new Point(Bounds.Width / 2 + pan.X, Bounds.Height / 2 + pan.Y);
        var frameOffset = Frame is { } current ? new Vector((double)current.OriginX * Zoom, -(double)current.OriginY * Zoom) : default;
        var topLeft = origin + frameOffset;
        if (Settings.Background == BackgroundKind.Checker)
        {
            var first = new SolidColorBrush(Color.FromRgb(48, 48, 48));
            var second = new SolidColorBrush(Color.FromRgb(72, 72, 72));
            var drawing = new DrawingGroup();
            drawing.Children.Add(new GeometryDrawing { Brush = first, Geometry = new RectangleGeometry(new Rect(0, 0, 16, 16)) });
            drawing.Children.Add(new GeometryDrawing { Brush = second, Geometry = new RectangleGeometry(new Rect(8, 0, 8, 8)) });
            drawing.Children.Add(new GeometryDrawing { Brush = second, Geometry = new RectangleGeometry(new Rect(0, 8, 8, 8)) });
            var tile = 16 * Zoom;
            var checker = new DrawingBrush(drawing)
            {
                TileMode = TileMode.Tile, Stretch = Stretch.Fill,
                SourceRect = new RelativeRect(0, 0, 16, 16, RelativeUnit.Absolute),
                DestinationRect = new RelativeRect(topLeft.X % tile, topLeft.Y % tile, tile, tile, RelativeUnit.Absolute)
            };
            context.FillRectangle(checker, new Rect(Bounds.Size));
        }
        if (bitmap is null || Frame is not { } frame) return;
        var destination = new Rect(topLeft, new Size(frame.Width * Zoom, frame.Height * Zoom));
        context.DrawImage(bitmap, destination);
        if (ShowOrigin && new Rect(Bounds.Size).Inflate(8).Contains(origin))
        {
            var outline = new Pen(Brushes.Black, 3);
            var highlight = new Pen(Brushes.White, 1);
            foreach (var pen in new[] { outline, highlight })
            {
                context.DrawLine(pen, origin - new Vector(7, 0), origin + new Vector(7, 0));
                context.DrawLine(pen, origin - new Vector(0, 7), origin + new Vector(0, 7));
            }
        }
    }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e); ZoomAt(e.GetPosition(this), Math.Pow(1.2, e.Delta.Y)); e.Handled = true;
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (IsPickingColor && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            if (TryGetPixel(e.GetPosition(this), out var pixel)) PixelPicked?.Invoke(pixel);
            e.Handled = true; return;
        }
        if (!e.GetCurrentPoint(this).Properties.IsMiddleButtonPressed) return;
        dragging = e.GetPosition(this); e.Pointer.Capture(this); e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (IsPickingColor) PixelHovered?.Invoke(TryGetPixel(e.GetPosition(this), out var pixel) ? pixel : null);
        if (dragging is not { } last) return;
        var next = e.GetPosition(this); pan += next - last; dragging = next; InvalidateVisual();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (dragging is null) return;
        dragging = null; e.Pointer.Capture(null); e.Handled = true;
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { dragging = null; base.OnPointerCaptureLost(e); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); PixelHovered?.Invoke(null); }
}
