using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.Infrastructure.Jobs;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Devices.Infrastructure.Accounts;

// Accounts are family-owned, but the job has no caller and retention applies to every family alike: it skips the family
// scope and selects by the age of the row only (ADR-0014). No advisory lock: requests take none for accounts, and the
// delete repeats its condition on the row, so an account reported again in the meantime stays.
internal sealed class RemovedAccountsCleanupJob : ICleanupJob
{
    private const int BatchSize = 1000;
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
        var accounts = _database.Set<DeviceAccount>().AcrossFamilies();
        var expired = accounts.Where(account => account.RemovedAt <= cutoff);
        int deleted;
        do
        {
            var batch = expired.OrderBy(account => account.Id).Take(BatchSize).Select(account => account.Id);
            deleted = await accounts
                .Where(account => batch.Contains(account.Id) && account.RemovedAt <= cutoff)
                .ExecuteDeleteAsync(cancellationToken);
        } while (deleted == BatchSize);
    }
}
