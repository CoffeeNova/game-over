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

    // Walked with an explicit stack, not recursion: a deeply nested tree (any standard user can create one under
    // %ProgramData%) would otherwise overflow the stack, which a process cannot recover from.
    private static void DeleteEntry(string path)
    {
        var root = OpenForDeletion(path);
        if (root is null)
            return;

        Stack<(EntryHandle Entry, Queue<string> Children)> pending = [];
        pending.Push((root, PendingChildren(root)));
        try
        {
            while (pending.Count > 0)
            {
                var (entry, children) = pending.Peek();
                if (children.TryDequeue(out var child))
                {
                    var childEntry = OpenForDeletion(child);
                    if (childEntry is not null)
                        pending.Push((childEntry, PendingChildren(childEntry)));

                    continue;
                }

                entry.Delete();
                entry.Dispose();
                pending.Pop();
            }
        }
        finally
        {
            foreach (var (entry, _) in pending)
                entry.Dispose();
        }
    }

    private static Queue<string> PendingChildren(EntryHandle entry)
    {
        var (isDirectory, isReparsePoint) = entry.Kind();
        return isDirectory && !isReparsePoint ? new Queue<string>(entry.ChildPaths()) : [];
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
