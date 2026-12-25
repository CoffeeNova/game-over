using System.Diagnostics;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Application.Pairing.CompensatePairings;
using GameOver.Devices.Domain.Pairing;
using GameOver.Devices.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GameOver.Devices.Infrastructure.Pairing;

// Pairings are not family-owned, so no family scope applies. No advisory lock: the pairing row's xmin serializes the
// job and requests (the loser of a conflict rolls back), and Identity's per-device lock serializes Create and Deactivate.
internal sealed class ExpiredPairingsCleanupJob : ICleanupJob
{
    private const int BatchSize = 1000;

    private static readonly TimeSpan _unclaimedRetention = TimeSpan.FromHours(1);
    private static readonly TimeSpan _completedRetention = TimeSpan.FromHours(24);
    private static readonly TimeSpan _releasedRetention = TimeSpan.FromHours(1);
    private readonly DevicesDbContext _database;
    private readonly IPairingCompensation _compensation;
    private readonly TimeProvider _clock;
    private readonly ILogger<ExpiredPairingsCleanupJob> _logger;

    public ExpiredPairingsCleanupJob(
        DevicesDbContext database,
        IPairingCompensation compensation,
        TimeProvider clock,
        ILogger<ExpiredPairingsCleanupJob> logger
    )
    {
        _database = database;
        _compensation = compensation;
        _clock = clock;
        _logger = logger;
    }

    public string Name => "devices-pairings";

    public async Task<CleanupJobResult> Run(CancellationToken cancellationToken)
    {
        PairingCompensationResult result;
        try
        {
            result = await Compensate(cancellationToken);
        }
        finally
        {
            await DeleteExpired(cancellationToken);
        }

        return result switch
        {
            PairingsCompensated => new CleanupCompleted(),
            PairingCompensationError error => new CleanupIncompleteError(error.FailedRows),
            null => throw new UnreachableException(),
        };
    }

    private async Task<PairingCompensationResult> Compensate(CancellationToken cancellationToken)
    {
        try
        {
            return await _compensation.Run(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Logged before the deletes run: an exception from them would replace this one.
            _logger.LogError(exception, "Pairing compensation failed.");
            throw;
        }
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
