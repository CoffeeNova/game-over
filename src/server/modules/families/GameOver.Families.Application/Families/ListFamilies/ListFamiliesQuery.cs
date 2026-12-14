using GameOver.Families.Application.Families.Models;
using Mediator;

namespace GameOver.Families.Application.Families.ListFamilies;

public sealed record ListFamiliesQuery : IQuery<IReadOnlyList<FamilySummaryModel>>;
