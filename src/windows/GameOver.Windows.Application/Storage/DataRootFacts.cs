namespace GameOver.Windows.Application.Storage;

public sealed record DataRootFacts(
    bool Exists,
    bool IsDirectory,
    bool IsReparsePoint,
    bool OwnerIsTrusted,
    bool HasProtectedAcl
);
