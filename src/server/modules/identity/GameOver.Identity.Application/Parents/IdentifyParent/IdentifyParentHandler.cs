using Mediator;

namespace GameOver.Identity.Application.Parents.IdentifyParent;

public sealed class IdentifyParentHandler : IQueryHandler<IdentifyParentQuery, IdentifyParentResult>
{
    private readonly IParentLogins _logins;
    private readonly IUserInfoClient _userInfo;

    public IdentifyParentHandler(IParentLogins logins, IUserInfoClient userInfo)
    {
        _logins = logins;
        _userInfo = userInfo;
    }

    public async ValueTask<IdentifyParentResult> Handle(IdentifyParentQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parentId = await _logins.FindParentId(query.Account, cancellationToken);
        if (query.EmailVerifiedClaim is { } verified)
            return new ParentIdentity(parentId, verified);

        var info = await _userInfo.GetUserInfo(query.AccessToken, query.CacheUntil, cancellationToken);
        return string.Equals(info.Subject, query.Account.Subject, StringComparison.Ordinal)
            ? new ParentIdentity(parentId, info.EmailVerified ?? false)
            : new SubjectMismatchError();
    }
}
