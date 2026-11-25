namespace SpriteStudio.Formats;

/// <summary>Application safety limits, not engine compatibility limits.</summary>
public sealed record EncodeOptions(
    int MaxOutputBytes = 256 * 1024 * 1024,
    int MaxDimension = 4096,
    int MaxFrames = 4096,
    long MaxTotalPixels = 64L * 1024 * 1024);
