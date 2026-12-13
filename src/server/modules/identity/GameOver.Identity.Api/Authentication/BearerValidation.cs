using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Identity.Api.Authentication;

internal static class BearerValidation
{
    private static readonly string[] _algorithms =
    [
        SecurityAlgorithms.RsaSha256,
        SecurityAlgorithms.RsaSha384,
        SecurityAlgorithms.RsaSha512,
        SecurityAlgorithms.RsaSsaPssSha256,
        SecurityAlgorithms.RsaSsaPssSha384,
        SecurityAlgorithms.RsaSsaPssSha512,
        SecurityAlgorithms.EcdsaSha256,
        SecurityAlgorithms.EcdsaSha384,
        SecurityAlgorithms.EcdsaSha512,
    ];

    public static TokenValidationParameters Parameters(string audience) =>
        new()
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            ValidAlgorithms = _algorithms,
            ClockSkew = TimeSpan.FromMinutes(1),
        };

    public static void Configure(
        JwtBearerOptions options,
        IConfigurationManager<OpenIdConnectConfiguration> manager,
        string audience,
        Type eventsType
    )
    {
        options.ConfigurationManager = manager;
        options.MapInboundClaims = false;
        options.EventsType = eventsType;
        options.TokenValidationParameters = Parameters(audience);
    }
}
