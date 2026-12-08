using GameOver.BuildingBlocks.Infrastructure.Persistence;
using GameOver.Host.Bootstrap;

namespace GameOver.Host.Migrations;

internal static class MigrateCommand
{
    public const string Name = "migrate";

    extension(IServiceProvider services)
    {
        public async Task MigrateModules(CancellationToken cancellationToken)
        {
            await services.ValidateStartupOptions(cancellationToken);
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("GameOver.Host.Migrations");
            await using var scope = services.CreateAsyncScope();
            foreach (var migrator in scope.ServiceProvider.GetServices<IModuleMigrator>())
            {
                logger.LogInformation("Applying migrations for {Schema}", migrator.Schema);
                await migrator.Migrate(cancellationToken);
                logger.LogInformation("Applied migrations for {Schema}", migrator.Schema);
            }
        }
    }
}
