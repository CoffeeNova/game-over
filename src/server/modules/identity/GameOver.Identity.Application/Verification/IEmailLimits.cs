namespace GameOver.Identity.Application.Verification;

public interface IEmailLimits
{
    // userId is null for an email address that has no account yet.
    Task<bool> Allows(Guid? userId, DateTimeOffset now, CancellationToken cancellationToken);
}
