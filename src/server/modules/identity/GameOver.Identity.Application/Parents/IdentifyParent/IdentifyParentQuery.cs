using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Application.IdentityProvider;
using Mediator;

namespace GameOver.Identity.Application.Parents.IdentifyParent;

public sealed record IdentifyParentQuery(
    ProviderAccount Account,
    string AccessToken,
    DateTimeOffset CacheUntil,
    TokenProfile Token
) : IQuery<IdentifyParentResult>
{
    public override string ToString() => nameof(IdentifyParentQuery);
}

// Verified is null when the token has no Boolean email_verified claim; GivenName is null when the token has no string
// given_name claim.
public sealed record TokenProfile(string? Email, bool? Verified, string? GivenName)
{
    public override string ToString() => nameof(TokenProfile);
}

public sealed record ParentIdentity(Guid? ParentId, bool EmailVerified, string? VerifiedEmail, string? GivenName)
{
    public override string ToString() => $"{nameof(ParentIdentity)} {ParentId}";
}

public sealed record SubjectMismatchError : IError;

public union IdentifyParentResult(ParentIdentity, SubjectMismatchError);
