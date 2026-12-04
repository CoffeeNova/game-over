namespace OpenIddictSpike.Server;

public static class SpikeClients
{
    public const string WebPanel = "web-panel";
    public const string WindowsDevice = "windows-device";
    public const string ApiScope = "api";
    public const string FamilyClaim = "family_id";
    public const string KindClaim = "kind";
    public const string PairedByClaim = "paired_by";

    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan ParentRefreshTokenLifetime = TimeSpan.FromDays(14);
    public static readonly TimeSpan DeviceRefreshTokenLifetime = TimeSpan.FromDays(90);

    /// <summary>The single family of the seeded parent; real family membership comes from the Families module.</summary>
    public static readonly Guid SeededFamilyId = Guid.Parse("8b0c6f3e-2f6a-4d55-9a57-6f1f5d0a1c11");

    public const string SeededParentEmail = "parent@example.test";
    public const string SeededParentPassword = "correct horse battery staple";
}
