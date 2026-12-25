using GameOver.Policies.Domain.Limits;
using GameOver.Shared.Contracts.Policies;
using GameOver.Shared.Policy.Limits;

namespace GameOver.Policies.Api.Limits;

internal static class PolicyRequestMapper
{
    public static DailyLimits ToLimits(WeekdayLimits limits) =>
        DailyLimits.Create(
            monday: limits.Monday,
            tuesday: limits.Tuesday,
            wednesday: limits.Wednesday,
            thursday: limits.Thursday,
            friday: limits.Friday,
            saturday: limits.Saturday,
            sunday: limits.Sunday
        );

    public static DeviceLimits ToDeviceLimits(DeviceLimitsRequest device) =>
        new(device.DeviceId, ToLimits(device.Limits));
}
