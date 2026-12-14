using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Callers;
using GameOver.Families.Application.Families.Models;
using GameOver.Families.Domain.Families;
using GameOver.Identity.Contracts.Parents;
using Mediator;
using Microsoft.Extensions.Logging;

namespace GameOver.Families.Application.Families.CreateFamily;

public sealed class CreateFamilyHandler : ICommandHandler<CreateFamilyCommand, CreateFamilyResult>
{
    private readonly IFamilyCreationLock _lock;
    private readonly IFamilyMemberships _memberships;
    private readonly IRepository<Family> _families;
    private readonly IParentProfiles _profiles;
    private readonly ICallerContext _caller;
    private readonly ILogger<CreateFamilyHandler> _logger;

    public CreateFamilyHandler(
        IFamilyCreationLock familyCreationLock,
        IFamilyMemberships memberships,
        IRepository<Family> families,
        IParentProfiles profiles,
        ICallerContext caller,
        ILogger<CreateFamilyHandler> logger
    )
    {
        _lock = familyCreationLock;
        _memberships = memberships;
        _families = families;
        _profiles = profiles;
        _caller = caller;
        _logger = logger;
    }

    public async ValueTask<CreateFamilyResult> Handle(CreateFamilyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var parentId = ParentId();
        await _lock.Acquire(parentId, cancellationToken);
        var existing = await _memberships.ListFamilyIdsOfParent(parentId, cancellationToken);
        if (existing.Count > 0)
            return new ConflictError();

        return Family.Create(command.Name, command.TimeZone, parentId) switch
        {
            Family family => await Add(family, parentId, cancellationToken),
            ValidationError error => error,
            null => throw new UnreachableException(),
        };
    }

    private async Task<FamilyModel> Add(Family family, Guid parentId, CancellationToken cancellationToken)
    {
        _families.Add(family);
        _logger.LogInformation("Creating family {FamilyId} for parent {ParentId}.", family.Id, parentId);
        var profiles = await _profiles.List([parentId], cancellationToken);
        return FamilyMapper.ToModel(family, profiles);
    }

    // The policy guarantees a parent, so anything else is a programming error.
    private Guid ParentId() =>
        _caller.Caller is ParentCaller parent
            ? parent.ParentId
            : throw new InvalidOperationException("Creating a family needs a parent caller.");
}
