using Microsoft.Extensions.Hosting;

namespace GameOver.Identity.Infrastructure.IdentityProvider;

internal static class IdentityProviderEnvironment
{
    private const string TestingEnvironment = "Testing";

    extension(IHostEnvironment environment)
    {
        // Plain http to the provider is a local convenience only; every other environment needs https.
        public bool AllowsHttp() => environment.IsDevelopment() || environment.IsEnvironment(TestingEnvironment);
    }
}
