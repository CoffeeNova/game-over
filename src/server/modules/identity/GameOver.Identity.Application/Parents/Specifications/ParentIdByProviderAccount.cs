using Ardalis.Specification;
using GameOver.Identity.Domain.Parents;

namespace GameOver.Identity.Application.Parents.Specifications;

public sealed class ParentIdByProviderAccount : Specification<Parent, Guid?>
{
    public ParentIdByProviderAccount(ProviderAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        Query.Where(parent => parent.Issuer == account.Issuer && parent.Subject == account.Subject);
        Query.Select(parent => parent.Id);
    }
}
