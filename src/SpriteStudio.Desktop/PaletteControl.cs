using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SpriteStudio.Core;

namespace SpriteStudio.Desktop;

public sealed class PaletteControl : Control
{
    public static readonly StyledProperty<SpriteDocument?> DocumentProperty = AvaloniaProperty.Register<PaletteControl, SpriteDocument?>(nameof(Document));
    public SpriteDocument? Document { get => GetValue(DocumentProperty); set => SetValue(DocumentProperty, value); }
    static PaletteControl() => AffectsRender<PaletteControl>(DocumentProperty);
    public override void Render(DrawingContext context)
    {
        if (Document is not { } doc) return;
        var cell = Bounds.Width / 16;
        for (var i = 0; i < doc.Palette.Length; i++)
        {
            var color = doc.Palette[i];
            context.FillRectangle(new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B)), new Rect(i % 16 * cell, i / 16 * cell, cell, cell));
        }
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Document is not { } doc || Bounds.Width <= 0) return;
        var position = e.GetPosition(this); var cell = Bounds.Width / 16;
        var index = (int)(position.Y / cell) * 16 + (int)(position.X / cell);
        if ((uint)index >= (uint)doc.Palette.Length) return;
        var rgb = doc.Palette[index]; ToolTip.SetTip(this, $"{index}: #{rgb.R:X2}{rgb.G:X2}{rgb.B:X2}");
    }
}
