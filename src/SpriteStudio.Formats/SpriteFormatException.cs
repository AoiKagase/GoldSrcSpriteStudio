namespace SpriteStudio.Formats;

public enum SpriteErrorCode
{
    InvalidMagic, UnsupportedVersion, UnsupportedType, Truncated,
    InvalidValue, InvalidPalette, InvalidIndex, LimitExceeded, TrailingData
}

public sealed class SpriteFormatException(SpriteErrorCode code, long offset, string description)
    : IOException($"{code} at 0x{offset:X}: {description}")
{
    public SpriteErrorCode Code { get; } = code;
    public long Offset { get; } = offset;
}
