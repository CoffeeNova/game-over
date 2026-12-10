using GameOver.Identity.Application.Parents;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal sealed class ZitadelKeyValidator : IValidateOptions<IdentityProviderOptions>
{
    public ValidateOptionsResult Validate(string? name, IdentityProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var key = options.Management.ServiceAccountKey;
        if (key is null || ZitadelServiceAccountKey.Parse(key) is ZitadelServiceAccountKey)
            return ValidateOptionsResult.Success;
        return ValidateOptionsResult.Fail("IdentityProvider:Management:ServiceAccountKey is invalid.");
    }
}
