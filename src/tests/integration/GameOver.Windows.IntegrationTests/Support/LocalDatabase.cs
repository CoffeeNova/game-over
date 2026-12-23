using System.Globalization;
using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.Infrastructure.Data;
using Microsoft.Data.Sqlite;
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

    public async Task<long> Scalar(string sql, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection($"Data Source={_path};Pooling=False");
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    public async Task Execute(string sql, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection($"Data Source={_path};Pooling=False");
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }
}
