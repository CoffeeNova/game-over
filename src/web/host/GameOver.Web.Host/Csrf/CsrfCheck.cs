namespace GameOver.Web.Host.Csrf;

// ADR-0016, HTTP contract.
internal enum CsrfCheck
{
    None,
    Header,
    Origin,
    HeaderOrWebSocketOrigin,
}
