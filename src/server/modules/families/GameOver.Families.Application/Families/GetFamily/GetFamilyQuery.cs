using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Families.Models;
using Mediator;

namespace GameOver.Families.Application.Families.GetFamily;

public sealed record GetFamilyQuery(Guid FamilyId) : IQuery<GetFamilyResult>;

public union GetFamilyResult(FamilyModel, NotFoundError);
