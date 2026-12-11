namespace GameOver.Identity.Application.Parents.IdentifyParent;

public interface IUserInfoClient
{
    Task<UserInfo> GetUserInfo(string accessToken, DateTimeOffset cacheUntil, CancellationToken cancellationToken);
}

public sealed record UserInfo(string Subject, string? Email, bool? EmailVerified)
{
    public override string ToString() => nameof(UserInfo);
}
