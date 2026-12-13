using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Devices.Application;
using GameOver.Families.Application;
using GameOver.Identity.Application;
using GameOver.Notifications.Application;
using GameOver.Policies.Application;
using GameOver.Security.Application;
using GameOver.Usage.Application;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests;

public sealed class ModuleRegistrationTests
{
    private static readonly (Type Marker, string Key)[] _modulesWithDbContext =
    [
        (typeof(IdentityModule), IdentityModule.Key),
        (typeof(FamiliesModule), FamiliesModule.Key),
        (typeof(DevicesModule), DevicesModule.Key),
        (typeof(PoliciesModule), PoliciesModule.Key),
        (typeof(UsageModule), UsageModule.Key),
        (typeof(SecurityModule), SecurityModule.Key),
        (typeof(NotificationsModule), NotificationsModule.Key),
    ];

    [TestCaseSource(nameof(_modulesWithDbContext))]
    public async Task ModuleKeys_ResolveUnitOfWork_ForEveryModuleWithDbContext((Type Marker, string Key) module)
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        await using var scope = factory.Services.CreateAsyncScope();

        // Act
        var unitOfWork = scope.ServiceProvider.GetKeyedService<IUnitOfWork>(module.Key);

        // Assert
        unitOfWork.ShouldNotBeNull();
        module.Marker.Assembly.GetName().Name.ShouldBe(module.Key);
    }

    [Test]
    public async Task ModuleMigrators_CoverEveryModuleWithDbContext_WhenHostIsBuilt()
    {
        // Arrange
        await using var factory = new GameOverFactory(PostgresFixture.ConnectionString);
        await using var scope = factory.Services.CreateAsyncScope();

        // Act
        var schemas = scope.ServiceProvider.GetServices<IModuleMigrator>().Select(migrator => migrator.Schema).ToList();

        // Assert
        schemas.ShouldBe(
            ["identity", "families", "devices", "policies", "usage", "security", "notifications"],
            ignoreOrder: true
        );
    }
}
