using GameOver.BuildingBlocks.Domain.Errors;
using Mediator;

namespace GameOver.Identity.Application.Parents.IdentifyParent;

public sealed record IdentifyParentQuery(
    ProviderAccount Account,
    string AccessToken,
    DateTimeOffset CacheUntil,
    bool? EmailVerifiedClaim
) : IQuery<IdentifyParentResult>
{
    public override string ToString() => nameof(IdentifyParentQuery);
}

public sealed record ParentIdentity(Guid? ParentId, bool EmailVerified);

public sealed record SubjectMismatchError : IError;

public union IdentifyParentResult(ParentIdentity, SubjectMismatchError);
