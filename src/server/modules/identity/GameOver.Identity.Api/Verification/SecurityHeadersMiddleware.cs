using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace GameOver.Identity.Api.Verification;

// The pages load nothing from other origins and must not be framed, cached, or leak the link in a Referer header.
// Middleware instead of an endpoint filter so that binding errors (400, 415) and exception-handler responses carry
// the headers too. They are set when the response starts: the exception handler clears the headers it finds.
internal sealed class SecurityHeadersMiddleware
{
    private const string ContentSecurityPolicy =
        "default-src 'none'; style-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";

    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.OnStarting(SetHeaders, context.Response);
        return _next(context);
    }

    private static Task SetHeaders(object state)
    {
        var headers = ((HttpResponse)state).Headers;
        headers[HeaderNames.ContentSecurityPolicy] = ContentSecurityPolicy;
        headers[HeaderNames.XContentTypeOptions] = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers[HeaderNames.CacheControl] = "no-store";
        return Task.CompletedTask;
    }
}
