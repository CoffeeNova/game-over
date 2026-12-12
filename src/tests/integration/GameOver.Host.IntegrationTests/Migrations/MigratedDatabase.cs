using GameOver.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Host.IntegrationTests.Migrations;

// A new database of its own with the migrations of every module applied.
internal sealed class MigratedDatabase
{
    private MigratedDatabase(string connectionString)
    {
        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    private static CancellationToken CancellationToken => TestContext.CurrentContext.CancellationToken;

    public static async Task<MigratedDatabase> Create()
    {
        var connectionString = await DatabaseInspector.CreateDatabase(CancellationToken);
        await using var factory = new GameOverFactory(connectionString);
        await Migrate(factory);
        return new MigratedDatabase(connectionString);
    }

    public static async Task Migrate(GameOverFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        foreach (var migrator in scope.ServiceProvider.GetServices<IModuleMigrator>())
            await migrator.Migrate(CancellationToken);
    }
}
