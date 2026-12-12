using GameOver.Identity.Application.IdentityProvider;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal sealed class ZitadelKeyValidator : IValidateOptions<IdentityProviderOptions>
{
    public ValidateOptionsResult Validate(string? name, IdentityProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var key = options.Management.ServiceAccountKey;
        // Empty counts as not set: the dev compose passes an empty value until the bootstrap wrote the key.
        if (string.IsNullOrEmpty(key) || ZitadelServiceAccountKey.Parse(key) is ZitadelServiceAccountKey)
            return ValidateOptionsResult.Success;
        return ValidateOptionsResult.Fail("IdentityProvider:Management:ServiceAccountKey is invalid.");
    }
}
