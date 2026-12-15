using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Children.Models;
using Mediator;

namespace GameOver.Families.Application.Children.UpdateChild;

public sealed record UpdateChildCommand(Guid FamilyId, Guid ChildId, string DisplayName, string? Avatar)
    : ICommand<UpdateChildResult>;

public union UpdateChildResult(ChildProfileModel, ValidationError, NotFoundError);
