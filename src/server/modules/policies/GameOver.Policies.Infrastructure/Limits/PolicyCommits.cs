using GameOver.BuildingBlocks.Application.Data;
using GameOver.Policies.Application;
using GameOver.Policies.Application.Limits;
using GameOver.Policies.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Policies.Infrastructure.Limits;

internal sealed class PolicyCommits : IPolicyCommits
{
    private const string PolicyIndex = "ix_child_policies_child_id";
    private const string VersionIndex = "ix_child_policy_versions_child_id_version";

    private readonly PoliciesDbContext _database;
    private readonly IUnitOfWork _unitOfWork;

    public PolicyCommits(PoliciesDbContext database, [FromKeyedServices(PoliciesModule.Key)] IUnitOfWork unitOfWork)
    {
        _database = database;
        _unitOfWork = unitOfWork;
    }

    public async Task<PolicyCommitResult> Commit(CancellationToken cancellationToken)
    {
        try
        {
            await _unitOfWork.SaveChanges(cancellationToken);
            return new PolicyCommitted();
        }
        catch (DbUpdateException exception) when (IsConflict(exception))
        {
            _database.ChangeTracker.Clear();
            return new PolicyChangedError();
        }
        catch
        {
            _database.ChangeTracker.Clear();
            throw;
        }
    }

    private static bool IsConflict(DbUpdateException exception) =>
        exception is DbUpdateConcurrencyException
        || exception is { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } inner }
            && inner.ConstraintName is PolicyIndex or VersionIndex;
}
