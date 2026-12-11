using GameOver.BuildingBlocks.Domain.Errors;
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

// The email claims of the access token. Verified is null when the token has no Boolean email_verified claim.
public sealed record TokenEmail(string? Email, bool? Verified)
{
    public override string ToString() => nameof(TokenEmail);
}

// VerifiedEmail is the email only when the provider marks it verified.
public sealed record ParentIdentity(Guid? ParentId, bool EmailVerified, string? VerifiedEmail)
{
    public override string ToString() => $"{nameof(ParentIdentity)} {ParentId}";
}

public sealed record SubjectMismatchError : IError;

public union IdentifyParentResult(ParentIdentity, SubjectMismatchError);
