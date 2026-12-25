using GameOver.Policies.Domain.Limits;
using GameOver.Shared.Contracts.Policies;
using GameOver.Shared.Policy.Limits;

namespace GameOver.Policies.Api.Limits;

internal static class PolicyRequestMapper
{
    public static DailyLimits ToLimits(WeekdayLimits limits) =>
        DailyLimits.Create(
            limits.Monday,
            limits.Tuesday,
            limits.Wednesday,
            limits.Thursday,
            limits.Friday,
            limits.Saturday,
            limits.Sunday
        );

    public static DeviceLimits ToDeviceLimits(DeviceLimitsRequest device) =>
        new(device.DeviceId, ToLimits(device.Limits));
}
