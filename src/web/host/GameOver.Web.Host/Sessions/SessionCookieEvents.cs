using System.Diagnostics;
using GameOver.Web.Host.ErrorHandling;
using GameOver.Web.Host.Provider;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace GameOver.Web.Host.Sessions;

internal sealed class SessionCookieEvents : CookieAuthenticationEvents
{
    private readonly ISessionTokenStore _sessions;
    private readonly IProblemDetailsService _problemDetails;

    public SessionCookieEvents(ISessionTokenStore sessions, IProblemDetailsService problemDetails)
    {
        _sessions = sessions;
        _problemDetails = problemDetails;
    }

    // Never signs out: a failed renewal must not delete the cookie, because another request may have renewed it.
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        if (PanelSession.Read(context.Principal!, context.Properties) is not { } session)
        {
            context.RejectPrincipal();
            return;
        }

        if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<WithoutRenewalMetadata>() is not null)
            return;

        var result = await _sessions.GetCurrent(session, context.HttpContext.RequestAborted);
        Action apply = result switch
        {
            SessionTokens tokens => () => Use(context, session, tokens),
            SessionRefusedError => context.RejectPrincipal,
            ProviderUnavailableError => () => RejectAsUnavailable(context),
            null => throw new UnreachableException(),
        };
        apply();
    }

    // The panel decides when to start a sign-in, so a request without a session is never redirected.
    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        var unavailable = context.HttpContext.Features.Get<ProviderUnavailable>() is not null;
        var status = unavailable ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status401Unauthorized;
        return _problemDetails.WriteStatus(context.HttpContext, status);
    }

    private static void Use(CookieValidatePrincipalContext context, PanelSession session, SessionTokens tokens)
    {
        if (tokens == session.Tokens)
            return;

        context.Properties.Store(tokens);
        context.ShouldRenew = true;
        context.HttpContext.Features.Set(new RenewedSession(session.Id));
    }

    private static void RejectAsUnavailable(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        context.HttpContext.Features.Set(new ProviderUnavailable());
    }

    // Tells the later 401 answer that the session may still be good.
    private sealed record ProviderUnavailable;
}
