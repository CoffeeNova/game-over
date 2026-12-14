using GameOver.Families.Domain.Families;

namespace GameOver.Families.Application.Families.Models;

public sealed record FamilySummaryModel(Guid Id, string Name, FamilyRole Role);
