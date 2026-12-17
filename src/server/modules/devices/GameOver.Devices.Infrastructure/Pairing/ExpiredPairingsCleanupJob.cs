using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Devices.Infrastructure.Pairing;

internal sealed class ExpiredPairingsCleanupJob : ICleanupJob
{
    private readonly DevicesDbContext _database;
    private readonly TimeProvider _clock;

    private const int BatchSize = 500;
    private const int UnconfirmedRetention = 1;
    private const int ConfirmedRetention = 24;

    public ExpiredPairingsCleanupJob(DevicesDbContext database, TimeProvider clock)
    {
        _database = database;
        _clock = clock;
    }

    public string Name => "devices-pairings";

    public async Task Run(CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var unconfirmedCutoff = now.AddHours(-UnconfirmedRetention);
        var confirmedCutoff = now.AddHours(-ConfirmedRetention);
        await DeleteBatches(() => DeleteUnclaimed(unconfirmedCutoff, cancellationToken));
        await DeleteBatches(() => DeleteCompleted(confirmedCutoff, cancellationToken));
        await DeleteBatches(() => DeleteRevoked(unconfirmedCutoff, cancellationToken));
    }

    private Task<int> DeleteUnclaimed(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        _database.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DELETE FROM devices.pairings
            WHERE claimed_at IS NULL AND expires_at <= {cutoff} AND id IN (
                SELECT id FROM devices.pairings
                WHERE claimed_at IS NULL AND expires_at <= {cutoff}
                ORDER BY id LIMIT {BatchSize} FOR UPDATE SKIP LOCKED
            )
            """,
            cancellationToken
        );

    private Task<int> DeleteCompleted(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        _database.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DELETE FROM devices.pairings
            WHERE completed_at <= {cutoff} AND id IN (
                SELECT id FROM devices.pairings
                WHERE completed_at <= {cutoff}
                ORDER BY id LIMIT {BatchSize} FOR UPDATE SKIP LOCKED
            )
            """,
            cancellationToken
        );

    private Task<int> DeleteRevoked(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        _database.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DELETE FROM devices.pairings
            WHERE failed_at IS NOT NULL AND revoked_at <= {cutoff} AND id IN (
                SELECT id FROM devices.pairings
                WHERE failed_at IS NOT NULL AND revoked_at <= {cutoff}
                ORDER BY id LIMIT {BatchSize} FOR UPDATE SKIP LOCKED
            )
            """,
            cancellationToken
        );

    private static async Task DeleteBatches(Func<Task<int>> delete)
    {
        int deleted;
        do deleted = await delete();
        while (deleted > 0);
    }
}
