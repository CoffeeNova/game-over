namespace GameOver.Server.E2ETests.Api;

internal sealed record ApiRequest(HttpMethod Method, string Path)
{
    public string? AccessToken { get; init; }

    // Sent as X-Forwarded-For; the API trusts it only with docker-compose.e2e.yml.
    public string? ClientAddress { get; init; }

    public string? IfMatch { get; init; }
    public object? Body { get; init; }

    // The token and the body hold secrets.
    public override string ToString() => $"{Method} {Path}";
}
