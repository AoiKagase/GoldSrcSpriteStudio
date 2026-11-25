using System.Globalization;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace SpriteStudio.Desktop;

/// <summary>Radio menu choices preserve the selected index when the previous item is unchecked.</summary>
public sealed class MenuIndexConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is int current && int.TryParse(parameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var choice) && current == choice;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true && int.TryParse(parameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var choice)
            ? choice : BindingOperations.DoNothing;
}
