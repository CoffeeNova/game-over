namespace GameOver.Identity.Application.IdentityProvider;

public interface IProviderAvailability
{
    // Throws when the provider's metadata cannot be loaded.
    Task Require(CancellationToken cancellationToken);
}
