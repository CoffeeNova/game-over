using System.Diagnostics;
using GameOver.Windows.Application.Server;
using GameOver.Windows.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Windows.Infrastructure.Server;

internal sealed class ServerReachability : IServerReachability
{
    private readonly IApiClient _serverApi;
    private readonly TimeProvider _timeProvider;

    private static readonly ApiRequest _healthRequest = new()
    {
        Method = HttpMethod.Get,
        Uri = new Uri("health/live", UriKind.Relative),
        Operation = "server.health.live",
    };

    public ServerReachability(
        [FromKeyedServices(ServerHttpClient.Name)] IApiClient serverApi,
        TimeProvider timeProvider
    )
    {
        _serverApi = serverApi;
        _timeProvider = timeProvider;
    }

    public async Task<ServerReachabilityResult> Check(CancellationToken cancellationToken)
    {
        var started = _timeProvider.GetTimestamp();
        var response = await _serverApi.Send(_healthRequest, cancellationToken);
        return response switch
        {
            ApiReplied { IsSuccess: true } replied => new ServerReachable(
                replied.StatusCode,
                _timeProvider.GetElapsedTime(started)
            ),
            ApiReplied replied => new ServerUnreachable(ServerUnreachableReason.UnexpectedStatus, replied.StatusCode),
            ApiUnavailable unavailable => new ServerUnreachable(Reason(unavailable.Reason), null),
            null => throw new UnreachableException(),
        };
    }

    private static ServerUnreachableReason Reason(ApiUnavailableReason reason) =>
        reason switch
        {
            ApiUnavailableReason.ConnectionFailed => ServerUnreachableReason.ConnectionFailed,
            ApiUnavailableReason.Timeout => ServerUnreachableReason.Timeout,
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
        };
}
