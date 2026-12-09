using Ardalis.Specification;
using GameOver.Identity.Domain.Verification;

namespace GameOver.Identity.Application.Verification.Specifications;

public sealed class PendingRegistrationsOfUser : Specification<PendingRegistration>
{
    public PendingRegistrationsOfUser(Guid userId)
    {
        Query.Where(registration => registration.UserId == userId);
    }
}
