namespace GameOver.Web.Host.Configuration;

internal sealed class ApiOptions
{
    public const string SectionName = "Api";

    public required string BaseAddress { get; init; }

    public bool AllowInsecureHttp { get; init; }
}
