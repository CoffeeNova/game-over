using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Policies.Application;
using GameOver.Policies.Application.Limits;
using GameOver.Policies.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Policies.Infrastructure.Limits;

internal sealed class PolicyCommits : IPolicyCommits
{
    private static readonly string[] _uniqueIndexes = [PolicyIndex, VersionIndex];
    private readonly PoliciesDbContext _database;
    private readonly IUnitOfWork _unitOfWork;

    private const string PolicyIndex = "ix_child_policies_child_id";
    private const string VersionIndex = "ix_child_policy_versions_child_id_version";

    public PolicyCommits(PoliciesDbContext database, [FromKeyedServices(PoliciesModule.Key)] IUnitOfWork unitOfWork)
    {
        _database = database;
        _unitOfWork = unitOfWork;
    }

    public async Task<PolicyCommitResult> Commit(CancellationToken cancellationToken)
    {
        var saved = await _database.SaveUnlessConflict(_unitOfWork, _uniqueIndexes, cancellationToken);
        return saved switch
        {
            ChangesSaved => new PolicyCommitted(),
            ConflictError => new PolicyChangedError(),
            null => throw new UnreachableException(),
        };
    }
}
