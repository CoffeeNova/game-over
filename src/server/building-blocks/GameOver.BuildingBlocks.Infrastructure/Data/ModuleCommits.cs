using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

internal sealed class ModuleCommits : IModuleCommits
{
    private readonly ModuleDbContext _context;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IReadOnlyCollection<string> _conflictIndexes;

    public ModuleCommits(ModuleDbContext context, IUnitOfWork unitOfWork, IReadOnlyCollection<string> conflictIndexes)
    {
        _context = context;
        _unitOfWork = unitOfWork;
        _conflictIndexes = conflictIndexes;
    }

    // After any failure the tracker is cleared, so a later save cannot store the failed change or its events.
    public async Task<CommitResult> Commit(CancellationToken cancellationToken)
    {
        try
        {
            await _unitOfWork.SaveChanges(cancellationToken);
            return new ChangesCommitted();
        }
        catch (DbUpdateException exception) when (IsConflict(exception))
        {
            _context.ChangeTracker.Clear();
            return new ConflictError();
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    private bool IsConflict(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException
        || exception is { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } inner }
            && _conflictIndexes.Contains(inner.ConstraintName);
}
