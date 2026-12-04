using Npgsql;
using Testcontainers.PostgreSql;

namespace OpenIddictSpike.FlowTests;

[SetUpFixture]
public sealed class PostgresFixture
{
    private static PostgreSqlContainer? _container;

    /// <summary>A connection string to a new, not yet created database in the shared container.</summary>
    public static string NewDatabase() =>
        new NpgsqlConnectionStringBuilder(
            _container?.GetConnectionString()
                ?? throw new InvalidOperationException("PostgreSQL container is not running.")
        )
        {
            Database = $"spike_{Guid.NewGuid():N}",
        }.ConnectionString;

    [OneTimeSetUp]
    public async Task StartContainer()
    {
        _container = new PostgreSqlBuilder("postgres:18-alpine").Build();
        await _container.StartAsync();
    }

    [OneTimeTearDown]
    public async Task StopContainer()
    {
        if (_container is not null)
            await _container.DisposeAsync();
    }
}
