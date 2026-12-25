using GameOver.Web.Host.Configuration;
using GameOver.Web.Host.Provider;
using GameOver.Web.Host.Sessions;
using Microsoft.AspNetCore.Authentication;

namespace GameOver.Web.Host.SignIn;

internal static class SignOutEndpoint
{
    public static async Task SignOut(
        HttpContext context,
        ISessionTokenStore sessionTokenStore,
        IProviderTokenClient tokenClient,
        IProviderDiscovery discovery
    )
    {
        if (await ReadSession(context) is not { } session)
        {
            context.Response.Redirect(PanelPages.Root);
            return;
        }

        // The session ends first, so no parallel request can renew the token that is revoked next.
        var newest = await sessionTokenStore.End(session);
        await tokenClient.Revoke(newest.RefreshToken);
        await context.SignOutAsync(PanelSchemes.Cookie);
        await EndProviderSession(context, discovery, newest.IdToken);
    }

    private static async Task<PanelSession?> ReadSession(HttpContext context)
    {
        var result = await context.AuthenticateAsync(PanelSchemes.Cookie);
        return result.Ticket is { } ticket ? PanelSession.Read(ticket.Principal, ticket.Properties) : null;
    }

    private static async Task EndProviderSession(HttpContext context, IProviderDiscovery discovery, string idToken)
    {
        if (!await discovery.IsAvailable(context.RequestAborted))
        {
            context.Response.Redirect(PanelPages.SignOutIncomplete);
            return;
        }

        var properties = new AuthenticationProperties { RedirectUri = PanelPages.Root };
        properties.SetParameter(SignInEvents.IdTokenHintParameter, idToken);
        await context.SignOutAsync(PanelSchemes.OpenIdConnect, properties);
    }
}
