namespace GameOver.Identity.Contracts.Parents;

public static class ParentClaims
{
    public const string ParentId = "gameover_parent_id";
    public const string EmailVerified = "gameover_email_verified";
    public const string VerifiedEmail = "gameover_verified_email";

    public static IReadOnlySet<string> All { get; } =
        new HashSet<string>([ParentId, EmailVerified, VerifiedEmail], StringComparer.OrdinalIgnoreCase);
}

public static class ParentPolicies
{
    public const string Parent = "Parent";
    public const string ParentToken = "ParentToken";
}
