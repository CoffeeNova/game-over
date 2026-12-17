using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace GameOver.Host.IntegrationTests.Devices;

internal sealed class PairingCleanupBatchProbe : DbCommandInterceptor
{
    private readonly string _connectionString;
    private readonly List<int> _deletedRows = [];
    private Guid[] _pairingIds = [];
    private bool _enabled;

    public PairingCleanupBatchProbe(string connectionString)
    {
        _connectionString = connectionString;
    }

    public IReadOnlyList<int> DeletedRows => _deletedRows;

    public void Start(Guid[] pairingIds)
    {
        _pairingIds = pairingIds;
        _deletedRows.Clear();
        _enabled = true;
    }

    public void Stop() => _enabled = false;

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        if (!_enabled || !IsPairingDelete(command))
            return result;

        // Another PostgreSQL session can see the previous deletes only after their transaction has released its locks.
        var remaining = await CountRemaining(cancellationToken);
        remaining.ShouldBe(_pairingIds.Length - _deletedRows.Sum(), "Each batch must commit before the next delete.");
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        int result,
        CancellationToken cancellationToken = default
    )
    {
        if (_enabled && IsPairingDelete(command) && result > 0)
            _deletedRows.Add(result);

        return ValueTask.FromResult(result);
    }

    public async Task<int> CountRemaining(CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM devices.pairings WHERE id = ANY(@ids)",
            connection
        );
        command.Parameters.AddWithValue("ids", _pairingIds);
        var count = await command.ExecuteScalarAsync(cancellationToken);
        return checked((int)count.ShouldBeOfType<long>());
    }

    private static bool IsPairingDelete(DbCommand command) =>
        command.CommandText.StartsWith("DELETE FROM devices.pairings", StringComparison.OrdinalIgnoreCase);
}
