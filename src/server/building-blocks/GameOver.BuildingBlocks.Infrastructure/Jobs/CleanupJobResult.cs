using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.BuildingBlocks.Infrastructure.Jobs;

public sealed record CleanupCompleted;

public sealed record CleanupIncompleteError(int FailedRows) : IError;

public union CleanupJobResult(CleanupCompleted, CleanupIncompleteError);
