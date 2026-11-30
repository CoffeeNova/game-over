using System.Diagnostics.CodeAnalysis;
using GameOver.BuildingBlocks.Domain;

namespace GameOver.BuildingBlocks.Application.Events;

/// <summary>
/// Handles a domain event of the same module after the unit of work has committed. Register explicitly in the
/// module's Bootstrap.
/// </summary>
[SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "Handler naming matches Mediator handlers; this is not a .NET event delegate."
)]
public interface IDomainEventHandler<in TEvent>
    where TEvent : IDomainEvent
{
    Task Handle(TEvent domainEvent, CancellationToken cancellationToken);
}
