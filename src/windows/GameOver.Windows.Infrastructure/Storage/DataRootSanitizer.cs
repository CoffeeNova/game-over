using System.ComponentModel;
using GameOver.Windows.Infrastructure.Storage.Native;

namespace GameOver.Windows.Infrastructure.Storage;

// Walks the tree depth first before the root's ACL changes. Every entry is opened as itself and stays pinned
// (no shared delete) while its children are processed.
internal sealed class DataRootSanitizer
{
    private const uint Access =
        FileHandles.ReadAttributesAccess | FileHandles.ReadControl | FileHandles.WriteDac | FileHandles.ListDirectory;

    public bool RemovedEntries { get; private set; }

    public bool ChangedSecurity { get; private set; }

    public void SanitizeChildren(EntryHandle directory)
    {
        foreach (var path in directory.ChildPaths())
            SanitizeEntry(path);
    }

    private void SanitizeEntry(string path)
    {
        var entry = OpenOrDelete(path);
        if (entry is null)
            return;

        if (ShouldRemove(entry))
        {
            entry.Dispose();
            Remove(path);
            return;
        }

        using (entry)
            Keep(entry);
    }

    // An entry that denies access to us is not ours: it is deleted with its subtree.
    private EntryHandle? OpenOrDelete(string path)
    {
        try
        {
            return EntryHandle.TryOpen(path, Access);
        }
        catch (Win32Exception exception) when (FileHandles.IsAccessDenied(exception))
        {
            Remove(path);
            return null;
        }
    }

    private static bool ShouldRemove(EntryHandle entry)
    {
        var (isDirectory, isReparsePoint) = entry.Kind();
        return isReparsePoint
            || !ProtectedAcl.IsTrusted(entry.Security().Owner)
            || (!isDirectory && entry.LinkCount() > 1);
    }

    private void Remove(string path)
    {
        LinkSafeDeletion.DeleteTree(path);
        RemovedEntries = true;
    }

    private void Keep(EntryHandle entry)
    {
        var (isDirectory, _) = entry.Kind();
        if (isDirectory)
            SanitizeChildren(entry);

        if (ProtectedAcl.IsInheritedOnly(entry.Security(), isDirectory))
            return;

        entry.SetSecurity(
            FileHandles.DaclInformation | FileHandles.UnprotectedDaclInformation,
            ProtectedAcl.InheritedDescriptor(isDirectory)
        );
        ChangedSecurity = true;
    }
}
