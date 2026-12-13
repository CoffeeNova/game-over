using System.ComponentModel;

namespace GameOver.Identity.Application.Parents.IdentifyParent;

public interface IUserInfoClient
{
    Task<UserInfo> GetUserInfo(string accessToken, DateTimeOffset cacheUntil, CancellationToken cancellationToken);
}

// Immutable, so the cache keeps the instance instead of serializing it.
[ImmutableObject(true)]
public sealed record UserInfo(string Subject, string? Email, bool? EmailVerified, string? GivenName)
{
    public override string ToString() => nameof(UserInfo);
}
