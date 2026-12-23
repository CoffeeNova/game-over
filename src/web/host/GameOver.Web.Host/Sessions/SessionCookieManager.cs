using Microsoft.AspNetCore.Authentication.Cookies;

namespace GameOver.Web.Host.Sessions;

// The cookie handler writes a renewed cookie when the answer starts. By then the parent can have signed out in another
// tab, and the late cookie would bring the ended session back or replace the cookie of the next parent.
internal sealed class SessionCookieManager : ICookieManager
{
    private readonly ChunkingCookieManager _cookies = new();
    private readonly ISessionTokens _tokens;

    public SessionCookieManager(ISessionTokens tokens)
    {
        _tokens = tokens;
    }

    public string? GetRequestCookie(HttpContext context, string key) => _cookies.GetRequestCookie(context, key);

    public void AppendResponseCookie(HttpContext context, string key, string? value, CookieOptions options)
    {
        if (context.Features.Get<RenewedSession>() is { } renewed && _tokens.IsEnded(renewed.Id))
            return;

        _cookies.AppendResponseCookie(context, key, value, options);
    }

    public void DeleteCookie(HttpContext context, string key, CookieOptions options) =>
        _cookies.DeleteCookie(context, key, options);
}
