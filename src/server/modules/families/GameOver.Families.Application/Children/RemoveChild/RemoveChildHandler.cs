using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Domain.Children;
using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.Families.Application.Children.RemoveChild;

public sealed class RemoveChildHandler : ICommandHandler<RemoveChildCommand, RemoveChildResult>
{
    private readonly IRepository<ChildProfile> _children;
    private readonly ILogger<RemoveChildHandler> _logger;

    public RemoveChildHandler(IRepository<ChildProfile> children, ILogger<RemoveChildHandler> logger)
    {
        _children = children;
        _logger = logger;
    }

    public async ValueTask<RemoveChildResult> Handle(RemoveChildCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var child = await _children.FirstOrDefault(
            new ChildOfFamily(command.FamilyId, command.ChildId),
            cancellationToken
        );
        if (child is null)
            return new NotFoundError();

        child.MarkRemoved();
        _children.Remove(child);
        _logger.LogInformation("Removing child {ChildId} in family {FamilyId}.", child.Id, child.FamilyId);
        return new ChildRemoved();
    }
}
