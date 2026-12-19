using System.Diagnostics;
using GameOver.Windows.Application.Server;

namespace GameOver.Windows.Service.Hosting;

internal sealed class ServerReachabilityCheck : BackgroundService
{
    private readonly IServerReachability _reachability;
    private readonly ILogger<ServerReachabilityCheck> _logger;

    public ServerReachabilityCheck(IServerReachability reachability, ILogger<ServerReachabilityCheck> logger)
    {
        _reachability = reachability;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var result = await _reachability.Check(stoppingToken);
            Report(result);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping, so the outcome of the check is no longer needed.
        }
    }

    private void Report(ServerReachabilityResult result)
    {
        switch (result)
        {
            case ServerReachable reachable:
                _logger.LogInformation(
                    "GameOver server reachable: status {StatusCode} in {ElapsedMilliseconds} ms.",
                    reachable.StatusCode,
                    reachable.Elapsed.TotalMilliseconds
                );
                break;
            case ServerUnreachable unreachable:
                _logger.LogWarning(
                    "GameOver server unreachable: {Reason}, status {StatusCode}.",
                    unreachable.Reason,
                    unreachable.StatusCode
                );
                break;
            case null:
                throw new UnreachableException();
        }
    }
}
