using System.Security.AccessControl;
using System.Security.Principal;

namespace GameOver.Windows.IntegrationTests.Support;

internal static class Owners
{
    // The current user's own SID: neither SYSTEM nor the Administrators group, and setting it needs no privilege.
    public static void SetForeign(string folder)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var directory = new DirectoryInfo(folder);
        var security = directory.GetAccessControl(AccessControlSections.Owner);
        security.SetOwner(identity.User!);
        directory.SetAccessControl(security);
    }

    public static string Sddl(string folder) =>
        new DirectoryInfo(folder).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.All);
}
