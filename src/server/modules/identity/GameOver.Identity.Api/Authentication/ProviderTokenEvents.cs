using GameOver.Identity.Application.IdentityProvider;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;

namespace GameOver.Identity.Api.Authentication;

internal abstract class ProviderTokenEvents : JwtBearerEvents
{
    private const string BearerPrefix = "Bearer ";

    private readonly IProviderAvailability _availability;

    protected ProviderTokenEvents(IProviderAvailability availability)
    {
        _availability = availability;
    }

    // Without the provider's metadata the validator has no issuer or keys and would reject a valid token as invalid
    // (401). An unavailable provider is an infrastructure failure, so loading the metadata here throws (500).
    public override async Task MessageReceived(MessageReceivedContext context)
    {
        if (HasBearerToken(context.Request))
            await _availability.Require(context.HttpContext.RequestAborted);
    }

    private static bool HasBearerToken(HttpRequest request) =>
        request.Headers.Authorization.ToString().StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase);
}
