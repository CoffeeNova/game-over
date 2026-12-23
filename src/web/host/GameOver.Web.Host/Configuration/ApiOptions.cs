namespace GameOver.Web.Host.Configuration;

internal sealed class ApiOptions
{
    public const string SectionName = "Api";

    public required string BaseAddress { get; init; }

    // Sends access tokens unencrypted. Off by default; set it only for local runs.
    public bool AllowInsecureHttp { get; init; }
}
