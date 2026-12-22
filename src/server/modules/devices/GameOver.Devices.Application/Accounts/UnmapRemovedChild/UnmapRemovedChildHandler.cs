using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.Devices.Domain.Accounts;
using GameOver.Families.Contracts.Children;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.Devices.Application.Accounts.UnmapRemovedChild;

internal sealed class UnmapRemovedChildHandler : IIntegrationEventHandler<ChildProfileRemoved>
{
    private readonly IReadRepository<DeviceAccount> _reader;
    private readonly IRepository<DeviceAccount> _accounts;
    private readonly IDeviceAccountsLock _lock;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<UnmapRemovedChildHandler> _logger;

    public UnmapRemovedChildHandler(
        IReadRepository<DeviceAccount> reader,
        IRepository<DeviceAccount> accounts,
        IDeviceAccountsLock accountsLock,
        [FromKeyedServices(DevicesModule.Key)] IUnitOfWork unitOfWork,
        ILogger<UnmapRemovedChildHandler> logger
    )
    {
        _reader = reader;
        _accounts = accounts;
        _lock = accountsLock;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task Handle(ChildProfileRemoved integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var deviceIds = await _reader.List(
            new DeviceIdsOfChildAccounts(integrationEvent.FamilyId, integrationEvent.ChildId),
            cancellationToken
        );
        if (deviceIds.Count == 0)
            return;

        var accounts = await LockAndList(integrationEvent, deviceIds, cancellationToken);

        foreach (var account in accounts)
            account.Unmap();

        await _unitOfWork.SaveChanges(cancellationToken);
        _logger.LogInformation(
            "Unmapped {AccountCount} accounts of removed child {ChildId}.",
            accounts.Count,
            integrationEvent.ChildId
        );
    }

    // Locks before the read: a report or the cleanup job may delete a row, which would fail the whole save. One order
    // for every removal, so that two of them cannot deadlock.
    private async Task<IReadOnlyList<DeviceAccount>> LockAndList(
        ChildProfileRemoved removed,
        IReadOnlyList<Guid> deviceIds,
        CancellationToken cancellationToken
    )
    {
        foreach (var deviceId in deviceIds.Distinct().Order())
            await _lock.Acquire(deviceId, cancellationToken);
        return await _accounts.List(new AccountsOfChild(removed.FamilyId, removed.ChildId), cancellationToken);
    }
}
