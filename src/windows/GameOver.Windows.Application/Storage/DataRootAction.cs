namespace GameOver.Windows.Application.Storage;

public closed record DataRootAction;

public sealed record CreateDataRoot : DataRootAction;

public sealed record UseDataRoot : DataRootAction;

public sealed record RejectDataRoot(DataRootDefect Defect) : DataRootAction;
