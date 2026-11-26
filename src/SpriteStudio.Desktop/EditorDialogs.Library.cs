using Avalonia.Controls;

namespace SpriteStudio.Desktop;

public static partial class EditorDialogs
{
    private sealed record OutputName(string Value);
    public static async Task<string?> OutputNameAsync(Window owner, Localization strings)
    {
        var modal = new Modal(owner, strings, "NewOutputFolder", 320);
        modal.Hint("NewOutputFolderHint");
        var name = modal.Input("FolderName", "OutputNameInput", "sprite-export");
        var result = await modal.Form(() =>
        {
            var value = name.Text?.Trim();
            return string.IsNullOrWhiteSpace(value) || value is "." or ".." || value.Length > 100 ||
                value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || value.Contains('/') || value.Contains('\\') ||
                value.EndsWith('.') || value.EndsWith(' ') ? null : new OutputName(value);
        }, name);
        return result?.Value;
    }
}
