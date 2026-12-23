using GameOver.Web.Host.Csrf;
using GameOver.Web.Host.Sessions;

namespace GameOver.Web.Host.Forwarding;

internal static class ForwardingEndpoints
{
    private static readonly string[] _patterns = ["/api/{**rest}", "/hubs/{**rest}"];

    extension(IEndpointRouteBuilder endpoints)
    {
        public void MapForwarding()
        {
            foreach (var pattern in _patterns)
            {
                endpoints
                    .Map(pattern, (HttpContext context, IApiForwarder forwarder) => forwarder.Forward(context))
                    .RequireCsrf(CsrfCheck.HeaderOrWebSocketOrigin)
                    .RequireAuthorization(SessionPolicy.Name);
            }
        }
    }
}
