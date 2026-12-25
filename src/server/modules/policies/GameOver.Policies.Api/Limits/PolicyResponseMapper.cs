using GameOver.Policies.Application.Limits.Models;
using GameOver.Shared.Contracts.Policies;
using GameOver.Shared.Policy.Limits;

namespace GameOver.Policies.Api.Limits;

// By hand: Mapperly cannot read DailyLimits.For.
internal static class PolicyResponseMapper
{
    public static ChildPolicyResponse ToResponse(ChildPolicyModel model) =>
        new(
            ToWeekdays(model.Shared),
            [.. model.Devices.Select(device => new DeviceLimitsResponse(device.DeviceId, ToWeekdays(device.Limits)))]
        );

    private static WeekdayLimits ToWeekdays(DailyLimits limits) =>
        new(
            limits.For(DayOfWeek.Monday),
            limits.For(DayOfWeek.Tuesday),
            limits.For(DayOfWeek.Wednesday),
            limits.For(DayOfWeek.Thursday),
            limits.For(DayOfWeek.Friday),
            limits.For(DayOfWeek.Saturday),
            limits.For(DayOfWeek.Sunday)
        );
}
