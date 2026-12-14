using GameOver.Identity.Contracts.Parents;

namespace GameOver.Families.Application;

// The Api layer names another module's policy through these constants, never through that module's Contracts.
public static class FamilyPolicies
{
    public const string ParentAccount = ParentPolicies.ParentAccount;
    public const string VerifiedParent = ParentPolicies.VerifiedParent;
}
