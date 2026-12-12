using System.Net;
using System.Security.Cryptography;
using System.Text;
using GameOver.BuildingBlocks.Infrastructure.Http;
using GameOver.Identity.Application.Parents.IdentifyParent;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Identity.Infrastructure.IdentityProvider;

internal sealed class OidcUserInfoClient : IUserInfoClient
{
    private const string Operation = "oidc.userinfo";
    private const string KeyPrefix = "userinfo:";

    private static readonly TimeSpan _minimumLifetime = TimeSpan.FromSeconds(1);

    private readonly HybridCache _cache;
    private readonly IProviderMetadata _metadata;
    private readonly IApiClient _client;
    private readonly TimeProvider _time;

    public OidcUserInfoClient(
        HybridCache cache,
        IProviderMetadata metadata,
        [FromKeyedServices(IdentityProviderHttpClient.Name)] IApiClient client,
        TimeProvider time
    )
    {
        _cache = cache;
        _metadata = metadata;
        _client = client;
        _time = time;
    }

    public async Task<UserInfo> GetUserInfo(
        string accessToken,
        DateTimeOffset cacheUntil,
        CancellationToken cancellationToken
    )
    {
        var key = KeyPrefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(accessToken)));
        return await _cache.GetOrCreateAsync(
            key,
            (client: this, accessToken),
            static (state, token) => new ValueTask<UserInfo>(state.client.Fetch(state.accessToken, token)),
            EntryOptions(cacheUntil),
            cancellationToken: cancellationToken
        );
    }

    private HybridCacheEntryOptions EntryOptions(DateTimeOffset cacheUntil)
    {
        var lifetime = cacheUntil - _time.GetUtcNow();
        if (lifetime < _minimumLifetime)
            lifetime = _minimumLifetime;

        return new HybridCacheEntryOptions
        {
            Expiration = lifetime,
            LocalCacheExpiration = lifetime,
            Flags = HybridCacheEntryFlags.DisableDistributedCache,
        };
    }

    private async Task<UserInfo> Fetch(string accessToken, CancellationToken cancellationToken)
    {
        var endpoint = await GetEndpoint(cancellationToken);
        var request = new ApiRequest
        {
            Method = HttpMethod.Get,
            Uri = endpoint,
            Operation = Operation,
            BearerToken = accessToken,
        };
        var response = await _client.Send(request, OidcJsonContext.Default.UserInfoResponse, cancellationToken);
        if (response.Sub is not { } subject)
            throw MissingSubject();
        return new UserInfo(subject, response.Email, response.EmailVerified);
    }

    private static ExternalApiException MissingSubject() =>
        new(
            IdentityProviderHttpClient.Name,
            HttpMethod.Get,
            Operation,
            HttpStatusCode.OK,
            "userinfo subject is missing"
        );

    private async Task<Uri> GetEndpoint(CancellationToken cancellationToken)
    {
        var configuration = await _metadata.Manager.GetConfigurationAsync(cancellationToken);
        var isAbsolute = Uri.TryCreate(configuration.UserInfoEndpoint, UriKind.Absolute, out var endpoint);
        if (!isAbsolute || (_metadata.RequireHttps && endpoint!.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("The identity provider userinfo endpoint must use HTTPS.");
        return endpoint!;
    }
}
