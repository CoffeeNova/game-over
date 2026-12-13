using Ardalis.Specification;
using GameOver.Identity.Domain.Devices;
using GameOver.Identity.Domain.Parents;

namespace GameOver.Identity.Application.IdentityProvider;

// Same columns as the unique index on issuer and subject.
internal static class ProviderAccountFilter
{
    extension(ISpecificationBuilder<Parent> query)
    {
        public ISpecificationBuilder<Parent> ByProviderAccount(ProviderAccount account) =>
            query.Where(parent => parent.Issuer == account.Issuer && parent.Subject == account.Subject);
    }

    extension(ISpecificationBuilder<DeviceIdentity> query)
    {
        public ISpecificationBuilder<DeviceIdentity> ByProviderAccount(ProviderAccount account) =>
            query.Where(device => device.Issuer == account.Issuer && device.Subject == account.Subject);
    }
}
