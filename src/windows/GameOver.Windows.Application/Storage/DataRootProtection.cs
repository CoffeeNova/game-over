namespace GameOver.Windows.Application.Storage;

// Works on paths, not on one open handle: only administrators can change the parent folder (ADR-0030, decision 1).
internal sealed class DataRootProtection : IDataRootProtection
{
    private readonly IFileSystem _files;

    public DataRootProtection(IFileSystem files) => _files = files;

    public EnsureDataRootResult Ensure(string dataRoot)
    {
        try
        {
            if (_files.GetAttributes(dataRoot) is not { } attributes)
                return Create(dataRoot);
            if (FindDefect(dataRoot, attributes) is { } defect)
                return new DataRootRejectedError(defect);

            return new DataRootVerified();
        }
        catch (UnauthorizedAccessException)
        {
            return new DataRootRejectedError(DataRootDefect.AccessDenied);
        }
    }

    private DataRootDefect? FindDefect(string dataRoot, FileAttributes attributes)
    {
        if (attributes.HasFlag(FileAttributes.ReparsePoint))
            return DataRootDefect.ReparsePoint;
        if (!attributes.HasFlag(FileAttributes.Directory))
            return DataRootDefect.NotDirectory;

        var security = _files.GetFolderSecurity(dataRoot);
        if (!security.OwnerIsTrusted)
            return DataRootDefect.ForeignOwner;

        return security.IsProtected ? null : DataRootDefect.PermissionsChanged;
    }

    // The parent is created on its own first and stays unprotected: the agent installed there must be readable.
    private DataRootCreated Create(string dataRoot)
    {
        _files.CreateFolder(Path.GetDirectoryName(dataRoot)!);
        _files.CreateProtectedFolder(dataRoot);
        return new DataRootCreated();
    }
}
