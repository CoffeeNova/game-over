using Ardalis.Specification;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Domain.Parents;

namespace GameOver.Identity.Application.Parents.Specifications;

public sealed class ParentIdByProviderAccount : Specification<Parent, Guid?>
{
    public ParentIdByProviderAccount(ProviderAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        Query.ByProviderAccount(account);
        Query.Select(parent => parent.Id);
    }
}
