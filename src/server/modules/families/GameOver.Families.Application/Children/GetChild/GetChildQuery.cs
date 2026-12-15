using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Children.Models;
using Mediator;

namespace GameOver.Families.Application.Children.GetChild;

public sealed record GetChildQuery(Guid FamilyId, Guid ChildId) : IQuery<GetChildResult>;

public union GetChildResult(ChildProfileModel, NotFoundError);
