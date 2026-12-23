namespace GameOver.BuildingBlocks.Infrastructure.Events;

internal interface IIntegrationEventDispatcher
{
    Task<DeliveryResult> Dispatch(string name, Guid familyId, string payload, CancellationToken cancellationToken);
}
