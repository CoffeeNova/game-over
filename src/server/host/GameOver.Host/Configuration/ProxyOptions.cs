namespace GameOver.Host.Configuration;

internal sealed class ProxyOptions
{
    public const string SectionName = "Proxy";

    public IReadOnlyList<string> TrustedNetworks { get; init; } = [];
}
