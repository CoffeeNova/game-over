using System.Security.AccessControl;
using System.Security.Principal;
using GameOver.Windows.Infrastructure.Security;

namespace GameOver.Windows.IntegrationTests.Support;

// Sets a foreign owner. SeRestorePrivilege is enabled only inside the call, so the privilege state during the code
// under test is the production one.
internal static class Owners
{
    public static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    public static readonly SecurityIdentifier Everyone = new(WellKnownSidType.WorldSid, null);

    public static void SetForeign(string path)
    {
        using var restore = TokenPrivileges.Enable(TokenPrivileges.Restore);
        if (Directory.Exists(path))
        {
            var directory = new DirectoryInfo(path);
            var security = directory.GetAccessControl(AccessControlSections.Owner);
            security.SetOwner(Users);
            directory.SetAccessControl(security);
            return;
        }

        var file = new FileInfo(path);
        var fileSecurity = file.GetAccessControl(AccessControlSections.Owner);
        fileSecurity.SetOwner(Users);
        file.SetAccessControl(fileSecurity);
    }

    public static void DenyEveryone(string path)
    {
        var file = new FileInfo(path);
        var security = file.GetAccessControl();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(
            new FileSystemAccessRule(Everyone, FileSystemRights.FullControl, AccessControlType.Deny)
        );
        file.SetAccessControl(security);
    }

    public static string Sddl(string path) =>
        (
            Directory.Exists(path)
                ? (FileSystemSecurity)new DirectoryInfo(path).GetAccessControl()
                : new FileInfo(path).GetAccessControl()
        ).GetSecurityDescriptorSddlForm(AccessControlSections.All);
}
