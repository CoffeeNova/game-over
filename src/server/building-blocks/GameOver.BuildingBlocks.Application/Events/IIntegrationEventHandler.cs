using System.Diagnostics.CodeAnalysis;
using GameOver.BuildingBlocks.Contracts;

namespace GameOver.BuildingBlocks.Application.Events;

[SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "This is a message handler, not a .NET event delegate (ADR-0014)."
)]
public interface IIntegrationEventHandler<in TEvent>
    where TEvent : IIntegrationEvent
{
    Task Handle(TEvent integrationEvent, CancellationToken cancellationToken);
}
