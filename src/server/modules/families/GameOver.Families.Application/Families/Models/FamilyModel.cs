using GameOver.Families.Application.Children.Models;

namespace GameOver.Families.Application.Families.Models;

public sealed record FamilyModel(
    Guid Id,
    string Name,
    string TimeZone,
    IReadOnlyList<FamilyMemberModel> Members,
    IReadOnlyList<ChildProfileModel> Children
);
