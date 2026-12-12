using Ardalis.Specification;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Domain.Parents;

namespace GameOver.Identity.Application.Parents.Specifications;

public sealed class ParentByProviderAccount : Specification<Parent>
{
    public ParentByProviderAccount(ProviderAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        Query.ByProviderAccount(account);
    }
}
