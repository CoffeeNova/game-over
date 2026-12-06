namespace GameOver.Shared.Theming.Tokens;

internal closed record TokenValue;

// Straight (non-premultiplied) alpha: both emitters write the channels as they are.
internal sealed record ColorValue(byte R, byte G, byte B, byte A) : TokenValue;

internal sealed record DimensionValue(double Pixels) : TokenValue;

internal sealed record RadiusValue(double Pixels) : TokenValue;

internal sealed record FontFamilyValue(IReadOnlyList<string> Names, string? GenericFamily) : TokenValue;

internal sealed record FontWeightValue(int Weight) : TokenValue
{
    public const int Min = 100;
    public const int Max = 900;
    public const int Step = 100;
}

internal sealed record ShadowValue(double X, double Y, double Blur, double Spread, ColorValue Color) : TokenValue;
