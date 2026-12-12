using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Application.IdentityProvider;
using Mediator;

namespace GameOver.Identity.Application.Parents.IdentifyParent;

public sealed record IdentifyParentQuery(
    ProviderAccount Account,
    string AccessToken,
    DateTimeOffset CacheUntil,
    TokenEmail TokenEmail
) : IQuery<IdentifyParentResult>
{
    public override string ToString() => nameof(IdentifyParentQuery);
}

// Verified is null when the token has no Boolean email_verified claim.
public sealed record TokenEmail(string? Email, bool? Verified)
{
    public override string ToString() => nameof(TokenEmail);
}

public sealed record ParentIdentity(Guid? ParentId, bool EmailVerified, string? VerifiedEmail)
{
    public override string ToString() => $"{nameof(ParentIdentity)} {ParentId}";
}

public sealed record SubjectMismatchError : IError;

public union IdentifyParentResult(ParentIdentity, SubjectMismatchError);
