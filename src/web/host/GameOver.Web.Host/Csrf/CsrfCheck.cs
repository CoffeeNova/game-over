namespace GameOver.Web.Host.Csrf;

internal enum CsrfCheck
{
    None,
    Header,
    Origin,
    HeaderOrWebSocketOrigin,
}
