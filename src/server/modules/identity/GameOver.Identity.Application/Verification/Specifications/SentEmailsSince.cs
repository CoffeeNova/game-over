using Ardalis.Specification;
using GameOver.Identity.Domain.Verification;

namespace GameOver.Identity.Application.Verification.Specifications;

// Emails sent after the given time; one sent exactly at it is outside the window.
public sealed class SentEmailsSince : Specification<SentEmail>
{
    public SentEmailsSince(DateTimeOffset since)
    {
        Query.Where(sent => sent.SentAt > since);
    }

    public SentEmailsSince(DateTimeOffset since, Guid userId)
    {
        Query.Where(sent => sent.SentAt > since && sent.UserId == userId);
    }
}
