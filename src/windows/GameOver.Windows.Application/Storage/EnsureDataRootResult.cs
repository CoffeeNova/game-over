namespace GameOver.Windows.Application.Storage;

public sealed record DataRootCreated;

public sealed record DataRootVerified;

public sealed record DataRootRejectedError(DataRootDefect Defect);

public union EnsureDataRootResult(DataRootCreated, DataRootVerified, DataRootRejectedError);
