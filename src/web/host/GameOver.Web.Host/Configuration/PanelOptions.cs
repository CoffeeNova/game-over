namespace GameOver.Web.Host.Configuration;

internal sealed class PanelOptions
{
    public const string SectionName = "Panel";

    // Written exactly as browsers send it in the Origin header: no trailing slash, no default port.
    public required string Origin { get; init; }
}
