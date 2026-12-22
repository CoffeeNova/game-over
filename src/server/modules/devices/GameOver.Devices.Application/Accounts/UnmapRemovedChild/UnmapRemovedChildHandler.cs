using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Application.Events;
using GameOver.Devices.Domain.Accounts;
using GameOver.Families.Contracts.Children;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GameOver.Devices.Application.Accounts.UnmapRemovedChild;

internal sealed class UnmapRemovedChildHandler : IIntegrationEventHandler<ChildProfileRemoved>
{
    private readonly IRepository<DeviceAccount> _accounts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<UnmapRemovedChildHandler> _logger;

    public UnmapRemovedChildHandler(
        IRepository<DeviceAccount> accounts,
        [FromKeyedServices(DevicesModule.Key)] IUnitOfWork unitOfWork,
        ILogger<UnmapRemovedChildHandler> logger
    )
    {
        _accounts = accounts;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task Handle(ChildProfileRemoved integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var accounts = await _accounts.List(
            new AccountsOfChild(integrationEvent.FamilyId, integrationEvent.ChildId),
            cancellationToken
        );
        if (accounts.Count == 0)
            return;

        foreach (var account in accounts)
            account.Unmap();

        await _unitOfWork.SaveChanges(cancellationToken);
        _logger.LogInformation(
            "Unmapped {AccountCount} accounts of removed child {ChildId}.",
            accounts.Count,
            integrationEvent.ChildId
        );
    }
}
