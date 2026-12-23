using GameOver.Web.Host.ErrorHandling;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace GameOver.Web.Host.Sessions;

internal sealed class SessionCookieEvents : CookieAuthenticationEvents
{
    private readonly IProblemDetailsService _problemDetails;

    public SessionCookieEvents(IProblemDetailsService problemDetails)
    {
        _problemDetails = problemDetails;
    }

    // The panel decides when to start a sign-in, so a request without a session is never redirected.
    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context) =>
        _problemDetails.WriteStatus(context.HttpContext, StatusCodes.Status401Unauthorized);
}
