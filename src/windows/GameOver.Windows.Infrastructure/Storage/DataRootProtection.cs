using System.Diagnostics;
using GameOver.Windows.Application.Storage;

namespace GameOver.Windows.Infrastructure.Storage;

// Works on paths, not on one open handle: only administrators can change the parent folder (ADR-0030, decision 1).
internal sealed class DataRootProtection : IDataRootProtection
{
    public EnsureDataRootResult Ensure(string dataRoot)
    {
        try
        {
            return Decide(dataRoot);
        }
        catch (UnauthorizedAccessException)
        {
            return new DataRootRejectedError(DataRootDefect.AccessDenied);
        }
    }

    private static EnsureDataRootResult Decide(string dataRoot) =>
        DataRootPolicy.Decide(ReadFacts(dataRoot)) switch
        {
            CreateDataRoot => Create(dataRoot),
            UseDataRoot => new DataRootVerified(),
            RejectDataRoot reject => new DataRootRejectedError(reject.Defect),
            null => throw new UnreachableException(),
        };

    private static DataRootFacts ReadFacts(string dataRoot)
    {
        if (ReadAttributes(dataRoot) is not { } attributes)
            return DataRootFacts.Missing;

        var isDirectory = attributes.HasFlag(FileAttributes.Directory);
        var isReparsePoint = attributes.HasFlag(FileAttributes.ReparsePoint);
        if (!isDirectory || isReparsePoint)
        {
            return new DataRootFacts(
                Exists: true,
                IsDirectory: isDirectory,
                IsReparsePoint: isReparsePoint,
                OwnerIsTrusted: false,
                HasProtectedAcl: false
            );
        }

        var security = new DirectoryInfo(dataRoot).GetAccessControl();
        return new DataRootFacts(
            Exists: true,
            IsDirectory: true,
            IsReparsePoint: false,
            OwnerIsTrusted: ProtectedAcl.HasTrustedOwner(security),
            HasProtectedAcl: ProtectedAcl.IsProtected(security)
        );
    }

    // File.GetAttributes reads a link itself, also when its target is gone; Directory.Exists follows it.
    private static FileAttributes? ReadAttributes(string path)
    {
        try
        {
            return File.GetAttributes(path);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // Missing is an expected state: the caller creates the folder.
            return null;
        }
    }

    // The parent is created on its own first: Create would apply the protected ACL to it as well, and the agent
    // installed there must stay readable.
    private static DataRootCreated Create(string dataRoot)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dataRoot)!);
        new DirectoryInfo(dataRoot).Create(ProtectedAcl.CreateRootSecurity());
        return new DataRootCreated();
    }
}
