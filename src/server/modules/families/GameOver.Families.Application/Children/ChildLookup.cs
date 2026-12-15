using System.Diagnostics.CodeAnalysis;
using GameOver.Families.Domain.Children;

namespace GameOver.Families.Application.Children;

internal static class ChildLookup
{
    public static bool MatchesRouteFamily([NotNullWhen(true)] ChildProfile? child, Guid familyId) =>
        child is not null && child.FamilyId == familyId;
}
