using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GameOver.Shared.Contracts.Policies;

public sealed record ChildPolicyRequest(
    [property: JsonRequired, Required] WeekdayLimits Shared,
    [property: JsonRequired, Required] IReadOnlyList<DeviceLimitsRequest> Devices
);

public sealed record DeviceLimitsRequest(
    [property: JsonRequired] Guid DeviceId,
    [property: JsonRequired, Required] WeekdayLimits Limits
);
