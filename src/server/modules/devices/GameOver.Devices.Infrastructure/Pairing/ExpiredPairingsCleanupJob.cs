using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using PairingAggregate = GameOver.Devices.Domain.Pairing.Pairing;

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
        var pairings = _database.Set<PairingAggregate>();
        await DeleteBatches(
            pairings.Where(pairing => pairing.ConfirmedAt == null && pairing.ExpiresAt <= unconfirmedCutoff),
            cancellationToken
        );
        await DeleteBatches(pairings.Where(pairing => pairing.ConfirmedAt <= confirmedCutoff), cancellationToken);
    }

    private static async Task DeleteBatches(IQueryable<PairingAggregate> eligible, CancellationToken cancellationToken)
    {
        var batchIds = eligible.OrderBy(pairing => pairing.Id).Select(pairing => pairing.Id).Take(BatchSize);
        // Keep the age predicate on the DELETE itself and let each statement commit before the next batch.
        var batch = eligible.Where(pairing => batchIds.Contains(pairing.Id));
        int deleted;
        do deleted = await batch.ExecuteDeleteAsync(cancellationToken);
        while (deleted > 0);
    }
}
