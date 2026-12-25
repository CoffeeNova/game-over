using GameOver.Shared.Contracts.Panel;
using GameOver.Web.Host.Configuration;
using GameOver.Web.Host.ErrorHandling;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

namespace GameOver.Web.Host.Csrf;

// Runs before authentication (ADR-0016, HTTP contract).
internal sealed class CsrfMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _panelOrigin;
    private readonly IProblemDetailsService _problemDetails;

    private const string WebSocketProtocol = "websocket";

    public CsrfMiddleware(RequestDelegate next, IOptions<PanelOptions> options, IProblemDetailsService problemDetails)
    {
        _next = next;
        _panelOrigin = options.Value.Origin;
        _problemDetails = problemDetails;
    }

    public Task InvokeAsync(HttpContext context)
    {
        var endpoint = context.GetEndpoint();
        return endpoint is null || Passes(context.Request, endpoint.Metadata.GetMetadata<CsrfMetadata>()?.Check)
            ? _next(context)
            : _problemDetails.WriteStatus(context, StatusCodes.Status403Forbidden);
    }

    private bool Passes(HttpRequest request, CsrfCheck? check) =>
        check switch
        {
            CsrfCheck.None => true,
            CsrfCheck.Header => HasHeader(request),
            CsrfCheck.Origin => HasPanelOrigin(request),
            CsrfCheck.HeaderOrWebSocketOrigin => IsWebSocket(request) ? HasPanelOrigin(request) : HasHeader(request),
            _ => false,
        };

    private static bool HasHeader(HttpRequest request) => request.Headers[CsrfHeader.Name] is [CsrfHeader.Value];

    private bool HasPanelOrigin(HttpRequest request) =>
        request.Headers.Origin is [{ } origin] && string.Equals(origin, _panelOrigin, StringComparison.Ordinal);

    private static bool IsWebSocket(HttpRequest request) =>
        request.Headers.Upgrade.Contains(WebSocketProtocol, StringComparer.OrdinalIgnoreCase)
        || request.HttpContext.Features.Get<IHttpExtendedConnectFeature>()
            is { IsExtendedConnect: true, Protocol: WebSocketProtocol };
}
