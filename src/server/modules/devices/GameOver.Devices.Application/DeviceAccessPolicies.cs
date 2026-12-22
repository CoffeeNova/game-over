using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;

namespace GameOver.Devices.Application;

public static class DeviceAccessPolicies
{
    public const string DeviceToken = DevicePolicies.DeviceToken;

    public const string VerifiedParent = ParentPolicies.VerifiedParent;
}
