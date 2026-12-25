namespace GameOver.Shared.Contracts.Policies;

public sealed record ChildPolicyResponse(WeekdayLimits Shared, IReadOnlyList<DeviceLimitsResponse> Devices);

public sealed record DeviceLimitsResponse(Guid DeviceId, WeekdayLimits Limits);
