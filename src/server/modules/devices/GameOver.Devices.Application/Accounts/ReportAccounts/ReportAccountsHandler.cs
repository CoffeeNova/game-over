using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Domain.Accounts;
using GameOver.Devices.Domain.Devices;
using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.Devices.Application.Accounts.ReportAccounts;

public sealed class ReportAccountsHandler : ICommandHandler<ReportAccountsCommand, ReportAccountsResult>
{
    private readonly IReadRepository<Device> _devices;
    private readonly IRepository<DeviceAccount> _accounts;
    private readonly IDeviceAccountsLock _lock;
    private readonly ICallerContext _caller;
    private readonly TimeProvider _clock;
    private readonly ILogger<ReportAccountsHandler> _logger;

    public ReportAccountsHandler(
        IReadRepository<Device> devices,
        IRepository<DeviceAccount> accounts,
        IDeviceAccountsLock accountsLock,
        ICallerContext caller,
        TimeProvider clock,
        ILogger<ReportAccountsHandler> logger
    )
    {
        _devices = devices;
        _accounts = accounts;
        _lock = accountsLock;
        _caller = caller;
        _clock = clock;
        _logger = logger;
    }

    public async ValueTask<ReportAccountsResult> Handle(
        ReportAccountsCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);
        var device = await _devices.GetById(_caller.RequiredDeviceId, cancellationToken);
        if (device is null)
            return new NotFoundError();

        // Before the read: overlapping reports of one PC would each write what the other did not see.
        await _lock.Acquire(device.Id, cancellationToken);
        var stored = await _accounts.List(new AccountsOfDevice(device.Id), cancellationToken);
        var result = AccountInventory.Apply(device, stored, command.Accounts, _clock.GetUtcNow());
        return result switch
        {
            AccountInventoryApplied applied => Store(device.Id, command.Accounts.Count, applied),
            ValidationError invalid => invalid,
            null => throw new UnreachableException(),
        };
    }

    private AccountsReported Store(Guid deviceId, int reported, AccountInventoryApplied applied)
    {
        foreach (var account in applied.Added)
            _accounts.Add(account);
        foreach (var account in applied.Evicted)
            _accounts.Remove(account);

        _logger.LogInformation(
            "Device {DeviceId} reported {ReportedCount} accounts: {AddedCount} added, {RemovedCount} removed, {EvictedCount} deleted early.",
            deviceId,
            reported,
            applied.Added.Count,
            applied.RemovedCount,
            applied.Evicted.Count
        );
        return new AccountsReported(reported, applied.Added.Count, applied.RemovedCount, applied.Evicted.Count);
    }
}
