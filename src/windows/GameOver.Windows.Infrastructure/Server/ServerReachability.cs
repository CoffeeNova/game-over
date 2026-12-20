using GameOver.Windows.Application.Server;

namespace GameOver.Windows.Infrastructure.Server;

internal sealed class ServerReachability : IServerReachability
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly TimeProvider _timeProvider;

    private const string HealthPath = "health/live";
    private const string HealthOperation = "server.health.live";

    public ServerReachability(IHttpClientFactory httpClientFactory, TimeProvider timeProvider)
    {
        _httpClientFactory = httpClientFactory;
        _timeProvider = timeProvider;
    }

    public async Task<ServerReachabilityResult> Check(CancellationToken cancellationToken)
    {
        var started = _timeProvider.GetTimestamp();
        try
        {
            using var response = await Send(cancellationToken);
            var status = (int)response.StatusCode;
            if (response.IsSuccessStatusCode)
                return new ServerReachable(status, _timeProvider.GetElapsedTime(started));

            return new ServerUnreachable(ServerUnreachableReason.UnexpectedStatus, status);
        }
        catch (HttpRequestException)
        {
            return new ServerUnreachable(ServerUnreachableReason.ConnectionFailed, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient.Timeout surfaces as a cancellation that the caller did not request.
            return new ServerUnreachable(ServerUnreachableReason.Timeout, null);
        }
    }

    private async Task<HttpResponseMessage> Send(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, HealthPath);
        request.Options.Set(ServerHttpClient.Operation, HealthOperation);
        var client = _httpClientFactory.CreateClient(ServerHttpClient.Name);
        return await client.SendAsync(request, cancellationToken);
    }
}
