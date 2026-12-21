namespace GameOver.Windows.Application.Storage;

public enum RecreateReason
{
    ReparsePoint,
    NotDirectory,
    ForeignOwner,
}

public closed record DataRootAction;

public sealed record CreateDataRoot : DataRootAction;

public sealed record RecreateDataRoot(RecreateReason Reason) : DataRootAction;

public sealed record SanitizeDataRoot : DataRootAction;
