using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameOver.Identity.Application.Parents.IdentifyParent;
using Microsoft.Extensions.Caching.Memory;

namespace GameOver.Identity.Infrastructure.Parents;

internal sealed class OidcUserInfoClient : IUserInfoClient
{
    private readonly IMemoryCache _cache;
    private readonly ProviderMetadata _metadata;
    private readonly IHttpClientFactory _clients;
    private readonly ConcurrentDictionary<string, Lazy<Task<UserInfo>>> _inflight = new();

    public OidcUserInfoClient(IMemoryCache cache, ProviderMetadata metadata, IHttpClientFactory clients)
    {
        _cache = cache;
        _metadata = metadata;
        _clients = clients;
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
        var configuration = await _metadata.Manager.GetConfigurationAsync(cancellationToken);
        var isHttps =
            Uri.TryCreate(configuration.UserInfoEndpoint, UriKind.Absolute, out var endpoint)
            && endpoint.Scheme == Uri.UriSchemeHttps;
        if (_metadata.RequireHttps && !isHttps)
            throw new InvalidOperationException("The identity provider userinfo endpoint must use HTTPS.");
        using var request = new HttpRequestMessage(HttpMethod.Get, configuration.UserInfoEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var client = _clients.CreateClient(IdentityProviderHttpClient.Name);
        using var response = await client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Userinfo request failed with status {(int)response.StatusCode}.");

        await using var content = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);
        return ReadUserInfo(document.RootElement);
    }

    private static UserInfo ReadUserInfo(JsonElement json)
    {
        var subject = json.GetProperty("sub").GetString() ?? throw new JsonException("Userinfo subject is missing.");
        var email = json.TryGetProperty("email", out var address) ? address.GetString() : null;
        var verified = json.TryGetProperty("email_verified", out var value) ? value.GetBoolean() : (bool?)null;
        return new UserInfo(subject, email, verified);
    }
}
