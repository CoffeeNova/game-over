using GameOver.Web.Host.Configuration;
using Microsoft.Extensions.Options;

namespace GameOver.Web.Host.Bootstrap;

// Redirect addresses are built from the scheme and host of the request, so a forged Host header must not reach them.
internal sealed class PanelOriginMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _scheme;
    private readonly HostString _host;

    public PanelOriginMiddleware(RequestDelegate next, IOptions<PanelOptions> options)
    {
        _next = next;
        var origin = new Uri(options.Value.Origin);
        _scheme = origin.Scheme;

        // Not FromUriComponent(Uri): it writes the default port, and the provider compares redirect addresses exactly.
        _host = HostString.FromUriComponent(origin.Authority);
    }

    public Task InvokeAsync(HttpContext context)
    {
        context.Request.Scheme = _scheme;
        context.Request.Host = _host;
        return _next(context);
    }
}
