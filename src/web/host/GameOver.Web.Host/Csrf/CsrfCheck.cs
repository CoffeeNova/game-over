namespace GameOver.Web.Host.Csrf;

internal enum CsrfCheck
{
    None,
    Header,
    Origin,

    // The browser API cannot send custom headers with a WebSocket, but it always sends the origin.
    HeaderOrWebSocketOrigin,
}
