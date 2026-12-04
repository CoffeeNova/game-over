using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using OpenIddict.Validation.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace OpenIddictSpike.Server;

/// <summary>
/// Passthrough endpoints: OpenIddict validates every protocol request first, then hands it to these handlers, which
/// only decide who the subject is.
/// </summary>
public static class ConnectEndpoints
{
    private const string Server = OpenIddictServerAspNetCoreDefaults.AuthenticationScheme;

    extension(IEndpointRouteBuilder app)
    {
        public void MapConnectEndpoints()
        {
            app.MapMethods("/connect/authorize", [HttpMethods.Get, HttpMethods.Post], Authorize).DisableAntiforgery();
            app.MapPost("/connect/token", Token).DisableAntiforgery();
            app.MapGet("/connect/verify", ShowVerification);
            app.MapPost("/connect/verify", Verify).DisableAntiforgery();
            app.MapGet("/connect/verify/done", () =>
                HtmlPages.Message("Device paired", "The device is now part of your family. You can close this page.")
            );
            // Cast to Delegate: a handler with only an HttpContext parameter would bind as a RequestDelegate (ASP0016).
            app.MapMethods("/connect/endsession", [HttpMethods.Get, HttpMethods.Post], (Delegate)EndSession)
                .DisableAntiforgery();
            app.MapMethods("/connect/userinfo", [HttpMethods.Get, HttpMethods.Post], (Delegate)UserInfo)
                .DisableAntiforgery();

            app.MapGet("/api/me", Me)
                .RequireAuthorization(policy =>
                    policy
                        .AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
                        .RequireAuthenticatedUser()
                );
        }
    }

    private static async Task<IResult> Authorize(HttpContext context, UserManager<IdentityUser> users)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenIddict request cannot be retrieved.");

        var cookie = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var user = cookie.Succeeded ? await users.GetUserAsync(cookie.Principal) : null;
        // Silent sign-in (hidden iframe with prompt=none) must get an error back, never the login page.
        if (user is null && request.HasPromptValue(PromptValues.None))
            return Forbid(Errors.LoginRequired, "The user is not signed in.");

        if (user is null)
        {
            var parameters = context.Request.HasFormContentType
                ? [.. context.Request.Form]
                : context.Request.Query.ToList();
            var properties = new AuthenticationProperties
            {
                RedirectUri = context.Request.PathBase + context.Request.Path + QueryString.Create(parameters),
            };
            return Results.Challenge(properties, [IdentityConstants.ApplicationScheme]);
        }

        var identity = ParentIdentity(user);
        identity.SetScopes(request.GetScopes());
        return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: Server);
    }

    private static async Task<IResult> Token(HttpContext context, UserManager<IdentityUser> users)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenIddict request cannot be retrieved.");
        var supported =
            request.IsAuthorizationCodeGrantType()
            || request.IsRefreshTokenGrantType()
            || request.IsDeviceCodeGrantType();
        if (!supported)
            throw new InvalidOperationException("The grant type is not supported.");

        // The principal stored in the code, device code, or refresh token.
        var result = await context.AuthenticateAsync(Server);
        var principal = result.Principal
            ?? throw new InvalidOperationException("The token principal cannot be retrieved.");

        if (principal.GetClaim(SpikeClients.KindClaim) == "device")
            return Results.SignIn(principal, authenticationScheme: Server);

        // Parent tokens: refuse when the account is gone or locked; refresh the claims from the user store.
        var user = await users.FindByIdAsync(principal.GetClaim(Claims.Subject) ?? "");
        if (user is null || await users.IsLockedOutAsync(user))
            return Forbid(Errors.InvalidGrant, "The account is no longer allowed to sign in.");

        var identity = ParentIdentity(user);
        identity.SetScopes(principal.GetScopes());
        return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: Server);
    }

    private static async Task<IResult> ShowVerification(HttpContext context, IAntiforgery antiforgery)
    {
        var cookie = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (!cookie.Succeeded)
            return ChallengeParent(context);

        var userCode = context.Request.Query["user_code"].ToString();
        return HtmlPages.Verify(antiforgery.GetAndStoreTokens(context), userCode, error: null);
    }

    private static async Task<IResult> Verify(
        HttpContext context,
        IAntiforgery antiforgery,
        UserManager<IdentityUser> users,
        IOpenIddictAuthorizationManager authorizations
    )
    {
        await antiforgery.ValidateRequestAsync(context);
        var cookie = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var parent = cookie.Succeeded ? await users.GetUserAsync(cookie.Principal) : null;
        if (parent is null)
            return ChallengeParent(context);

        // OpenIddict resolves the user_code form field to the pending device authorization. For an unknown or
        // expired code it still returns a principal, only without claims, so check the client_id claim.
        var code = await context.AuthenticateAsync(Server);
        if (code.Principal is not { } pending || string.IsNullOrEmpty(pending.GetClaim(Claims.ClientId)))
        {
            return HtmlPages.Verify(
                antiforgery.GetAndStoreTokens(context),
                userCode: "",
                error: "The code is invalid or expired."
            );
        }

        // The device gets its own subject, scoped to the family; the parent is only recorded as the approver.
        var identity = new ClaimsIdentity(
            TokenValidationParameters.DefaultAuthenticationType,
            Claims.Name,
            Claims.Role
        );
        identity
            .SetClaim(Claims.Subject, Guid.CreateVersion7().ToString())
            .SetClaim(SpikeClients.KindClaim, "device")
            .SetClaim(SpikeClients.FamilyClaim, SpikeClients.SeededFamilyId.ToString())
            .SetClaim(SpikeClients.PairedByClaim, parent.Id);
        identity.SetScopes(pending.GetScopes());
        identity.SetDestinations(static _ => [Destinations.AccessToken]);

        // OpenIddict creates the device's ad-hoc authorization at the device request, before anybody is known, so it
        // has no subject, and an authorization ID set here is ignored: all tokens stay linked to the ad-hoc one.
        // Writing the device ID into it lets removing a device find and revoke it (E04-F04).
        var authorization = await authorizations.FindByIdAsync(pending.GetAuthorizationId()!, context.RequestAborted)
            ?? throw new InvalidOperationException("The device code has no authorization.");
        var descriptor = new OpenIddictAuthorizationDescriptor();
        await authorizations.PopulateAsync(descriptor, authorization, context.RequestAborted);
        descriptor.Subject = identity.GetClaim(Claims.Subject);
        await authorizations.UpdateAsync(authorization, descriptor, context.RequestAborted);

        var properties = new AuthenticationProperties { RedirectUri = "/connect/verify/done" };
        return Results.SignIn(new ClaimsPrincipal(identity), properties, Server);
    }

    private static async Task<IResult> EndSession(HttpContext context)
    {
        await context.SignOutAsync(IdentityConstants.ApplicationScheme);
        return Results.SignOut(new AuthenticationProperties { RedirectUri = "/" }, [Server]);
    }

    private static async Task<IResult> UserInfo(HttpContext context)
    {
        var result = await context.AuthenticateAsync(Server);
        if (result.Principal is not { } principal)
            return Results.Challenge(authenticationSchemes: [Server]);

        return Results.Ok(
            new Dictionary<string, string?>
            {
                [Claims.Subject] = principal.GetClaim(Claims.Subject),
                [Claims.Name] = principal.GetClaim(Claims.Name),
                [Claims.Email] = principal.GetClaim(Claims.Email),
                [SpikeClients.FamilyClaim] = principal.GetClaim(SpikeClients.FamilyClaim),
            }
        );
    }

    private static IResult Me(ClaimsPrincipal user) =>
        Results.Ok(
            new MeResponse(
                user.GetClaim(Claims.Subject),
                user.GetClaim(SpikeClients.KindClaim),
                user.GetClaim(SpikeClients.FamilyClaim),
                user.GetClaim(Claims.ClientId),
                [.. user.GetScopes()]
            )
        );

    private static ClaimsIdentity ParentIdentity(IdentityUser user)
    {
        var identity = new ClaimsIdentity(
            TokenValidationParameters.DefaultAuthenticationType,
            Claims.Name,
            Claims.Role
        );
        identity
            .SetClaim(Claims.Subject, user.Id)
            .SetClaim(Claims.Name, user.UserName)
            .SetClaim(Claims.Email, user.Email)
            .SetClaim(SpikeClients.KindClaim, "parent")
            .SetClaim(SpikeClients.FamilyClaim, SpikeClients.SeededFamilyId.ToString());
        identity.SetDestinations(static _ => [Destinations.AccessToken, Destinations.IdentityToken]);
        return identity;
    }

    private static IResult ChallengeParent(HttpContext context) =>
        Results.Challenge(
            new AuthenticationProperties { RedirectUri = context.Request.Path + context.Request.QueryString },
            [IdentityConstants.ApplicationScheme]
        );

    private static IResult Forbid(string error, string description) =>
        Results.Forbid(
            new AuthenticationProperties(
                new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
                    [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description,
                }
            ),
            [Server]
        );
}

public sealed record MeResponse(string? Subject, string? Kind, string? FamilyId, string? ClientId, string[] Scopes);
