using System.Net;
using System.Text.Json.Serialization.Metadata;

namespace GameOver.BuildingBlocks.Infrastructure.Http;

public interface IApiClient
{
    Task<HttpStatusCode> Send(ApiRequest request, CancellationToken cancellationToken);

    // Failure for a response that arrived with a success status but unusable content.
    ExternalApiException InvalidResponse(ApiRequest request, string reason);

    Task<TResponse> Send<TResponse>(
        ApiRequest request,
        JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken
    );
}
