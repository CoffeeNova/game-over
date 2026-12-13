using GameOver.BuildingBlocks.Application.Data;
using GameOver.Identity.Application.Parents.Specifications;
using GameOver.Identity.Domain.Parents;
using Mediator;

namespace GameOver.Identity.Application.Parents.IdentifyParent;

public sealed class IdentifyParentHandler : IQueryHandler<IdentifyParentQuery, IdentifyParentResult>
{
    private readonly IReadRepository<Parent> _parents;
    private readonly IUserInfoClient _userInfo;

    public IdentifyParentHandler(IReadRepository<Parent> parents, IUserInfoClient userInfo)
    {
        _parents = parents;
        _userInfo = userInfo;
    }

    public async ValueTask<IdentifyParentResult> Handle(IdentifyParentQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parentId = await _parents.FirstOrDefault(new ParentIdByProviderAccount(query.Account), cancellationToken);
        var token = query.Token;
        if (TokenAnswersAlone(token))
            return Identity(parentId, token.Email, token.Verified ?? false, token.GivenName);

        // The given name comes from this answer only because the email needs the call anyway: no call is made for the
        // name alone (ADR-0024).
        var info = await _userInfo.GetUserInfo(query.AccessToken, query.CacheUntil, cancellationToken);
        return string.Equals(info.Subject, query.Account.Subject, StringComparison.Ordinal)
            ? Identity(parentId, info.Email, info.EmailVerified ?? false, token.GivenName ?? info.GivenName)
            : new SubjectMismatchError();
    }

    private static bool TokenAnswersAlone(TokenProfile token) =>
        token.Verified == false || (token.Verified == true && !string.IsNullOrEmpty(token.Email));

    private static ParentIdentity Identity(Guid? parentId, string? email, bool verified, string? givenName) =>
        new(parentId, verified, verified && !string.IsNullOrEmpty(email) ? email : null, givenName);
}
