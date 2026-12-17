using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Domain.Pairing;
using GameOver.Devices.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Devices.Infrastructure.Pairing;

// Pairings are not family-owned, so no family scope applies. No advisory lock is needed: only unconfirmed rows past
// expiry and confirmed rows are deleted, and confirmation accepts only unexpired pairings.
internal sealed class ExpiredPairingsCleanupJob : ICleanupJob
{
    private const int BatchSize = 1000;
    private static readonly TimeSpan _unconfirmedRetention = TimeSpan.FromHours(1);
    private static readonly TimeSpan _confirmedRetention = TimeSpan.FromHours(24);
    private readonly DevicesDbContext _database;
    private readonly TimeProvider _clock;

    public ExpiredPairingsCleanupJob(DevicesDbContext database, TimeProvider clock)
    {
        _database = database;
        _clock = clock;
    }

    public string Name => "devices-pairings";

    public async Task Run(CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var unconfirmedCutoff = now - _unconfirmedRetention;
        var confirmedCutoff = now - _confirmedRetention;
        var pairings = _database.Set<PairingRequest>();
        await DeleteInBatches(
            pairings.Where(pairing => pairing.ConfirmedAt == null && pairing.ExpiresAt <= unconfirmedCutoff),
            cancellationToken
        );
        await DeleteInBatches(pairings.Where(pairing => pairing.ConfirmedAt <= confirmedCutoff), cancellationToken);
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
