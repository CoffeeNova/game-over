namespace GameOver.Windows.Infrastructure.Http;

internal sealed record ApiRequest
{
    public required HttpMethod Method { get; init; }

    public required Uri Uri { get; init; }

    public required string Operation { get; init; }
}
