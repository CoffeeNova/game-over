using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Cryptography;
using GameOver.BuildingBlocks.Infrastructure.Http;
using GameOver.Identity.Application.Parents;
using GameOver.Identity.Infrastructure.Parents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal sealed class ZitadelManagementTokens : IDisposable
{
    private const string GrantType = "urn:ietf:params:oauth:grant-type:jwt-bearer";
    private const string Scope = "openid urn:zitadel:iam:org:project:id:zitadel:aud";

    private const string Operation = "zitadel.token";

    private readonly ApiClient _api;
    private readonly IOptions<IdentityProviderOptions> _options;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _cacheUntil;

    public ZitadelManagementTokens(
        [FromKeyedServices(IdentityProviderHttpClient.Management)] ApiClient api,
        IOptions<IdentityProviderOptions> options,
        TimeProvider time
    )
    {
        _api = api;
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
        var request = new ApiRequest
        {
            Method = HttpMethod.Post,
            Uri = new Uri($"{authority}/oauth/v2/token"),
            Operation = Operation,
            Retryable = true,
            Content = ApiContent.Form([new("grant_type", GrantType), new("scope", Scope), new("assertion", assertion)]),
        };
        var response = await _api.Send(request, ZitadelJsonContext.Default.TokenResponse, cancellationToken);
        if (string.IsNullOrEmpty(response.AccessToken) || response.ExpiresIn <= 0)
            throw InvalidTokenResponse();
        _cacheUntil = _time.GetUtcNow().AddSeconds(response.ExpiresIn).AddMinutes(-1);
        _token = response.AccessToken;
        return response.AccessToken;
    }

    private static ExternalApiException InvalidTokenResponse() =>
        new(
            IdentityProviderHttpClient.Management,
            HttpMethod.Post,
            Operation,
            HttpStatusCode.OK,
            "token response is invalid"
        );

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
