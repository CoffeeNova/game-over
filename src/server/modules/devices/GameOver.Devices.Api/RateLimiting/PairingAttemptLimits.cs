using System.Threading.RateLimiting;
using Microsoft.Extensions.Logging;

namespace GameOver.Devices.Api.RateLimiting;

// Limits count failed attempts only, per instance and in memory. There is no per-network limit: the panel host forwards
// every parent call, so the API sees one address and a network partition would be shared by all parents.
internal sealed class PairingAttemptLimits : IPairingAttemptLimits, IDisposable
{
    public const int ParentFailureLimit = 10;
    public const int GlobalFailureLimit = 1000;
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(10);

    private readonly PartitionedRateLimiter<Guid> _inFlight;
    private readonly PartitionedRateLimiter<Guid> _parentFailures;
    private readonly FixedWindowRateLimiter _globalFailures;
    private readonly int _globalLimit;
    private readonly ILogger<PairingAttemptLimits> _logger;

    public PairingAttemptLimits(ILogger<PairingAttemptLimits> logger)
        : this(logger, ParentFailureLimit, GlobalFailureLimit) { }

    internal PairingAttemptLimits(ILogger<PairingAttemptLimits> logger, int parentFailureLimit, int globalFailureLimit)
    {
        _logger = logger;
        _globalLimit = globalFailureLimit;
        _inFlight = PartitionedRateLimiter.Create<Guid, Guid>(parentId =>
            RateLimitPartition.GetConcurrencyLimiter(parentId, _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = 1,
                QueueLimit = 0,
            })
        );
        _parentFailures = PartitionedRateLimiter.Create<Guid, Guid>(parentId =>
            RateLimitPartition.GetFixedWindowLimiter(parentId, _ => Window(parentFailureLimit))
        );
        _globalFailures = new FixedWindowRateLimiter(Window(globalFailureLimit));
    }

    public RateLimitLease Enter(Guid parentId) => _inFlight.AttemptAcquire(parentId);

    // Asking for zero permits checks the failure budgets without spending them.
    public RateLimitLease Admit(Guid parentId)
    {
        var parent = _parentFailures.AttemptAcquire(parentId, 0);
        if (!parent.IsAcquired)
            return parent;

        parent.Dispose();
        return _globalFailures.AttemptAcquire(0);
    }

    public void RecordFailure(Guid parentId)
    {
        using var parent = _parentFailures.AttemptAcquire(parentId);
        using var global = _globalFailures.AttemptAcquire();
        if (global.IsAcquired && _globalFailures.GetStatistics()?.CurrentAvailablePermits == 0)
            _logger.LogWarning("Pairing attempt global limit of {Limit} failed attempts reached.", _globalLimit);
    }

    public void Dispose()
    {
        _inFlight.Dispose();
        _parentFailures.Dispose();
        _globalFailures.Dispose();
    }

    private static FixedWindowRateLimiterOptions Window(int permitLimit) =>
        new()
        {
            PermitLimit = permitLimit,
            Window = FailureWindow,
            QueueLimit = 0,
        };
}
