namespace GameOver.Identity.Contracts.Devices;

public static class DeviceClaims
{
    public const string IdentityType = "GameOver.Device";
    public const string DeviceId = "gameover_device_id";
    public const string FamilyId = "gameover_device_family_id";

    public static IReadOnlySet<string> All { get; } =
        new HashSet<string>([DeviceId, FamilyId], StringComparer.OrdinalIgnoreCase);
}

public static class DevicePolicies
{
    // Authentication scheme that validates device access tokens.
    public const string Scheme = "DeviceBearer";

    // A valid device token of an active device identity.
    public const string DeviceToken = "DeviceToken";
}
