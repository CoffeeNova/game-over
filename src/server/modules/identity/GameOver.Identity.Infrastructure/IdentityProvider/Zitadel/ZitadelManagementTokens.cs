using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using GameOver.BuildingBlocks.Domain.Errors;
using GameOver.BuildingBlocks.Infrastructure.Http;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Infrastructure.IdentityProvider.Zitadel.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

internal sealed class ZitadelManagementTokens : IZitadelManagementTokens, IDisposable
{
    private const string GrantType = "urn:ietf:params:oauth:grant-type:jwt-bearer";
    private const string Scope = "openid urn:zitadel:iam:org:project:id:zitadel:aud";

    private const string Operation = "zitadel.token";

    private readonly IApiClient _api;
    private readonly IOptions<IdentityProviderOptions> _options;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _cacheUntil;

    public ZitadelManagementTokens(
        [FromKeyedServices(IdentityProviderHttpClient.Management)] IApiClient api,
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
        var issuer = _options.Value.Issuer;
        var assertion = CreateAssertion(ReadKey(), issuer, _time.GetUtcNow());
        var request = new ApiRequest
        {
            Method = HttpMethod.Post,
            Uri = new Uri($"{issuer}/oauth/v2/token"),
            Operation = Operation,
            Retryable = true,
            Content = ApiContent.Form([new("grant_type", GrantType), new("scope", Scope), new("assertion", assertion)]),
        };
        var response = await _api.Send(request, ZitadelJsonContext.Default.TokenResponse, cancellationToken);
        return Remember(response);
    }

    private ZitadelServiceAccountKey ReadKey()
    {
        var rawKey = _options.Value.Management.ServiceAccountKey
            ?? throw new InvalidOperationException("Identity provider service account key is not configured.");
        return ZitadelServiceAccountKey.Parse(rawKey) switch
        {
            ZitadelServiceAccountKey key => key,
            ValidationError => throw new InvalidOperationException("Identity provider service account key is invalid."),
            null => throw new UnreachableException(),
        };
    }

    private string Remember(TokenResponse response)
    {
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

    private static string CreateAssertion(ZitadelServiceAccountKey key, string audience, DateTimeOffset now)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(key.PrivateKeyPem);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = key.UserId,
            Audience = audience,
            IssuedAt = now.UtcDateTime,
            Expires = now.AddMinutes(5).UtcDateTime,
            Claims = new Dictionary<string, object> { [JwtRegisteredClaimNames.Sub] = key.UserId },
            SigningCredentials = SigningCredentialsFor(rsa, key.KeyId),
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private static SigningCredentials SigningCredentialsFor(RSA rsa, string keyId)
    {
        var signingKey = new RsaSecurityKey(rsa)
        {
            KeyId = keyId,
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false },
        };
        return new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256);
    }
}
