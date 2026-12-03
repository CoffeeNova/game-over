using GameOver.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.Options;

namespace GameOver.Host.Migrations;

/// <summary>
/// The <c>migrate</c> command: applies pending migrations of every module and exits. The API never migrates at
/// startup (backend.md); deploys run this command as a one-shot job before the API starts.
/// </summary>
internal static class MigrateCommand
{
    public const string Name = "migrate";

    extension(IServiceProvider services)
    {
        public async Task MigrateModules(CancellationToken cancellationToken)
        {
            // The web host is never started here, so options marked ValidateOnStart are validated explicitly.
            var validator = services.GetService<IAsyncStartupValidator>();
            if (validator is not null)
                await validator.ValidateAsync(cancellationToken);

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
