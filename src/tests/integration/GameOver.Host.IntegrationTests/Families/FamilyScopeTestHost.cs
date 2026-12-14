using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.Host.IntegrationTests.Families.ScopeTest;
using GameOver.Host.IntegrationTests.Identity;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Families;

// A host with a test module whose entity is family-owned, so the family scope can be proven through real requests.
internal sealed class FamilyScopeTestHost : TokenTestHost
{
    public const string ScopedItems = "/test/scoped-items";
    public const string DeviceScopedItems = "/test/device/scoped-items";

    private const string ModuleKey = "GameOver.Host.IntegrationTests.ScopeTest";

    private FamilyScopeTestHost(HostParts parts)
        : base(parts) { }

    public static async Task<FamilyScopeTestHost> Create()
    {
        var host = new FamilyScopeTestHost(await Build(Configure, MapProbes));
        await host.CreateTables();
        return host;
    }

    public async Task<Guid> SeedItem(Guid familyId)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        scope
            .ServiceProvider.GetRequiredService<ICallerContextWriter>()
            .Initialize(new ParentCaller(Guid.NewGuid()), [familyId]);
        var context = scope.ServiceProvider.GetRequiredService<ScopeTestDbContext>();
        var item = ScopedItem.Create(familyId);
        context.Items.Add(item);
        await context.SaveChangesAsync(TestContext.CurrentContext.CancellationToken);
        return item.Id;
    }

    private static void Configure(IServiceCollection services) =>
        services.AddModuleDbContext<ScopeTestDbContext>(ScopeTestDbContext.Schema, ModuleKey);

    private async Task CreateTables()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ScopeTestDbContext>();
        // The database exists already (migrated), so EnsureCreated would do nothing.
        await context
            .GetService<IRelationalDatabaseCreator>()
            .CreateTablesAsync(TestContext.CurrentContext.CancellationToken);
    }

    private static void MapProbes(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"{ScopedItems}/{{id:guid}}", GetItem).RequireAuthorization(ParentPolicies.ParentAccount);
        endpoints.MapGet(ScopedItems, GetItems).RequireAuthorization(ParentPolicies.ParentAccount);
        endpoints.MapGet($"{DeviceScopedItems}/{{id:guid}}", GetItem).RequireAuthorization(DevicePolicies.DeviceToken);
    }

    private static async Task<Results<Ok<ScopedItemResponse>, NotFound>> GetItem(
        Guid id,
        ScopeTestDbContext context,
        CancellationToken cancellationToken
    )
    {
        var item = await context.Items.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        return item is null ? TypedResults.NotFound() : TypedResults.Ok(new ScopedItemResponse(item.Id, item.FamilyId));
    }

    private static async Task<Ok<List<ScopedItemResponse>>> GetItems(
        ScopeTestDbContext context,
        CancellationToken cancellationToken
    )
    {
        var items = await context
            .Items.Select(item => new ScopedItemResponse(item.Id, item.FamilyId))
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(items);
    }
}
