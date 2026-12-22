using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Devices.Infrastructure.Accounts;

// Deletes across families by the age of the row (ADR-0014). One transaction per device under the lock of its reports
// (ADR-0022): a report may be bringing an account back, so a locked device waits for the next run.
internal sealed class RemovedAccountsCleanupJob : ICleanupJob
{
    private readonly DevicesDbContext _database;
    private readonly TimeProvider _clock;

    public RemovedAccountsCleanupJob(DevicesDbContext database, TimeProvider clock)
    {
        _database = database;
        _clock = clock;
    }

    public string Name => "devices-accounts";

    public async Task Run(CancellationToken cancellationToken)
    {
        var cutoff = _clock.GetUtcNow() - DeviceAccount.RemovedRetention;
        var expired = _database.Set<DeviceAccount>().AcrossFamilies().Where(account => account.RemovedAt <= cutoff);
        var deviceIds = await expired.Select(account => account.DeviceId).Distinct().ToListAsync(cancellationToken);
        foreach (var deviceId in deviceIds)
            await DeleteUnlessLocked(expired, deviceId, cancellationToken);
    }

    private async Task DeleteUnlessLocked(
        IQueryable<DeviceAccount> expired,
        Guid deviceId,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await _database.Database.BeginTransactionAsync(cancellationToken);
        if (!await TryLock(deviceId, cancellationToken))
            return;

        await expired.Where(account => account.DeviceId == deviceId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private Task<bool> TryLock(Guid deviceId, CancellationToken cancellationToken)
    {
        var key = DeviceAccountsLockKey.For(deviceId);
        return _database
            .Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtextextended({key}, 0)) AS \"Value\"")
            .SingleAsync(cancellationToken);
    }
}
