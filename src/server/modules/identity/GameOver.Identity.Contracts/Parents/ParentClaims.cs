namespace GameOver.Identity.Contracts.Parents;

public static class ParentClaims
{
    public const string IdentityType = "GameOver.Parent";
    public const string ParentId = "gameover_parent_id";
    public const string EmailVerified = "gameover_email_verified";
    public const string VerifiedEmail = "gameover_verified_email";
    public const string GivenName = "gameover_given_name";

    public static IReadOnlySet<string> All { get; } =
        new HashSet<string>([ParentId, EmailVerified, VerifiedEmail, GivenName], StringComparer.OrdinalIgnoreCase);
}

public static class ParentPolicies
{
    // Authentication scheme that validates parent access tokens.
    public const string Scheme = "ParentBearer";

    // A valid parent token, with or without a parent account.
    public const string ParentToken = "ParentToken";

    // A valid parent token whose account already exists.
    public const string ParentAccount = "ParentAccount";

    // A valid parent token whose account exists and whose email is verified.
    public const string VerifiedParent = "VerifiedParent";
}
