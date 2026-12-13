using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using GameOver.Identity.Api.Authentication;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Application.Parents.IdentifyParent;
using GameOver.Identity.Contracts.Parents;
using Mediator;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace GameOver.Identity.Api.Parents;

internal sealed class ParentTokenEvents : ProviderTokenEvents
{
    private const string InvalidToken = "Invalid parent token.";

    private readonly IMediator _mediator;
    private readonly IOptions<IdentityProviderOptions> _options;

    public ParentTokenEvents(
        IMediator mediator,
        IOptions<IdentityProviderOptions> options,
        IProviderAvailability availability
    )
        : base(availability)
    {
        _mediator = mediator;
        _options = options;
    }

    public override async Task TokenValidated(TokenValidatedContext context)
    {
        var principal = context.Principal ?? throw new InvalidOperationException("Validated principal is missing.");
        if (!IsParentToken(principal, out var account))
        {
            context.Fail(InvalidToken);
            return;
        }

        principal.RemoveInternalClaims();
        var query = new IdentifyParentQuery(
            account,
            EncodedToken(context),
            CacheUntil(context),
            ReadTokenProfile(principal)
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
            && !principal.HasForbiddenMarkers();
    }

    private static string EncodedToken(TokenValidatedContext context) =>
        context.SecurityToken is JsonWebToken token
            ? token.EncodedToken
            : throw new InvalidOperationException("Validated token is not a JWT.");

    private static DateTimeOffset CacheUntil(TokenValidatedContext context) =>
        new DateTimeOffset(context.SecurityToken.ValidTo, TimeSpan.Zero).Add(
            context.Options.TokenValidationParameters.ClockSkew
        );

    private static TokenProfile ReadTokenProfile(ClaimsPrincipal principal)
    {
        var claim = principal.FindFirst(TokenClaims.EmailVerified);
        bool? verified =
            claim?.ValueType == ClaimValueTypes.Boolean && bool.TryParse(claim.Value, out var value) ? value : null;
        return new TokenProfile(principal.FindFirst(TokenClaims.Email)?.Value, verified, ReadGivenName(principal));
    }

    // A JSON array becomes several claims; only a single string value counts, the same as for the userinfo answer.
    private static string? ReadGivenName(ClaimsPrincipal principal) =>
        principal.FindAll(TokenClaims.GivenName).ToList() is [{ ValueType: ClaimValueTypes.String } claim]
            ? claim.Value
            : null;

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
        var identity = new ClaimsIdentity(ParentClaims.IdentityType);
        identity.AddClaim(new Claim(ParentClaims.EmailVerified, parent.EmailVerified ? "true" : "false"));
        if (parent.ParentId is { } id)
            identity.AddClaim(new Claim(ParentClaims.ParentId, id.ToString()));
        if (parent.VerifiedEmail is { } email)
            identity.AddClaim(new Claim(ParentClaims.VerifiedEmail, email));
        if (parent.GivenName is { } givenName)
            identity.AddClaim(new Claim(ParentClaims.GivenName, givenName));
        return identity;
    }
}
