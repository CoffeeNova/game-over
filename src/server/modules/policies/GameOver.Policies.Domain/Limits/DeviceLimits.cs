using GameOver.Shared.Policy.Limits;

namespace GameOver.Policies.Domain.Limits;

public sealed record DeviceLimits(Guid DeviceId, DailyLimits Limits);
