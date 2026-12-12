using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using GameOver.BuildingBlocks.Infrastructure.Http;
using GameOver.Identity.Application.Parents.IdentifyParent;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Identity.Infrastructure.Parents;

internal sealed class OidcUserInfoClient : IUserInfoClient
{
    private const string Operation = "oidc.userinfo";

    private readonly IMemoryCache _cache;
    private readonly ProviderMetadata _metadata;
    private readonly ApiClient _client;
    private readonly ConcurrentDictionary<string, Lazy<Task<UserInfo>>> _inflight = new();

    public OidcUserInfoClient(
        IMemoryCache cache,
        ProviderMetadata metadata,
        [FromKeyedServices(IdentityProviderHttpClient.Name)] ApiClient client
    )
    {
        _cache = cache;
        _metadata = metadata;
        _client = client;
    }

    public async Task<UserInfo> GetUserInfo(
        string accessToken,
        DateTimeOffset cacheUntil,
        CancellationToken cancellationToken
    )
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(accessToken)));
        if (_cache.TryGetValue(key, out UserInfo? cached) && cached is not null)
            return cached;

        var pending = _inflight.GetOrAdd(key, _ => new Lazy<Task<UserInfo>>(() =>
            FetchAndCache(key, accessToken, cacheUntil)
        ));
        return await pending.Value.WaitAsync(cancellationToken);
    }

    private async Task<UserInfo> FetchAndCache(string key, string accessToken, DateTimeOffset cacheUntil)
    {
        try
        {
            if (_cache.TryGetValue(key, out UserInfo? cached) && cached is not null)
                return cached;

            // A shared fetch must not be canceled when one of its waiting requests is canceled.
            var userInfo = await Fetch(accessToken, CancellationToken.None);
            _cache.Set(key, userInfo, cacheUntil);
            return userInfo;
        }
        finally
        {
            // InspectCode requires a named nullable output for TryRemove's MaybeNullWhen(false) contract.
            _inflight.TryRemove(key, out Lazy<Task<UserInfo>>? removed);
            _ = removed;
        }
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
