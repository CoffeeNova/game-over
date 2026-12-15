using GameOver.Families.Application.Children.Models;
using GameOver.Families.Application.Families.Models;
using GameOver.Families.Domain.Families;
using GameOver.Identity.Contracts.Parents;

namespace GameOver.Families.Application.Families;

// Joins the family with the profiles of its members, which another module owns; Mapperly cannot express the join.
internal static class FamilyMapper
{
    public static FamilyModel ToModel(
        Family family,
        IReadOnlyList<ParentProfileModel> profiles,
        IReadOnlyList<ChildProfileModel> children
    ) =>
        new(
            family.Id,
            family.Name,
            family.TimeZone,
            [.. family.Members.Select(member => ToModel(member, profiles))],
            children
        );

    private static FamilyMemberModel ToModel(FamilyMember member, IReadOnlyList<ParentProfileModel> profiles)
    {
        var profile = profiles.FirstOrDefault(candidate => candidate.ParentId == member.ParentId);
        return new FamilyMemberModel(member.ParentId, member.Role, profile?.Login, profile?.VerifiedEmail);
    }
}
