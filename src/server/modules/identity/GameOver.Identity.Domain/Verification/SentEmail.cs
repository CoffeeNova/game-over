using GameOver.BuildingBlocks.Domain;

namespace GameOver.Identity.Domain.Verification;

public sealed class SentEmail : AggregateRoot
{
    private SentEmail() { }

    public Guid UserId { get; private set; }

    public SentEmailKind Kind { get; private set; }

    public DateTimeOffset SentAt { get; private set; }

    public static SentEmail Verification(
        Guid userId,
        string email,
        string locale,
        VerificationToken token,
        DateTimeOffset now
    )
    {
        var sent = new SentEmail
        {
            UserId = userId,
            Kind = SentEmailKind.Verification,
            SentAt = now,
        };
        sent.RaiseDomainEvent(new VerificationEmailRequested(email, locale, token.Value));
        return sent;
    }

    public static SentEmail AccountExists(Guid userId, string email, string locale, DateTimeOffset now)
    {
        var sent = new SentEmail
        {
            UserId = userId,
            Kind = SentEmailKind.AccountExists,
            SentAt = now,
        };
        sent.RaiseDomainEvent(new AccountExistsNoticeRequested(email, locale));
        return sent;
    }
}
