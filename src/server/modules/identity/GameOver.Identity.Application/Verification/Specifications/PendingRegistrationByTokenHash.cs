using Ardalis.Specification;
using GameOver.Identity.Domain.Verification;

namespace GameOver.Identity.Application.Verification.Specifications;

public sealed class PendingRegistrationByTokenHash : Specification<PendingRegistration>
{
    public PendingRegistrationByTokenHash(string tokenHash)
    {
        Query.Where(registration => registration.TokenHash == tokenHash);
    }
}
