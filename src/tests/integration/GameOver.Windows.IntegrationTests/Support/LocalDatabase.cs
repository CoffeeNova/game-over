using System.Globalization;
using GameOver.Windows.Domain.Accounting;
using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GameOver.Windows.IntegrationTests.Support;

// Migrates a local database the way the service does at start, then runs single statements against it.
internal sealed class LocalDatabase : IAsyncDisposable
{
    private readonly ServiceProvider _provider;
    private readonly string _path;

    private LocalDatabase(ServiceProvider provider, string path)
    {
        _provider = provider;
        _path = path;
    }

    public string DatabasePath => _path;

    public static async Task<LocalDatabase> Migrate(string dataRoot, CancellationToken cancellationToken)
    {
        var provider = new ServiceCollection().AddLogging().AddWindowsInfrastructure(dataRoot).BuildServiceProvider();
        var migration = provider.GetServices<IHostedService>().OfType<LocalDatabaseMigration>().Single();
        await migration.StartAsync(cancellationToken);
        return new LocalDatabase(provider, Path.Combine(dataRoot, LocalDbContext.FileName));
    }

    public AsyncServiceScope CreateScope() => _provider.CreateAsyncScope();

    public async Task Store(object[] aggregates, CancellationToken cancellationToken)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        context.AddRange(aggregates);
        await context.SaveChangesAsync(cancellationToken);
    }

    // Oldest first: the IDs are ordered by time.
    public async Task<IReadOnlyList<UsageInterval>> Intervals(CancellationToken cancellationToken)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<LocalDbContext>();
        var intervals = await context.Set<UsageInterval>().AsNoTracking().ToListAsync(cancellationToken);
        return [.. intervals.OrderBy(interval => interval.Id)];
    }

    public async Task<long> Scalar(string sql, CancellationToken cancellationToken)
    {
        await using var connection = await Open(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    // The details of EXPLAIN QUERY PLAN, one line per step.
    public async Task<string> QueryPlan(string sql, CancellationToken cancellationToken)
    {
        await using var connection = await Open(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"EXPLAIN QUERY PLAN {sql}";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        List<string> steps = [];
        while (await reader.ReadAsync(cancellationToken))
            steps.Add(reader.GetString(3));

        return string.Join('\n', steps);
    }

    public async Task Execute(string sql, CancellationToken cancellationToken)
    {
        await using var connection = await Open(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }

    private async Task<SqliteConnection> Open(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection($"Data Source={_path};Pooling=False");
        await connection.OpenAsync(cancellationToken);
        return connection;
    }
}
