using System.Net;
using System.Text.Json.Serialization.Metadata;

namespace GameOver.BuildingBlocks.Infrastructure.Http;

public interface IApiClient
{
    Task<HttpStatusCode> Send(ApiRequest request, CancellationToken cancellationToken);

    Task<TResponse> Send<TResponse>(
        ApiRequest request,
        JsonTypeInfo<TResponse> responseType,
        CancellationToken cancellationToken
    );
}
