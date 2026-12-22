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

    // OWNER RIGHTS (S-1-3-4) stands for the object's owner in the DACL. A deny ACE on it overrides the
    // Windows access check that would otherwise still let the owner read the security descriptor.
    public static void DenyReadPermissions(string folder)
    {
        var ownerRights = new SecurityIdentifier("S-1-3-4");
        var directory = new DirectoryInfo(folder);
        var security = directory.GetAccessControl();
        security.AddAccessRule(
            new FileSystemAccessRule(ownerRights, FileSystemRights.ReadPermissions, AccessControlType.Deny)
        );
        directory.SetAccessControl(security);
    }
}
