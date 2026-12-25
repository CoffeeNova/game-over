using Ardalis.Specification;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.Policies.Domain.Limits;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Policies;

internal static class StoredPolicies
{
    public static async Task<ChildPolicy?> Find(IServiceProvider services, Guid familyId, Guid childId)
    {
        await using var scope = CreateScope(services, familyId);
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<ChildPolicy>>();
        return await repository.FirstOrDefault(new EveryPolicy(childId), Cancellation);
    }

    public static async Task<IReadOnlyList<ChildPolicyVersion>> Versions(
        IServiceProvider services,
        Guid familyId,
        Guid childId
    )
    {
        await using var scope = CreateScope(services, familyId);
        var repository = scope.ServiceProvider.GetRequiredService<IReadRepository<ChildPolicyVersion>>();
        var versions = await repository.List(new EveryVersion(childId), Cancellation);
        return [.. versions.OrderBy(version => version.Version)];
    }

    public static AsyncServiceScope CreateScope(IServiceProvider services, Guid familyId)
    {
        var scope = services.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [familyId]);
        return scope;
    }

    private static CancellationToken Cancellation => TestContext.CurrentContext.CancellationToken;

    private sealed class EveryPolicy : Specification<ChildPolicy>
    {
        public EveryPolicy(Guid childId)
        {
            Query.Where(policy => policy.ChildId == childId);
        }
    }

    private sealed class EveryVersion : Specification<ChildPolicyVersion>
    {
        public EveryVersion(Guid childId)
        {
            Query.Where(version => version.ChildId == childId);
        }
    }
}
