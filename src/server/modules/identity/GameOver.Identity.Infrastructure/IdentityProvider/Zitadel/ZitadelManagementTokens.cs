using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text.Json;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Infrastructure.Parents;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal sealed class ZitadelManagementTokens : IDisposable
{
    private const string GrantType = "urn:ietf:params:oauth:grant-type:jwt-bearer";
    private const string Scope = "openid urn:zitadel:iam:org:project:id:zitadel:aud";

    private readonly IHttpClientFactory _clients;
    private readonly IOptions<IdentityProviderOptions> _options;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _cacheUntil;

    public ZitadelManagementTokens(
        IHttpClientFactory clients,
        IOptions<IdentityProviderOptions> options,
        TimeProvider time
    )
    {
        _clients = clients;
        _options = options;
        _time = time;
    }

    public async Task<string> Get(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_token is not null && _time.GetUtcNow() < _cacheUntil)
                return _token;
            return await Fetch(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<string> Fetch(CancellationToken cancellationToken)
    {
        var options = _options.Value;
        var rawKey = options.Management.ServiceAccountKey
            ?? throw new InvalidOperationException("Identity provider service account key is not configured.");
        var key =
            ZitadelServiceAccountKey.Parse(rawKey).Value as ZitadelServiceAccountKey
            ?? throw new InvalidOperationException("Identity provider service account key is invalid.");
        var authority = options.Authority.AbsoluteUri.TrimEnd('/');
        var assertion = CreateAssertion(key, authority, _time.GetUtcNow());
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{authority}/oauth/v2/token");
        request.Content = new FormUrlEncodedContent([
            new("grant_type", GrantType),
            new("scope", Scope),
            new("assertion", assertion),
        ]);
        var client = _clients.CreateClient(IdentityProviderHttpClient.Name);
        using var response = await client.SendAsync(request, cancellationToken);
        ZitadelAccounts.EnsureSuccess(response);
        await using var content = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken);
        var token = document.RootElement.GetProperty("access_token").GetString();
        var expiresIn = document.RootElement.GetProperty("expires_in").GetInt64();
        if (string.IsNullOrEmpty(token) || expiresIn <= 0)
            throw new JsonException("Invalid identity provider token response.");
        _cacheUntil = _time.GetUtcNow().AddSeconds(expiresIn).AddMinutes(-1);
        _token = token;
        return token;
    }

    private static string CreateAssertion(ZitadelServiceAccountKey key, string authority, DateTimeOffset now)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(key.PrivateKeyPem);
        var signingKey = new RsaSecurityKey(rsa)
        {
            KeyId = key.KeyId,
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false },
        };
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256);
        JwtHeader header = [with(credentials)];
        var payload = new JwtPayload
        {
            ["iss"] = key.UserId,
            ["sub"] = key.UserId,
            ["aud"] = authority,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.AddMinutes(5).ToUnixTimeSeconds(),
        };
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(header, payload));
    }
}
