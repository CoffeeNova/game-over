using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Families.Application.Families.Models;
using Mediator;

namespace GameOver.Families.Application.Families.CreateFamily;

public sealed record CreateFamilyCommand(string Name, string TimeZone) : ICommand<CreateFamilyResult>;

public union CreateFamilyResult(FamilyModel, ValidationError, ConflictError);
