using Microsoft.Win32;

namespace GameOver.Windows.Infrastructure.Security;

// Developer Mode lets standard users create symbolic links. Registry location:
// https://learn.microsoft.com/en-us/windows/apps/get-started/enable-your-device-for-development#use-regedit-to-enable-your-device
public static class DeveloperMode
{
    private const string KeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock";
    private const string ValueName = "AllowDevelopmentWithoutDevLicense";

    public static bool IsEnabled()
    {
        using var key = Registry.LocalMachine.OpenSubKey(KeyPath);
        return key?.GetValue(ValueName) is 1;
    }
}
