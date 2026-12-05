namespace GameOver.Shared.Theming.Tokens;

/// <summary>A validated token value.</summary>
internal closed record TokenValue;

/// <summary>Color with straight (non-premultiplied) alpha; <see cref="A"/> is 255 for opaque colors.</summary>
internal sealed record ColorValue(byte R, byte G, byte B, byte A) : TokenValue;

/// <summary>Non-negative length in device-independent pixels: spacing, sizes, line heights.</summary>
internal sealed record DimensionValue(double Pixels) : TokenValue;

/// <summary>Non-negative corner radius in device-independent pixels.</summary>
internal sealed record RadiusValue(double Pixels) : TokenValue;

/// <summary>Named font families in fallback order, plus an optional CSS generic family used only by the web.</summary>
internal sealed record FontFamilyValue(IReadOnlyList<string> Names, string? GenericFamily) : TokenValue;

/// <summary>Font weight from 100 to 900 in steps of 100.</summary>
internal sealed record FontWeightValue(int Weight) : TokenValue
{
    public const int Min = 100;
    public const int Max = 900;
    public const int Step = 100;
}

/// <summary>Drop shadow; offsets and spread may be negative, blur may not.</summary>
internal sealed record ShadowValue(double X, double Y, double Blur, double Spread, ColorValue Color) : TokenValue;
