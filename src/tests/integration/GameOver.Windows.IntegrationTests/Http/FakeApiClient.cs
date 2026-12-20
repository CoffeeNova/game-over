using GameOver.Windows.Infrastructure.Http;

namespace GameOver.Windows.IntegrationTests.Http;

internal sealed class FakeApiClient : IApiClient
{
    private readonly ApiResponse _response;

    public FakeApiClient(ApiResponse response)
    {
        _response = response;
    }

    public List<ApiRequest> Requests { get; } = [];

    public Task<ApiResponse> Send(ApiRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(_response);
    }
}
