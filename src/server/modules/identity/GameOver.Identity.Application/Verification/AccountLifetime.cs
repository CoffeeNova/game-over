namespace GameOver.Identity.Application.Verification;

public static class AccountLifetime
{
    public static readonly TimeSpan Unverified = TimeSpan.FromDays(7);

    public static readonly TimeSpan SendLog = TimeSpan.FromDays(1);
}
