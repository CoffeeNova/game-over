using System.Threading.RateLimiting;

namespace GameOver.Devices.Api.RateLimiting;

internal interface IPairingAttemptLimits
{
    // One preview or confirm request in flight per parent.
    RateLimitLease Enter(Guid parentId);

    // Checks the failure budgets without spending them.
    RateLimitLease Admit(Guid parentId);

    void RecordFailure(Guid parentId);
}
