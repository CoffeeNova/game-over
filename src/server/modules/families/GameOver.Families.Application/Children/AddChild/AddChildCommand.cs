using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Children.Models;
using Mediator;

namespace GameOver.Families.Application.Children.AddChild;

public sealed record AddChildCommand(Guid FamilyId, string DisplayName, string? Avatar) : ICommand<AddChildResult>;

public union AddChildResult(ChildProfileModel, ValidationError, NotFoundError);
