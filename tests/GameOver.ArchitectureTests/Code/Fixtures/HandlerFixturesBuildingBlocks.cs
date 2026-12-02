using Mediator;

namespace GameOver.ArchitectureTests.HandlerFixtures.BuildingBlocks.Application;

// A handler outside any module: ADR-0014 does not check references to it.
public sealed record SharedCommand : ICommand<int>;

public sealed class SharedCommandHandler : ICommandHandler<SharedCommand, int>
{
    public ValueTask<int> Handle(SharedCommand command, CancellationToken cancellationToken) => ValueTask.FromResult(0);
}
