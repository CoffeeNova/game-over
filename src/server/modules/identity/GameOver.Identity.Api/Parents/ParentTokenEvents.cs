using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Claims;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Application.Parents.IdentifyParent;
using GameOver.Identity.Contracts.Parents;
using Mediator;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Api.Parents;

internal sealed class ParentTokenEvents : JwtBearerEvents
{
    private const string AuthorizedParty = "azp";
    private const string ClientId = "client_id";
    private const string Subject = "sub";
    private const string EmailVerified = "email_verified";

    private readonly IMediator _mediator;
    private readonly IOptions<IdentityProviderOptions> _options;

    public ParentTokenEvents(IMediator mediator, IOptions<IdentityProviderOptions> options)
    {
        _mediator = mediator;
        _options = options;
    }

    public override async Task TokenValidated(TokenValidatedContext context)
    {
        var principal = context.Principal ?? throw new InvalidOperationException("Validated principal is missing.");
        var client = principal.FindFirst(AuthorizedParty)?.Value ?? principal.FindFirst(ClientId)?.Value;
        var subject = principal.FindFirst(Subject)?.Value;
        if (
            !string.Equals(client, _options.Value.ParentClientId, StringComparison.Ordinal)
            || string.IsNullOrEmpty(subject)
        )
        {
            context.Fail("Invalid parent token.");
            return;
        }

        RemoveInternalClaims(principal);
        var account = new ProviderAccount(context.SecurityToken.Issuer, subject);
        var expiry = new DateTimeOffset(context.SecurityToken.ValidTo, TimeSpan.Zero);
        var cacheUntil = expiry.Add(context.Options.TokenValidationParameters.ClockSkew);
        var accessToken = AuthenticationHeaderValue.Parse(context.Request.Headers.Authorization.ToString()).Parameter
            ?? throw new InvalidOperationException("Bearer token is missing.");
        var query = new IdentifyParentQuery(account, accessToken, cacheUntil, ReadVerifiedClaim(principal));
        var result = await _mediator.Send(query, context.HttpContext.RequestAborted);
        ApplyResult(context, principal, result);
    }

    private static bool? ReadVerifiedClaim(ClaimsPrincipal principal)
    {
        var claim = principal.FindFirst(EmailVerified);
        return claim?.ValueType == ClaimValueTypes.Boolean && bool.TryParse(claim.Value, out var verified)
            ? verified
            : null;
    }

    private static void RemoveInternalClaims(ClaimsPrincipal principal)
    {
        foreach (var identity in principal.Identities)
        {
            var claims = identity
                .Claims.Where(claim =>
                    string.Equals(claim.Type, ParentClaims.ParentId, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(claim.Type, ParentClaims.EmailVerified, StringComparison.OrdinalIgnoreCase)
                )
                .ToArray();
            foreach (var claim in claims)
                identity.RemoveClaim(claim);
        }
    }

    private static void ApplyResult(
        TokenValidatedContext context,
        ClaimsPrincipal principal,
        IdentifyParentResult result
    )
    {
        if (result is SubjectMismatchError)
        {
            context.Fail("Invalid parent token.");
            return;
        }

        var parent = result.Value as ParentIdentity ?? throw new UnreachableException();
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(ParentClaims.EmailVerified, parent.EmailVerified ? "true" : "false"));
        if (parent.ParentId is { } id)
            identity.AddClaim(new Claim(ParentClaims.ParentId, id.ToString()));
        principal.AddIdentity(identity);
    }
}
