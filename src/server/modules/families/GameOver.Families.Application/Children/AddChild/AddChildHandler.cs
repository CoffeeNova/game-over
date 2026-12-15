using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Children.Models;
using GameOver.Families.Domain.Children;
using GameOver.Families.Domain.Families;
using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.Families.Application.Children.AddChild;

public sealed class AddChildHandler : ICommandHandler<AddChildCommand, AddChildResult>
{
    private readonly IReadRepository<Family> _families;
    private readonly IRepository<ChildProfile> _children;
    private readonly ILogger<AddChildHandler> _logger;

    public AddChildHandler(
        IReadRepository<Family> families,
        IRepository<ChildProfile> children,
        ILogger<AddChildHandler> logger
    )
    {
        _families = families;
        _children = children;
        _logger = logger;
    }

    public async ValueTask<AddChildResult> Handle(AddChildCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var family = await _families.GetById(command.FamilyId, cancellationToken);
        if (family is null)
            return new NotFoundError();

        return ChildProfile.Create(family.Id, command.DisplayName, command.Avatar) switch
        {
            ChildProfile child => Add(child),
            ValidationError error => error,
            null => throw new UnreachableException(),
        };
    }

    private ChildProfileModel Add(ChildProfile child)
    {
        _children.Add(child);
        _logger.LogInformation("Adding child {ChildId} in family {FamilyId}.", child.Id, child.FamilyId);
        return ChildProfileMapper.ToModel(child);
    }
}
