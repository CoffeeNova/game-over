using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

public sealed record ChangesSaved;

public union ConflictCheckedSaveResult(ChangesSaved, ConflictError);

public static class ConflictCheckedSaveExtensions
{
    extension(ModuleDbContext context)
    {
        // A concurrency conflict or a violation of one of the unique indexes is a ConflictError. After any failure the
        // tracker is cleared, so a later save cannot store the failed change or its events.
        public async Task<ConflictCheckedSaveResult> SaveUnlessConflict(
            IUnitOfWork unitOfWork,
            IReadOnlyCollection<string> uniqueIndexes,
            CancellationToken cancellationToken
        )
        {
            ArgumentNullException.ThrowIfNull(unitOfWork);
            try
            {
                await unitOfWork.SaveChanges(cancellationToken);
                return new ChangesSaved();
            }
            catch (DbUpdateException exception) when (IsConflict(exception, uniqueIndexes))
            {
                context.ChangeTracker.Clear();
                return new ConflictError();
            }
            catch
            {
                context.ChangeTracker.Clear();
                throw;
            }
        }
    }

    private static bool IsConflict(DbUpdateException exception, IReadOnlyCollection<string> uniqueIndexes) =>
        exception is DbUpdateConcurrencyException
        || exception is { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } inner }
            && uniqueIndexes.Contains(inner.ConstraintName);
}
