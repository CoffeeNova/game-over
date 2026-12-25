using System.Security.Claims;
using GameOver.Web.Host.Configuration;
using GameOver.Web.Host.Provider;
using GameOver.Web.Host.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace GameOver.Web.Host.SignIn;

internal sealed class SignInEvents : OpenIdConnectEvents
{
    private readonly ILogger<SignInEvents> _logger;

    // The sign-out passes the ID token under this name.
    public const string IdTokenHintParameter = OpenIdConnectParameterNames.IdTokenHint;

    // Where the OpenIdConnect handler puts the provider's error code.
    private const string ErrorCodeKey = "error";

    public SignInEvents(ILogger<SignInEvents> logger)
    {
        _logger = logger;
    }

    // Keeps only what the host needs, so no other account data ends up in the cookie.
    public override Task TicketReceived(TicketReceivedContext context)
    {
        if (context.Properties?.ReadTokens() is not { } tokens)
        {
            // The handler ignores Fail in this event.
            _logger.LogError("Sign-in failed: the identity provider did not return all tokens, or no refresh token.");
            ReturnToPanel(context);
            return Task.CompletedTask;
        }

        context.Principal = NewSession(context.Principal!);
        context.Properties = new AuthenticationProperties { IsPersistent = true };
        context.Properties.Store(tokens);
        return Task.CompletedTask;
    }

    public override Task RemoteFailure(RemoteFailureContext context)
    {
        var errorCode = context.Failure?.Data[ErrorCodeKey] as string;
        _logger.LogWarning(
            "Sign-in failed: {FailureKind}, provider error {ErrorCode}",
            KindOf(context.Failure, errorCode),
            errorCode is null ? null : ProviderErrorCode.ForLog(errorCode)
        );
        ReturnToPanel(context);
        return Task.CompletedTask;
    }

    // The handler takes the ID token from the cookie, which can be older than the newest one.
    public override Task RedirectToIdentityProviderForSignOut(RedirectContext context)
    {
        context.ProtocolMessage.IdTokenHint = context.Properties.GetParameter<string>(IdTokenHintParameter);
        return Task.CompletedTask;
    }

    private static ClaimsPrincipal NewSession(ClaimsPrincipal account)
    {
        List<Claim> claims =
        [
            new(SessionClaims.SessionId, Guid.NewGuid().ToString()),
            new(SessionClaims.Subject, account.FindFirstValue(SessionClaims.Subject)!),
        ];
        if (account.FindFirstValue(SessionClaims.GivenName) is { Length: > 0 } givenName)
            claims.Add(new(SessionClaims.GivenName, givenName));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, AuthenticationSchemes.OpenIdConnect));
    }

    // The exception text can hold the provider's error description, so only its kind is logged.
    private static SignInFailureKind KindOf(Exception? failure, string? errorCode) =>
        failure switch
        {
            _ when errorCode is not null => SignInFailureKind.RefusedByProvider,
            HttpRequestException or OperationCanceledException or OpenIdConnectProtocolException =>
                SignInFailureKind.ProviderUnavailable,
            _ => SignInFailureKind.InvalidAnswer,
        };

    private static void ReturnToPanel(HandleRequestContext<RemoteAuthenticationOptions> context)
    {
        context.Response.Redirect(PanelPages.SignInFailed);
        context.HandleResponse();
    }

    private enum SignInFailureKind
    {
        RefusedByProvider,
        ProviderUnavailable,
        InvalidAnswer,
    }
}
