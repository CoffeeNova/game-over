using System.Net.Http.Headers;
using GameOver.Shared.Contracts.Panel;
using GameOver.Web.Host.Configuration;
using GameOver.Web.Host.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Net.Http.Headers;
using Yarp.ReverseProxy.Forwarder;

namespace GameOver.Web.Host.Forwarding;

// Replaces everything in a browser's request that speaks about the caller with what the host knows itself.
internal sealed class ApiRequestTransformer : HttpTransformer
{
    private const string BearerScheme = "Bearer";
    private const string ForwardedHeader = "Forwarded";
    private const string ForwardedHeaderPrefix = "X-Forwarded-";

    public override async ValueTask TransformRequestAsync(
        HttpContext httpContext,
        HttpRequestMessage proxyRequest,
        string destinationPrefix,
        CancellationToken cancellationToken
    )
    {
        await base.TransformRequestAsync(httpContext, proxyRequest, destinationPrefix, cancellationToken);
        var headers = proxyRequest.Headers;
        RemoveBrowserHeaders(headers);

        // The base method copies the browser's host, but the API's ingress routes by its own.
        headers.Host = null;
        headers.Authorization = new(BearerScheme, await ReadAccessToken(httpContext));
        if (httpContext.Connection.RemoteIpAddress is { } address)
            headers.TryAddWithoutValidation(ForwardedHeadersDefaults.XForwardedForHeaderName, address.ToString());
    }

    private static void RemoveBrowserHeaders(HttpRequestHeaders headers)
    {
        headers.Remove(HeaderNames.Cookie);
        headers.Remove(HeaderNames.Authorization);
        headers.Remove(CsrfHeader.Name);
        headers.Remove(ForwardedHeader);
        var forwarded = headers
            .NonValidated.Select(header => header.Key)
            .Where(name => name.StartsWith(ForwardedHeaderPrefix, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var name in forwarded)
            headers.Remove(name);
    }

    // The cookie handler keeps its result for the request, so this is the renewed token and not the cookie's old one.
    // The authorization middleware's result has no tokens.
    private static async Task<string> ReadAccessToken(HttpContext context)
    {
        var result = await context.AuthenticateAsync(AuthenticationSchemes.Cookie);
        return result.Properties?.ReadTokens()?.AccessToken
            ?? throw new InvalidOperationException("A request without a session must not reach the API.");
    }
}
