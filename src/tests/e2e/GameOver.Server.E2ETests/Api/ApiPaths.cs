namespace GameOver.Server.E2ETests.Api;

internal static class ApiPaths
{
    public const string Parents = "/api/v1/parents";
    public const string CurrentParent = "/api/v1/parents/me";
    public const string Families = "/api/v1/families";
    public const string CurrentDevice = "/api/v1/devices/me";
    public const string CurrentDeviceClient = "/api/v1/devices/me/client";
    public const string CurrentDeviceAccounts = "/api/v1/devices/me/accounts";
    public const string PairingRequests = "/api/v1/devices/pairing-requests";
    public const string Pairings = "/api/v1/devices/pairings";
    public const string PairingPreview = "/api/v1/devices/pairings/preview";

    public static string Family(Guid familyId) => $"{Families}/{familyId}";

    public static string FamilyDevices(Guid familyId) => $"{Family(familyId)}/devices";

    public static string Children(Guid familyId) => $"{Family(familyId)}/children";

    public static string Child(Guid familyId, Guid childId) => $"{Children(familyId)}/{childId}";

    public static string Policy(Guid childId) => $"/api/v1/children/{childId}/policy";

    public static string DeviceAccounts(Guid deviceId) => $"/api/v1/devices/{deviceId}/accounts";

    public static string DeviceAccount(Guid deviceId, Guid accountId) => $"{DeviceAccounts(deviceId)}/{accountId}";
}
