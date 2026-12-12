using System.Net;

namespace GameOver.BuildingBlocks.Infrastructure.Http;

public sealed record ApiRequest
{
    public required HttpMethod Method { get; init; }

    public required Uri Uri { get; init; }

    public required string Operation { get; init; }

    public ApiContent? Content { get; init; }

    public string? BearerToken { get; init; }

    public IReadOnlyCollection<HttpStatusCode> AcceptedStatuses { get; init; } = [];

    public bool Retryable { get; init; }
}
