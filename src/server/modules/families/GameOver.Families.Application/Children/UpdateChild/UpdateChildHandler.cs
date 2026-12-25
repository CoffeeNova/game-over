using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Children.Models;
using GameOver.Families.Domain.Children;
using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.Families.Application.Children.UpdateChild;

public sealed class UpdateChildHandler : ICommandHandler<UpdateChildCommand, UpdateChildResult>
{
    private readonly IRepository<ChildProfile> _children;
    private readonly ILogger<UpdateChildHandler> _logger;

    public UpdateChildHandler(IRepository<ChildProfile> children, ILogger<UpdateChildHandler> logger)
    {
        _children = children;
        _logger = logger;
    }

    public async ValueTask<UpdateChildResult> Handle(UpdateChildCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var child = await _children.FirstOrDefault(
            new ChildOfFamily(command.FamilyId, command.ChildId),
            cancellationToken
        );
        if (child is null)
            return new NotFoundError();

        return child.Update(command.DisplayName, command.Avatar) switch
        {
            ChildProfile updated => ReportUpdated(updated),
            ValidationError error => error,
            null => throw new UnreachableException(),
        };
    }

    private ChildProfileModel ReportUpdated(ChildProfile child)
    {
        _logger.LogInformation("Updating child {ChildId} in family {FamilyId}.", child.Id, child.FamilyId);
        return ChildProfileMapper.ToModel(child);
    }
}
