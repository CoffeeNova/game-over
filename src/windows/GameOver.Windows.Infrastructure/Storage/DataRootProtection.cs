using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.Infrastructure.Storage.Native;

namespace GameOver.Windows.Infrastructure.Storage;

internal sealed class DataRootProtection : IDataRootProtection
{
    private const string AsidePrefix = "GameOver.removed-";
    private const int CreateAttempts = 3;

    private const uint RootAccess =
        FileHandles.ReadAttributesAccess
        | FileHandles.ReadControl
        | FileHandles.WriteDac
        | FileHandles.WriteOwner
        | FileHandles.DeleteAccess
        | FileHandles.ListDirectory;

    public DataRootProtectionResult Protect(string dataRoot)
    {
        var leftoverFailed = RemoveLeftoverAsides(dataRoot);
        var (outcome, asideFailed) = ProtectRoot(dataRoot);
        return new DataRootProtectionResult(outcome, leftoverFailed || asideFailed);
    }

    public void Remove(string dataRoot) => LinkSafeDeletion.DeleteTree(dataRoot);

    private static (DataRootOutcome Outcome, bool AsideFailed) ProtectRoot(string dataRoot)
    {
        using var root = OpenRoot(dataRoot, out var facts);
        return DataRootPolicy.Decide(facts) switch
        {
            CreateDataRoot => (CreateRoot(dataRoot, new DataRootCreated()), false),
            RecreateDataRoot recreate => Recreate(root!, dataRoot, recreate.Reason),
            SanitizeDataRoot => (Sanitize(root!), false),
            null => throw new UnreachableException(),
        };
    }

    private static EntryHandle? OpenRoot(string dataRoot, out DataRootFacts facts)
    {
        var handle = OpenOrTakeOver(dataRoot, out var wasDenied);
        if (handle is null)
        {
            facts = new DataRootFacts(false, false, false, false);
            return null;
        }

        var (isDirectory, isReparsePoint) = handle.Kind();
        var trusted = !wasDenied && ProtectedAcl.IsTrusted(handle.Security().Owner);
        facts = new DataRootFacts(true, isDirectory, isReparsePoint, trusted);
        return handle;
    }

    // A root that denies access to us is foreign: it is taken over so that it can be moved aside or deleted.
    private static EntryHandle? OpenOrTakeOver(string dataRoot, out bool wasDenied)
    {
        wasDenied = false;
        try
        {
            return EntryHandle.TryOpen(dataRoot, RootAccess);
        }
        catch (Win32Exception exception) when (FileHandles.IsAccessDenied(exception))
        {
            wasDenied = true;
        }

        LinkSafeDeletion.TakeOwnership(dataRoot);
        return EntryHandle.TryOpen(dataRoot, RootAccess);
    }

    private static DataRootOutcome Sanitize(EntryHandle root)
    {
        var sanitizer = new DataRootSanitizer();
        sanitizer.SanitizeChildren(root);
        var rootChanged = ApplyRootSecurity(root);
        if (sanitizer.RemovedEntries)
            return new DataRootForeignEntriesRemoved();

        return rootChanged || sanitizer.ChangedSecurity ? new DataRootRepaired() : new DataRootUnchanged();
    }

    // Last, on a clean tree: the owner and the protected ACL of the root.
    private static bool ApplyRootSecurity(EntryHandle root)
    {
        if (ProtectedAcl.IsProtected(root.Security()))
            return false;

        root.SetSecurity(
            FileHandles.OwnerInformation | FileHandles.DaclInformation | FileHandles.ProtectedDaclInformation,
            ProtectedAcl.RootDescriptor()
        );
        return true;
    }

    private static (DataRootOutcome Outcome, bool AsideFailed) Recreate(
        EntryHandle root,
        string dataRoot,
        RecreateReason reason
    )
    {
        var aside = Path.Combine(
            Path.GetDirectoryName(dataRoot)!,
            AsidePrefix + RandomNumberGenerator.GetHexString(16, true)
        );
        if (!TryMoveAside(root, aside))
            return RecreateInPlace(root, dataRoot, reason);

        root.Dispose();
        var outcome = CreateRoot(dataRoot, new DataRootRecreated(reason));
        return (outcome, !TryDelete(aside));
    }

    // Moving fails while another process holds files inside. A link or a file is deleted in place. A folder is
    // taken over and sanitized instead, which keeps the service running.
    private static (DataRootOutcome Outcome, bool AsideFailed) RecreateInPlace(
        EntryHandle root,
        string dataRoot,
        RecreateReason reason
    )
    {
        if (reason == RecreateReason.ForeignOwner)
            return (SanitizeTakenOver(root), false);

        root.Dispose();
        LinkSafeDeletion.DeleteTree(dataRoot);
        return (CreateRoot(dataRoot, new DataRootRecreated(reason)), false);
    }

    private static DataRootForeignEntriesRemoved SanitizeTakenOver(EntryHandle root)
    {
        using var privilege = TokenPrivileges.Enable(TokenPrivileges.TakeOwnership);
        root.SetSecurity(FileHandles.OwnerInformation, ProtectedAcl.OwnerDescriptor());
        root.SetSecurity(
            FileHandles.DaclInformation | FileHandles.ProtectedDaclInformation,
            ProtectedAcl.AdministratorsOnlyDescriptor()
        );
        Sanitize(root);
        return new DataRootForeignEntriesRemoved();
    }

    private static bool TryMoveAside(EntryHandle root, string aside)
    {
        try
        {
            root.RenameTo(aside);
            return true;
        }
        catch (Win32Exception)
        {
            // Not moved: the caller deletes or sanitizes the root in place.
            return false;
        }
    }

    private static DataRootOutcome CreateRoot(string dataRoot, DataRootOutcome success)
    {
        for (var attempt = 0; attempt < CreateAttempts; attempt++)
        {
            new DirectoryInfo(dataRoot).Create(ProtectedAcl.CreateRootSecurity());
            if (IsSecured(dataRoot))
                return success;

            // Somebody created the name between the delete and the create: start again.
            LinkSafeDeletion.DeleteTree(dataRoot);
        }

        throw new InvalidOperationException("Data root could not be secured.");
    }

    private static bool IsSecured(string dataRoot)
    {
        using var root = EntryHandle.TryOpen(dataRoot, RootAccess);
        if (root is null)
            return false;

        var (isDirectory, isReparsePoint) = root.Kind();
        return isDirectory && !isReparsePoint && ProtectedAcl.IsProtected(root.Security());
    }

    private static bool RemoveLeftoverAsides(string dataRoot)
    {
        var failed = false;
        foreach (var aside in Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(dataRoot)!, AsidePrefix + "*"))
            failed |= !TryDelete(aside);

        return failed;
    }

    // A folder that cannot be deleted now is retried at the next start and never stops the service.
    private static bool TryDelete(string path)
    {
        try
        {
            LinkSafeDeletion.DeleteTree(path);
            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
