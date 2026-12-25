using GameOver.BuildingBlocks.Application.Callers;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Families;

internal static class FamilyScopes
{
    public static AsyncServiceScope CreateForParent(IServiceProvider services, Guid familyId)
    {
        var scope = services.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [familyId]);
        return scope;
    }
}
