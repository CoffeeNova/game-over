namespace GameOver.Windows.Application.Storage;

public closed record DataRootOutcome;

public sealed record DataRootCreated : DataRootOutcome;

public sealed record DataRootRecreated(RecreateReason Reason) : DataRootOutcome;

public sealed record DataRootRepaired : DataRootOutcome;

public sealed record DataRootForeignEntriesRemoved : DataRootOutcome;

public sealed record DataRootUnchanged : DataRootOutcome;
