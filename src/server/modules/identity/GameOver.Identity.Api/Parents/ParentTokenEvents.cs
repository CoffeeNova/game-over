using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Application.Parents.IdentifyParent;
using GameOver.Identity.Contracts.Parents;
using Mediator;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace GameOver.Identity.Api.Parents;

internal sealed class ParentTokenEvents : JwtBearerEvents
{
    private const string InvalidToken = "Invalid parent token.";
    private const string BearerPrefix = "Bearer ";

    private readonly IMediator _mediator;
    private readonly IOptions<IdentityProviderOptions> _options;
    private readonly IProviderAvailability _availability;

    public ParentTokenEvents(
        IMediator mediator,
        IOptions<IdentityProviderOptions> options,
        IProviderAvailability availability
    )
    {
        _mediator = mediator;
        _options = options;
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

    public override async Task TokenValidated(TokenValidatedContext context)
    {
        var principal = context.Principal ?? throw new InvalidOperationException("Validated principal is missing.");
        if (!IsParentToken(principal, out var account))
        {
            context.Fail(InvalidToken);
            return;
        }

        RemoveInternalClaims(principal);
        var query = new IdentifyParentQuery(
            account,
            EncodedToken(context),
            CacheUntil(context),
            ReadTokenEmail(principal)
        );
        var result = await _mediator.Send(query, context.HttpContext.RequestAborted);
        ApplyResult(context, principal, result);
    }

    private bool IsParentToken(ClaimsPrincipal principal, [NotNullWhen(true)] out ProviderAccount? account)
    {
        account = principal.ToProviderAccount();
        var client = principal.FindFirst(TokenClaims.AuthorizedParty)?.Value
            ?? principal.FindFirst(TokenClaims.ClientId)?.Value;
        return account is not null
            && string.Equals(client, _options.Value.ParentClientId, StringComparison.Ordinal)
            && !TokenClaims.IdTokenOnly.Any(type => principal.FindFirst(type) is not null);
    }

    private static string EncodedToken(TokenValidatedContext context) =>
        context.SecurityToken is JsonWebToken token
            ? token.EncodedToken
            : throw new InvalidOperationException("Validated token is not a JWT.");

    private static DateTimeOffset CacheUntil(TokenValidatedContext context) =>
        new DateTimeOffset(context.SecurityToken.ValidTo, TimeSpan.Zero).Add(
            context.Options.TokenValidationParameters.ClockSkew
        );

    private static TokenEmail ReadTokenEmail(ClaimsPrincipal principal)
    {
        var claim = principal.FindFirst(TokenClaims.EmailVerified);
        bool? verified =
            claim?.ValueType == ClaimValueTypes.Boolean && bool.TryParse(claim.Value, out var value) ? value : null;
        return new TokenEmail(principal.FindFirst(TokenClaims.Email)?.Value, verified);
    }

    private static void RemoveInternalClaims(ClaimsPrincipal principal)
    {
        foreach (var identity in principal.Identities)
        {
            var claims = identity.Claims.Where(claim => IsInternal(claim.Type)).ToArray();
            foreach (var claim in claims)
                identity.RemoveClaim(claim);
        }
    }

    // A token must not bring its own copy of a claim the API sets after validation.
    private static bool IsInternal(string type) => ParentClaims.All.Contains(type);

    private static void ApplyResult(
        TokenValidatedContext context,
        ClaimsPrincipal principal,
        IdentifyParentResult result
    )
    {
        var identity = result switch
        {
            ParentIdentity parent => ToIdentity(parent),
            SubjectMismatchError => null,
            null => throw new UnreachableException(),
        };
        if (identity is null)
        {
            context.Fail(InvalidToken);
            return;
        }

        principal.AddIdentity(identity);
    }

    private static ClaimsIdentity ToIdentity(ParentIdentity parent)
    {
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(ParentClaims.EmailVerified, parent.EmailVerified ? "true" : "false"));
        if (parent.ParentId is { } id)
            identity.AddClaim(new Claim(ParentClaims.ParentId, id.ToString()));
        if (parent.VerifiedEmail is { } email)
            identity.AddClaim(new Claim(ParentClaims.VerifiedEmail, email));
        return identity;
    }
}
