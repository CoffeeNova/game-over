namespace GameOver.Windows.Application.Storage;

public sealed record DataRootFacts(
    bool Exists,
    bool IsDirectory,
    bool IsReparsePoint,
    bool OwnerIsTrusted,
    bool HasProtectedAcl
)
{
    public static readonly DataRootFacts Missing = new(false, false, false, false, false);
}
