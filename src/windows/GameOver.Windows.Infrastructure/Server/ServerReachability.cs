using GameOver.Windows.Application.Server;
using Microsoft.Extensions.Options;

namespace GameOver.Windows.Infrastructure.Server;

internal sealed class ServerReachability : IServerReachability
{
    private const string HealthPath = "/health/live";
    private const string HealthOperation = "server.health.live";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptions<ServerOptions> _options;
    private readonly TimeProvider _timeProvider;

    public ServerReachability(
        IHttpClientFactory httpClientFactory,
        IOptions<ServerOptions> options,
        TimeProvider timeProvider
    )
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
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
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_options.Value.BaseUri, HealthPath));
        request.Options.Set(ServerHttpClient.Operation, HealthOperation);
        var client = _httpClientFactory.CreateClient(ServerHttpClient.Name);
        return await client.SendAsync(request, cancellationToken);
    }
}
