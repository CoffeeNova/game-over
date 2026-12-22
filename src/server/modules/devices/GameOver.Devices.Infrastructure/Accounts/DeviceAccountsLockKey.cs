namespace GameOver.Devices.Infrastructure.Accounts;

internal static class DeviceAccountsLockKey
{
    public static string For(Guid deviceId) => $"device-accounts:{deviceId:D}";
}
