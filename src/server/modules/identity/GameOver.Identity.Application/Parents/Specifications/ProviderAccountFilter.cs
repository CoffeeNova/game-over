using Ardalis.Specification;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Domain.Parents;

namespace GameOver.Identity.Application.Parents.Specifications;

// Same columns as the unique index on issuer and subject.
internal static class ProviderAccountFilter
{
    extension(ISpecificationBuilder<Parent> query)
    {
        public ISpecificationBuilder<Parent> ByProviderAccount(ProviderAccount account) =>
            query.Where(parent => parent.Issuer == account.Issuer && parent.Subject == account.Subject);
    }
}
