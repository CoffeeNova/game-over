using GameOver.ArchitectureTests.LookalikeMediator;

namespace GameOver.ArchitectureTests.HandlerFixtures.Orders.Application;

// Implements an interface that is named like a Mediator handler but is not one.
public sealed class LookalikeHandler : ICommandHandler<string>;
