using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Application.Pairing.CompensatePairings;
using GameOver.Devices.Domain.Pairing;
using GameOver.Devices.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Devices.Infrastructure.Pairing;

// Pairings are not family-owned, so no family scope applies. No advisory lock: the pairing row's xmin serializes the
// job and requests (the loser of a conflict rolls back), and Identity's per-device lock serializes Create and Deactivate.
internal sealed class ExpiredPairingsCleanupJob : ICleanupJob
{
    private static readonly TimeSpan _unclaimedRetention = TimeSpan.FromHours(1);
    private static readonly TimeSpan _completedRetention = TimeSpan.FromHours(24);
    private static readonly TimeSpan _releasedRetention = TimeSpan.FromHours(1);
    private readonly DevicesDbContext _database;
    private readonly IPairingCompensation _compensation;
    private readonly TimeProvider _clock;
    private const int BatchSize = 1000;

    public ExpiredPairingsCleanupJob(DevicesDbContext database, IPairingCompensation compensation, TimeProvider clock)
    {
        _database = database;
        _compensation = compensation;
        _clock = clock;
    }

    public string Name => "devices-pairings";

    public async Task Run(CancellationToken cancellationToken)
    {
        PairingCompensationResult result;
        try
        {
            result = await _compensation.Run(cancellationToken);
        }
        finally
        {
            await DeleteExpired(cancellationToken);
        }

        if (result is PairingCompensationError error)
            throw new InvalidOperationException($"Compensation failed for {error.FailedRows} pairings.");
    }

    private async Task DeleteExpired(CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var unclaimedCutoff = now - _unclaimedRetention;
        var completedCutoff = now - _completedRetention;
        var releasedCutoff = now - _releasedRetention;
        var pairings = _database.Set<PairingRequest>();
        await DeleteInBatches(
            pairings.Where(pairing => pairing.ConfirmedAt == null && pairing.ExpiresAt <= unclaimedCutoff),
            cancellationToken
        );
        await DeleteInBatches(pairings.Where(pairing => pairing.CompletedAt <= completedCutoff), cancellationToken);
        await DeleteInBatches(
            pairings.Where(pairing => pairing.IdentityReleasedAt <= releasedCutoff),
            cancellationToken
        );
    }

    private async Task DeleteInBatches(IQueryable<PairingRequest> expired, CancellationToken cancellationToken)
    {
        int deleted;
        do
        {
            var batch = expired.OrderBy(pairing => pairing.Id).Take(BatchSize).Select(pairing => pairing.Id);
            deleted = await _database
                .Set<PairingRequest>()
                .Where(pairing => batch.Contains(pairing.Id))
                .ExecuteDeleteAsync(cancellationToken);
        } while (deleted == BatchSize);
    }
}
