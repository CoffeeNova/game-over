using GameOver.BuildingBlocks.Application.Persistence;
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
        if (IsComplete(query.TokenEmail))
            return Identity(parentId, query.TokenEmail.Email, query.TokenEmail.Verified ?? false);

        var info = await _userInfo.GetUserInfo(query.AccessToken, query.CacheUntil, cancellationToken);
        return string.Equals(info.Subject, query.Account.Subject, StringComparison.Ordinal)
            ? Identity(parentId, info.Email, info.EmailVerified ?? false)
            : new SubjectMismatchError();
    }

    // The token answers alone when it says the email is not verified, or names the verified email.
    private static bool IsComplete(TokenEmail token) =>
        token.Verified == false || (token.Verified == true && !string.IsNullOrEmpty(token.Email));

    private static ParentIdentity Identity(Guid? parentId, string? email, bool verified) =>
        new(parentId, verified, verified && !string.IsNullOrEmpty(email) ? email : null);
}
