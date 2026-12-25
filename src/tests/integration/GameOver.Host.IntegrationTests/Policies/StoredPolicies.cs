using GameOver.BuildingBlocks.Application.Data;
using GameOver.Host.IntegrationTests.Families;
using GameOver.Policies.Application.Limits;
using GameOver.Policies.Domain.Limits;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Policies;

internal static class StoredPolicies
{
    public static async Task<ChildPolicy?> Find(IServiceProvider services, Guid familyId, Guid childId)
    {
        await using var scope = FamilyScopes.CreateForParent(services, familyId);
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<ChildPolicy>>();
        return await repository.FirstOrDefault(new PolicyOfChild(familyId, childId), Cancellation);
    }

    public static async Task<IReadOnlyList<ChildPolicyVersion>> Versions(
        IServiceProvider services,
        Guid familyId,
        Guid childId
    )
    {
        await using var scope = FamilyScopes.CreateForParent(services, familyId);
        var repository = scope.ServiceProvider.GetRequiredService<IRepository<ChildPolicyVersion>>();
        var versions = await repository.List(new VersionsOfChild(familyId, childId), Cancellation);
        return [.. versions.OrderBy(version => version.Version)];
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;
}
