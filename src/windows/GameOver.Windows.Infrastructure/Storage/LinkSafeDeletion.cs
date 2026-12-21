using System.ComponentModel;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.Infrastructure.Storage.Native;

namespace GameOver.Windows.Infrastructure.Storage;

// A link is deleted, never followed. SeRestorePrivilege with backup semantics opens an entry whose DACL denies us
// (SeTakeOwnershipPrivilege alone does not override a deny entry). If an entry still denies access, it is taken over:
// owner Administrators, then a DACL for Administrators only, each through its own handle.
internal static class LinkSafeDeletion
{
    private const uint DeleteAccess =
        FileHandles.ReadAttributesAccess | FileHandles.ListDirectory | FileHandles.DeleteAccess;

    public static void DeleteTree(string path)
    {
        using var privileges = Privileged();
        DeleteEntry(path);
    }

    public static void TakeOwnership(string path)
    {
        using var privileges = Privileged();
        using (var owner = EntryHandle.TryOpen(path, FileHandles.WriteOwner))
            owner?.SetSecurity(FileHandles.OwnerInformation, ProtectedAcl.OwnerDescriptor());

        using var dacl = EntryHandle.TryOpen(path, FileHandles.WriteDac);
        dacl?.SetSecurity(
            FileHandles.DaclInformation | FileHandles.ProtectedDaclInformation,
            ProtectedAcl.AdministratorsOnlyDescriptor()
        );
    }

    private static IDisposable Privileged() =>
        TokenPrivileges.Enable(TokenPrivileges.TakeOwnership, TokenPrivileges.Restore);

    private static void DeleteEntry(string path)
    {
        using var entry = OpenForDeletion(path);
        if (entry is null)
            return;

        var (isDirectory, isReparsePoint) = entry.Kind();
        if (isDirectory && !isReparsePoint)
            DeleteChildren(entry);

        entry.Delete();
    }

    private static void DeleteChildren(EntryHandle directory)
    {
        foreach (var child in directory.ChildPaths())
            DeleteEntry(child);
    }

    private static EntryHandle? OpenForDeletion(string path)
    {
        try
        {
            return EntryHandle.TryOpen(path, DeleteAccess);
        }
        catch (Win32Exception exception) when (FileHandles.IsAccessDenied(exception))
        {
            // The entry denies access even with the privileges: take it over below and open it again.
        }

        TakeOwnership(path);
        return EntryHandle.TryOpen(path, DeleteAccess);
    }
}
