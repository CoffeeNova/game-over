namespace GameOver.Windows.Application.Server;

public interface IServerReachability
{
    Task<ServerReachabilityResult> Check(CancellationToken cancellationToken);
}

public sealed record ServerReachable(int StatusCode, TimeSpan Elapsed);

public enum ServerUnreachableReason
{
    Timeout,
    ConnectionFailed,
    UnexpectedStatus,
}

public sealed record ServerUnreachable(ServerUnreachableReason Reason, int? StatusCode);

public union ServerReachabilityResult(ServerReachable, ServerUnreachable);
