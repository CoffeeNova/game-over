using System.Security.Claims;
using GameOver.Web.Host.Provider;
using Microsoft.AspNetCore.Authentication;

namespace GameOver.Web.Host.Sessions;

internal sealed record PanelSession(string Id, string Subject, SessionTokens Tokens)
{
    // Null when a part is missing.
    public static PanelSession? Read(ClaimsPrincipal principal, AuthenticationProperties properties) =>
        principal.FindFirst(SessionClaims.SessionId)?.Value is { Length: > 0 } id
        && principal.FindFirst(SessionClaims.Subject)?.Value is { Length: > 0 } subject
        && properties.ReadTokens() is { } tokens
            ? new PanelSession(id, subject, tokens)
            : null;

    // The subject is personal data and must never reach a log.
    public override string ToString() => $"{nameof(PanelSession)} {Id}";
}
