namespace GameOver.Server.E2ETests.Api.Models;

internal sealed record ChildPolicyResponse(Dictionary<string, int?> Shared, DeviceLimitsResponse[] Devices);

internal sealed record DeviceLimitsResponse(Guid DeviceId, Dictionary<string, int?> Limits);
