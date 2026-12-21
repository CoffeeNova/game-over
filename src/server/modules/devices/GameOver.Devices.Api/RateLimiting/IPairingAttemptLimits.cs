using System.Threading.RateLimiting;

namespace GameOver.Devices.Api.RateLimiting;

internal interface IPairingAttemptLimits
{
    // One preview or confirm request in flight per parent.
    RateLimitLease Enter(Guid parentId);

    // Refuses a parent or the instance that has used up its failure budget; spends nothing.
    RateLimitLease Admit(Guid parentId);

    void RecordFailure(Guid parentId);
}
