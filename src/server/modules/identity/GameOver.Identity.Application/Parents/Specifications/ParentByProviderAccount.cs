using Ardalis.Specification;
using GameOver.Identity.Domain.Parents;

namespace GameOver.Identity.Application.Parents.Specifications;

public sealed class ParentByProviderAccount : Specification<Parent>
{
    public ParentByProviderAccount(ProviderAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        Query.Where(parent => parent.Issuer == account.Issuer && parent.Subject == account.Subject);
    }
}
