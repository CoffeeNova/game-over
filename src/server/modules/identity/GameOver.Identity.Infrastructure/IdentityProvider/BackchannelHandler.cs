using GameOver.Identity.Application.IdentityProvider;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Infrastructure.IdentityProvider;

// Sends requests for the provider's public origin to BackchannelAddress and keeps the public host in the Host
// header, so the provider still answers as its public address: the issuer and every endpoint in the discovery
// document stay the ones the tokens carry. Requests to any other origin pass unchanged.
internal sealed class BackchannelHandler : DelegatingHandler
{
    private readonly IOptions<IdentityProviderOptions> _options;

    public BackchannelHandler(IOptions<IdentityProviderOptions> options)
    {
        _options = options;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var options = _options.Value;
        if (options.BackchannelAddress is { } backchannel && request.RequestUri is { } uri && IsProvider(uri, options))
            Redirect(request, uri, backchannel, options.Authority);

        return base.SendAsync(request, cancellationToken);
    }

    private static bool IsProvider(Uri uri, IdentityProviderOptions options) =>
        Uri.Compare(
            uri,
            options.Authority,
            UriComponents.SchemeAndServer,
            UriFormat.Unescaped,
            StringComparison.OrdinalIgnoreCase
        ) == 0;

    private static void Redirect(HttpRequestMessage request, Uri uri, Uri backchannel, Uri authority)
    {
        request.RequestUri = new UriBuilder(uri)
        {
            Scheme = backchannel.Scheme,
            Host = backchannel.Host,
            Port = backchannel.Port,
        }.Uri;
        request.Headers.Host = authority.Authority;
    }
}
