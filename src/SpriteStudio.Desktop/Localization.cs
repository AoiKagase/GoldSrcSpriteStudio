using System.Globalization;
using System.Resources;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SpriteStudio.Desktop;

public sealed class Localization : ObservableObject
{
    private readonly ResourceManager resources = new("SpriteStudio.Desktop.Resources.Strings", typeof(Localization).Assembly);
    private CultureInfo culture = CultureInfo.GetCultureInfo("ja");
    public string this[string key] => resources.GetString(key, culture) ?? throw new MissingManifestResourceException(key);
    public string Format(string key, params object?[] args) => string.Format(culture, this[key], args);
    public void SetLanguage(int index)
    {
        culture = CultureInfo.GetCultureInfo(index == 0 ? "ja" : "en");
        OnPropertyChanged("Item[]");
    }
}
